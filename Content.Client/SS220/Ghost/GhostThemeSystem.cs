// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Threading;
using Content.Client.Ghost;
using Content.Client.SS220.Sponsors;
using Content.Shared.Ghost;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.Ghost;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Ghost;

public sealed partial class GhostThemeSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IClientNetManager _netManager = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string OriginalLayer = "ghostVariant";
    private const string CustomLayer = "ss220GhostTheme";
    private static readonly TimeSpan SelectionTimeout = TimeSpan.FromSeconds(3);

    private GhostThemeWindow? _window;
    private uint _nextRequestId;
    private uint? _pendingRequest;
    private uint? _latestRequest;
    private CancellationTokenSource? _pendingTimeout;
    private TimeSpan _nextSelection;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GhostThemeComponent, AfterAutoHandleStateEvent>(OnThemeChanged);
        SubscribeLocalEvent<GhostComponent, AfterAutoHandleStateEvent>(OnGhostState,
            after: [typeof(GhostSystem)]);
        SubscribeLocalEvent<GhostThemeComponent, LocalPlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<GhostThemeComponent, ComponentShutdown>(OnThemeRemoved);
        SubscribeNetworkEvent<OpenGhostThemeWindowEvent>(OnOpenWindow);
        SubscribeNetworkEvent<GhostThemeResultEvent>(OnResult);
        _prototypes.PrototypesReloaded += OnPrototypesReloaded;
        _netManager.Disconnect += OnDisconnected;
    }

    public override void Shutdown()
    {
        _prototypes.PrototypesReloaded -= OnPrototypesReloaded;
        _netManager.Disconnect -= OnDisconnected;
        _latestRequest = null;
        ClearPendingSelection();
        CloseWindow();
        base.Shutdown();
    }

    private void OnPlayerDetached(Entity<GhostThemeComponent> ent, ref LocalPlayerDetachedEvent args)
    {
        CloseWindow();
    }

    private void OnDisconnected(object? sender, NetDisconnectedArgs args)
    {
        _latestRequest = null;
        ClearPendingSelection();
        _nextSelection = TimeSpan.Zero;
        CloseWindow();
    }

    private void CloseWindow()
    {
        var window = _window;
        _window = null;
        window?.Close();
    }

    private void ClearPendingSelection()
    {
        _pendingRequest = null;
        _pendingTimeout?.Cancel();
        _pendingTimeout?.Dispose();
        _pendingTimeout = null;
    }

    private void OnOpenWindow(OpenGhostThemeWindowEvent args)
    {
        if (_player.LocalEntity is not { } uid || !TryComp<GhostThemeComponent>(uid, out var theme))
            return;

        if (_window == null || !_window.IsOpen)
        {
            var window = new GhostThemeWindow((uid, theme));
            _window = window;
            window.ThemeSelected += SelectTheme;
            window.OnClose += () =>
            {
                if (_window == window)
                    _window = null;
            };
            window.OpenCentered();
            if (_pendingRequest != null)
                window.SetSelectionPending();
        }

        _window.MoveToFront();
    }

    private void SelectTheme(ProtoId<GhostThemePrototype> id)
    {
        if (_pendingRequest != null || _timing.RealTime < _nextSelection ||
            _player.LocalEntity is not { } uid || !HasComp<GhostThemeComponent>(uid))
            return;

        _nextSelection = _timing.RealTime + SelectGhostThemeEvent.SelectionInterval;
        var requestId = unchecked(++_nextRequestId);
        _pendingRequest = requestId;
        _latestRequest = requestId;
        _window?.SetSelectionPending();

        _pendingTimeout = new CancellationTokenSource();
        Robust.Shared.Timing.Timer.Spawn(SelectionTimeout, () => OnSelectionTimeout(requestId), _pendingTimeout.Token);
        RaiseNetworkEvent(new SelectGhostThemeEvent(requestId, id));
    }

    private void OnSelectionTimeout(uint requestId)
    {
        if (_pendingRequest != requestId)
            return;

        ClearPendingSelection();
        _window?.FinishSelection(null);
    }

    private void OnResult(GhostThemeResultEvent result)
    {
        // Keep the accepted selection when a player leaves their ghost before the reply.
        // A delayed acknowledgement after the timeout is still valid, unless another request
        // has superseded it or the connection has ended.
        if (_latestRequest != result.RequestId)
            return;

        _latestRequest = null;
        ClearPendingSelection();
        if (result.Accepted is { } id)
        {
            _config.SetCVar(CCVars220.GhostTheme, id.Id);
            _config.SaveToFile();
        }

        _window?.FinishSelection(result.Accepted);
    }

    private void OnThemeChanged(Entity<GhostThemeComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Owner == _player.LocalEntity)
            _window?.SetCurrentTheme(ent.Comp.Theme);

        ApplyTheme(ent, ent.Comp.Theme);
    }

    private void OnGhostState(Entity<GhostComponent> ghost, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<GhostThemeComponent>(ghost, out var theme) ||
            !TryComp<SpriteComponent>(ghost, out var sprite))
            return;

        if (!_sprites.LayerMapTryGet((ghost.Owner, sprite), CustomLayer, out var custom, false))
        {
            // The component states may arrive in either order when a ghost first enters PVS.
            if (theme.Theme != GhostThemePrototype.Default)
                ApplyTheme(ghost, theme.Theme);

            return;
        }

        // GhostSystem restores body visibility first. Retain the selected body layer only.
        _sprites.LayerSetVisible((ghost.Owner, sprite), OriginalLayer, false);
        _sprites.LayerSetVisible((ghost.Owner, sprite), custom, ghost.Comp.BodyVisible);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<GhostThemePrototype>())
            return;

        // Prototype changes must also refresh ghosts on paused maps.
        var query = AllEntityQuery<GhostThemeComponent>();
        while (query.MoveNext(out var uid, out var theme))
            ApplyTheme(uid, theme.Theme);
    }

    private void OnThemeRemoved(Entity<GhostThemeComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Owner == _player.LocalEntity)
            CloseWindow();

        if (!TerminatingOrDeleted(ent))
            ApplyTheme(ent, GhostThemePrototype.Default);
    }

    private void ApplyTheme(EntityUid uid, ProtoId<GhostThemePrototype> id)
    {
        if (!TryComp<GhostComponent>(uid, out var ghost) ||
            !TryComp<SpriteComponent>(uid, out var sprite) ||
            !_sprites.LayerMapTryGet((uid, sprite), OriginalLayer, out var original, false))
            return;

        if (id == GhostThemePrototype.Default || !_prototypes.TryIndex(id, out var theme))
        {
            _sprites.RemoveLayer((uid, sprite), CustomLayer, false);
            _sprites.LayerSetVisible((uid, sprite), original, ghost.BodyVisible);
            return;
        }

        if (!_sprites.LayerMapTryGet((uid, sprite), CustomLayer, out var layer, false))
        {
            // Insert directly above the original body, not over the existing hat/typing layers.
            layer = _sprites.AddLayer((uid, sprite), theme.Sprite, original + 1);
            if (layer < 0)
                return;

            _sprites.LayerMapSet((uid, sprite), CustomLayer, layer);
        }
        else
        {
            _sprites.LayerSetSprite((uid, sprite), layer, theme.Sprite);
        }
        sprite.LayerSetShader(layer, "unshaded");
        _sprites.LayerSetColor((uid, sprite), layer, theme.Color);
        _sprites.LayerSetVisible((uid, sprite), layer, ghost.BodyVisible);
        _sprites.LayerSetVisible((uid, sprite), original, false);
    }

    /// <summary>
    /// Returns the sprite and combined tint used to preview an observer's theme.
    /// </summary>
    public (IRsiStateLike Sprite, Color Color) GetThemeVisuals(EntityUid uid, GhostThemePrototype theme)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return (_sprites.RsiStateLike(theme.Sprite), theme.Color);

        if (theme.ID == GhostThemePrototype.Default.Id &&
            _sprites.TryGetLayer((uid, sprite), OriginalLayer, out var original, false))
        {
            var originalSprite = (IRsiStateLike?) original.ActualState ?? original.Texture ?? _sprites.GetFallbackTexture();
            return (originalSprite, sprite.Color * original.Color);
        }

        return (_sprites.RsiStateLike(theme.Sprite), sprite.Color * theme.Color);
    }
}
