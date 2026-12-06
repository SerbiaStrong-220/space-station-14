// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Explosion.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.SS220.SuicideBelt;
using Content.Shared.Storage;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Containers;

namespace Content.Server.SS220.SuicideBelt;

public sealed partial class SuicideBeltSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private TriggerSystem _trigger = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SuicideBeltComponent, DetonateSuicideBeltEvent>(OnDetonateAction);
        SubscribeLocalEvent<SuicideBeltComponent, TriggerEvent>(OnTrigger);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnDetonateAction(Entity<SuicideBeltComponent> ent, ref DetonateSuicideBeltEvent args)
    {
        if (args.Handled || !_mobState.IsAlive(args.Performer))
            return;

        args.Handled = TryDetonate(ent, args.Performer);
    }

    private void OnTrigger(Entity<SuicideBeltComponent> ent, ref TriggerEvent args)
    {
        args.Handled |= TryDetonate(ent, args.User);
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        var slots = _inventory.GetSlotEnumerator(args.Target, SlotFlags.BELT);
        while (slots.NextItem(out var item))
        {
            if (TryComp<SuicideBeltComponent>(item, out var belt))
                TryDetonate((item, belt), args.Target);
        }
    }

    private bool TryDetonate(Entity<SuicideBeltComponent> ent, EntityUid? user)
    {
        if (!_inventory.InSlotWithFlags(ent.Owner, SlotFlags.BELT))
            return false;

        // Mannequins can wear belts too.
        var wearer = Transform(ent).ParentUid;
        if (!HasComp<MobStateComponent>(wearer))
            return false;

        if (!TryComp<StorageComponent>(ent, out var storage) || storage.Container.Count == 0)
            return false;

        _adminLogger.Add(LogType.Trigger, LogImpact.High,
            $"{ToPrettyString(ent):belt} worn by {ToPrettyString(wearer):target} was detonated by {ToPrettyString(user):user}");

        // Some grenades anchor themselves when triggered, which must not happen inside of a container.
        var explosives = _container.EmptyContainer(storage.Container);

        // Explosions of the same type on the same spot merge and keep the parameters of the first one,
        // so a weak explosive going off first would weaken the rest.
        explosives.Sort((a, b) => GetMaxIntensity(b).CompareTo(GetMaxIntensity(a)));

        foreach (var explosive in explosives)
        {
            if (TerminatingOrDeleted(explosive))
                continue;

            // Act as if the fuse has already burned out.
            var key = TryComp<TimerTriggerComponent>(explosive, out var timer)
                ? timer.KeyOut
                : TriggerSystem.DefaultTriggerKey;

            _trigger.Trigger(explosive, user, key, predicted: false);
        }

        QueueDel(ent);
        return true;
    }

    private float GetMaxIntensity(EntityUid uid)
    {
        return CompOrNull<ExplosiveComponent>(uid)?.MaxIntensity ?? 0f;
    }
}
