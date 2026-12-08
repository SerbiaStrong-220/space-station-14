// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Shared.Actions;
using Content.Shared.Database;
using Content.Shared.Explosion.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.SS220.Clothing.Events;
using Content.Shared.Storage;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Containers;

namespace Content.Server.SS220.Clothing;

public sealed partial class ExplosiveClothingSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private TriggerSystem _trigger = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ExplosiveClothingComponent, GetItemActionsEvent>(OnGetItemActions);
        SubscribeLocalEvent<ExplosiveClothingComponent, DetonateExplosiveClothingEvent>(OnDetonateAction);
        SubscribeLocalEvent<ExplosiveClothingComponent, TriggerEvent>(OnTrigger);
        SubscribeLocalEvent<ExplosiveClothingComponent, InventoryRelayedEvent<MobStateChangedEvent>>(OnWearerMobStateChanged);
    }

    private void OnGetItemActions(Entity<ExplosiveClothingComponent> ent, ref GetItemActionsEvent args)
    {
        if (ent.Comp.Used || args.SlotFlags is null or SlotFlags.POCKET)
            return;

        if (ent.Comp.Action is { } action)
            args.AddAction(ref ent.Comp.ActionEntity, action);
    }

    private void OnDetonateAction(Entity<ExplosiveClothingComponent> ent, ref DetonateExplosiveClothingEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(args.Performer))
            return;

        args.Handled = TryDetonate(ent, args.Performer);
    }

    private void OnTrigger(Entity<ExplosiveClothingComponent> ent, ref TriggerEvent args)
    {
        args.Handled |= TryDetonate(ent, args.User);
    }

    private void OnWearerMobStateChanged(Entity<ExplosiveClothingComponent> ent, ref InventoryRelayedEvent<MobStateChangedEvent> args)
    {
        if (args.Args.NewMobState == MobState.Dead)
            TryDetonate(ent, args.Owner);
    }

    private bool TryDetonate(Entity<ExplosiveClothingComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Used || !_inventory.InSlotWithAnyFlags(ent.Owner, SlotFlags.WITHOUT_POCKET))
            return false;

        // Mannequins can wear clothing too.
        var wearer = Transform(ent).ParentUid;
        if (!HasComp<MobStateComponent>(wearer))
            return false;

        if (!TryComp<StorageComponent>(ent, out var storage) || storage.Container.Count == 0)
            return false;

        _adminLogger.Add(LogType.Trigger, LogImpact.High,
            $"{ToPrettyString(ent):clothing} worn by {ToPrettyString(wearer):target} was detonated by {ToPrettyString(user):user}");

        ent.Comp.Used = true;
        _actions.RemoveAction(ent.Comp.ActionEntity);

        // Singularity and whitehole grenades anchor themselves when triggered, which must not happen inside of a container.
        var explosives = _container.EmptyContainer(storage.Container);

        // ExplosionSystem.QueueExplosion merges explosions of the same type on the same spot and keeps
        // the parameters of the first one, so a weak explosive going off first would weaken the rest.
        explosives.Sort((a, b) => GetMaxIntensity(b).CompareTo(GetMaxIntensity(a)));

        foreach (var explosive in explosives)
        {
            foreach (var key in ent.Comp.TriggerKeys)
            {
                if (TerminatingOrDeleted(explosive) || _trigger.Trigger(explosive, user, key, predicted: false))
                    break;
            }
        }

        return true;
    }

    private float GetMaxIntensity(EntityUid uid)
    {
        return CompOrNull<ExplosiveComponent>(uid)?.MaxIntensity ?? 0f;
    }
}
