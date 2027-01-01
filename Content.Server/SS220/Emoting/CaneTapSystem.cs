using Content.Shared.Chat;
using Content.Shared.Gravity;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Tag;
using Content.Shared.Timing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Emoting;

/// <summary>
/// Allows tapping a held cane against solid ground.
/// </summary>
public sealed class CaneTapSystem : EntitySystem
{
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedGravitySystem _gravity = default!;
    [Dependency] private readonly TurfSystem _turf = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly UseDelaySystem _delay = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;

    private static readonly ProtoId<TagPrototype> CaneTag = "CaneTap";
    private static readonly SoundSpecifier TapSound = new SoundPathSpecifier("/Audio/SS220/Effects/Emotes/cane_tap.ogg");
    private const string EmoteId = "CaneTap";
    private const string DelayId = "caneTap";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HandsComponent, BeforeEmoteEvent>(OnBeforeEmote);
        SubscribeLocalEvent<HandsComponent, EmoteEvent>(OnEmote);
    }

    private void OnBeforeEmote(Entity<HandsComponent> ent, ref BeforeEmoteEvent args)
    {
        if (args.Emote.ID != EmoteId)
        {
            return;
        }

        if (!_hands.TryGetActiveItem(ent.Owner, out var item))
        {
            args.Cancel();
            return;
        }

        if (!_tags.HasTag(item.Value, CaneTag))
        {
            args.Cancel();
            return;
        }

        var tile = _turf.GetTileRef(Transform(ent.Owner).Coordinates);
        if (tile == null || _turf.IsSpace(tile.Value) || _gravity.IsWeightless(ent.Owner))
        {
            args.Cancel();
            return;
        }

        if (_delay.IsDelayed(item.Value, DelayId))
        {
            args.Cancel();
        }
    }

    private void OnEmote(Entity<HandsComponent> ent, ref EmoteEvent args)
    {
        if (args.Handled || args.Emote.ID != EmoteId)
        {
            return;
        }

        if (!_hands.TryGetActiveItem(ent.Owner, out var item))
        {
            return;
        }

        if (!_tags.HasTag(item.Value, CaneTag))
        {
            return;
        }

        if (!_delay.TryResetDelay(item.Value, checkDelayed: true, id: DelayId))
        {
            return;
        }

        _audio.PlayPvs(TapSound, ent.Owner, AudioParams.Default.WithVolume(-4));
        args.Handled = true;
    }
}
