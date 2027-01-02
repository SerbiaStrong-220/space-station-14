// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Mobs.Systems;
using Content.Shared.SS220.CollisionPassage.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Physics.Events;

namespace Content.Shared.SS220.CollisionPassage.Systems;

public sealed partial class CollisionPassageSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CollisionPassageComponent, PreventCollideEvent>(OnPassagePreventCollide);
    }

    private void OnPassagePreventCollide(Entity<CollisionPassageComponent> ent, ref PreventCollideEvent args)
    {
        if (CanPass(ent, args.OtherEntity))
            args.Cancelled = true;
    }

    /// <summary>
    /// Checks whether the specified entity can pass through the collision passage.
    /// </summary>
    public bool CanPass(Entity<CollisionPassageComponent> ent, EntityUid other)
    {
        if (_whitelist.IsWhitelistPass(ent.Comp.Whitelist, other))
            return true;

        return ent.Comp.AllowIncapacitatedMobs && _mobState.IsIncapacitated(other);
    }
}
