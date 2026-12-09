// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#if DEBUG
using System.Numerics;
using Content.Client.Resources;
using Content.Shared.SS220.Audio;
using Content.Shared.SS220.CCVars;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;

namespace Content.Client.SS220.Audio;

/// <summary>Read-only visualization of the actual incremental field, not a separate acoustic simulation.</summary>
public sealed class AcousticDebugOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IConfigurationManager _configuration = default!;

    private readonly SharedTransformSystem _transform;
    private readonly SharedSoundOcclusionSystem _exemptions;
    private readonly Font _font;

    public override OverlaySpace Space => OverlaySpace.WorldSpace | OverlaySpace.ScreenSpace;

    public AcousticDebugOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _exemptions = _entities.System<SharedSoundOcclusionSystem>();
        _font = _resources.GetFont("/Fonts/NotoSans/NotoSans-Regular.ttf", 11);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } uid ||
            !_entities.TryGetComponent<TransformComponent>(uid, out var transform) || transform.MapID != args.MapId)
            return;

        _entities.TryGetComponent<AcousticListenerComponent>(uid, out var listener);
        AcousticGridComponent? geometry = null;
        var ready = listener != null && listener.FieldReady && listener.LinkReady &&
            _configuration.GetCVar(CCVars220.AcousticPropagationEnabled) && !_exemptions.IsIgnored(uid) &&
            _entities.TryGetComponent(listener.Grid, out geometry) && !geometry.GeometryDirty && listener.Revision == geometry.Revision;
        if (args.Space == OverlaySpace.ScreenSpace)
        {
            DrawStatus(args, listener, ready);
            DrawSources(args, listener, ready);
            return;
        }

        var handle = args.WorldHandle;
        if (ready && listener != null && geometry != null)
        {
            handle.SetTransform(geometry.LocalToMap);
            var strength = _configuration.GetCVar(CCVars220.AcousticOcclusionStrength);
            for (var i = 0; i < AcousticListenerComponent.CellCount; i++)
            {
                var cell = listener.Origin + new Vector2i(i % AcousticListenerComponent.Width, i / AcousticListenerComponent.Width);
                var min = (Vector2) cell * listener.TileSize;
                var center = min + new Vector2(listener.TileSize * 0.5f);
                var settled = listener.Settled[i];
                var loss = settled ? listener.Costs[i] * strength : 0f;
                var shade = Math.Clamp(loss / (1f + loss), 0f, 1f);
                var color = settled ? new Color(shade, 1f - shade, 0f, 0.22f) : new Color(0.5f, 0.5f, 0.5f, 0.08f);
                handle.DrawRect(new Box2(min, min + new Vector2(listener.TileSize)), color);
                var parent = listener.DebugParents[i];
                if (!settled || parent < 0)
                    continue;

                var parentCell = listener.Origin + new Vector2i(parent % AcousticListenerComponent.Width, parent / AcousticListenerComponent.Width);
                var parentPosition = ((Vector2) parentCell + new Vector2(0.5f)) * listener.TileSize;
                handle.DrawLine(center, parentPosition, Color.Cyan.WithAlpha(0.45f));
            }
            handle.SetTransform(Matrix3x2.Identity);
        }

        DrawSources(args, listener, ready);
    }

    private void DrawStatus(in OverlayDrawArgs args, AcousticListenerComponent? listener, bool ready)
    {
        var position = new Vector2(args.ViewportBounds.Left + 12, args.ViewportBounds.Top + 38);
        var strength = _configuration.GetCVar(CCVars220.AcousticOcclusionStrength);
        var speech = _configuration.GetCVar(CCVars220.AcousticSpeechOcclusionStrength);
        var status = Loc.GetString("acoustic-debug-status", ("audio", strength), ("speech", speech),
            ("rays", listener?.LastRayCount ?? 0), ("nodes", listener?.LastNodeVisits ?? 0));
        args.ScreenHandle.DrawString(_font, position, status, Color.White);
        position.Y += 18;
        args.ScreenHandle.DrawString(_font, position, Loc.GetString("acoustic-debug-legend"), Color.White);
        position.Y += 18;
        args.ScreenHandle.DrawString(_font, position, Loc.GetString(ready ? "acoustic-debug-field-ready" : "acoustic-debug-field-unavailable"), Color.White);
    }

    private void DrawSources(in OverlayDrawArgs args, AcousticListenerComponent? listener, bool ready)
    {
        if (_player.LocalEntity is not { } listenerUid)
            return;

        var listenerPosition = _transform.GetWorldPosition(listenerUid);
        var sources = _entities.EntityQueryEnumerator<AudioComponent, TransformComponent>();
        while (sources.MoveNext(out _, out var audio, out var transform))
        {
            if (audio.Global || transform.MapID != args.MapId)
                continue;

            var position = _transform.GetWorldPosition(transform);
            if (!args.WorldAABB.Contains(position))
                continue;

            var bypass = (audio.Flags & (AudioFlags.NoOcclusion | AudioFlags.GridAudio)) != 0 ||
                _exemptions.IsIgnored(transform.ParentUid) || _exemptions.IsIgnored(listenerUid);
            var color = bypass ? Color.Magenta : audio.Occlusion > 0.1f ? Color.OrangeRed : Color.Yellow;
            if (args.Space != OverlaySpace.ScreenSpace)
            {
                args.WorldHandle.DrawLine(listenerPosition, position, color);
                args.WorldHandle.DrawCircle(position, 0.12f, color);
                continue;
            }

            if (args.ViewportControl == null)
                continue;

            var details = Loc.GetString(bypass ? "acoustic-debug-source-bypass" : "acoustic-debug-source-pending");
            if (!bypass && ready && listener != null &&
                _entities.TryGetComponent<AcousticSourceComponent>(transform.ParentUid, out var source) &&
                _entities.TryGetComponent<AcousticGridComponent>(listener.Grid, out var geometry) &&
                SoundOcclusionSystem.IsSourceCurrent(listenerUid, listener, geometry, source, listener.Position,
                    new Robust.Shared.Map.MapCoordinates(position, transform.MapID)))
            {
                details = Loc.GetString("acoustic-debug-source-path", ("direct", source.DirectOcclusion),
                    ("route", SoundOcclusionSystem.ResolveOcclusion(listener, source, Vector2.Distance(listenerPosition, position))));
            }
            var label = Loc.GetString("acoustic-debug-source", ("entity", transform.ParentUid.ToString()),
                ("occlusion", audio.Occlusion), ("details", details));
            args.ScreenHandle.DrawString(_font, args.ViewportControl.WorldToScreen(position) + new Vector2(8, -12), label, color);
        }
    }
}
#endif
