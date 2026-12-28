// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Server.SS220.Vampire.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.SS220.Vampire.UI;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    private static readonly ProtoId<DamageTypePrototype> BloodLossDamage = "Bloodloss";
    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";
    private static readonly HashSet<ProtoId<DamageTypePrototype>> UnhealableDamage =
        [HeatDamage, "Cold", "Shock", "Caustic", "Radiation"];

    private static readonly ProtoId<EmotePrototype> Cough = "Cough";
    private static readonly EntProtoId Ash = "Ash";

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan BloodDrainInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RegenerationInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CoughInterval = TimeSpan.FromSeconds(3);

    private const float BloodDrainPerMinute = 25f;
    private const int BloodLossPerTick = 4;
    private const int RegenerationCost = 2;
    private const int RegenerationRate = 2;
    private const int RegenerationBloodVolume = 2;
    private const float RegenerationBleedReduction = 2f;
    private const float StarvationSpeedMultiplier = 0.65f;
    private const float FireDamageMultiplier = 1.25f;

    private TimeSpan _nextUpdate;

    private void InitializePhysiology()
    {
        SubscribeLocalEvent<VampireComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<VampireComponent, DamageModifyEvent>(OnDamage);
        SubscribeLocalEvent<VampireComponent, MobStateChangedEvent>(OnVampireState);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateInterval;

        var query = EntityQueryEnumerator<VampireComponent>();

        while (query.MoveNext(out var uid, out var vampire))
        {
            if (_mobs.IsDead(uid))
                continue;

            Entity<VampireComponent> ent = (uid, vampire);

            if (vampire.Prey is { } prey)
            {
                if (!CanSip(ent, prey) || vampire.Blood >= Capacity)
                {
                    StopFeeding(ent);
                }
                else if (vampire.SipCompleted && now >= vampire.NextSip)
                {
                    Sip(ent, prey);
                }

                if (vampire.Prey != null && now >= vampire.NextHeartbeat)
                {
                    PlayHeartbeat(ent, prey);
                }
            }

            if (now < vampire.NextTick)
                continue;

            vampire.NextTick += BloodDrainInterval;

            // Do not catch up time accumulated on a paused map.
            if (vampire.NextTick <= now)
            {
                vampire.NextTick = now + BloodDrainInterval;
            }

            vampire.Blood = Math.Max(0, vampire.Blood - BloodDrainPerMinute / 60f);

            if (vampire.Blood == 0)
            {
                _damage.TryChangeDamage(uid, Amount(BloodLossDamage, BloodLossPerTick), ignoreResistances: true);
            }
            else if (now >= vampire.NextRegen)
            {
                vampire.NextRegen = now + RegenerationInterval;
                Regenerate(ent);
            }

            if (now < vampire.CoughUntil && now >= vampire.NextCough)
            {
                vampire.NextCough = now + CoughInterval;
                _icChat.TryEmoteWithoutChat(uid, Cough.Id);
            }

            RefreshBlood(ent);
        }
    }

    private void Regenerate(Entity<VampireComponent> ent)
    {
        if (ent.Comp.Blood < RegenerationCost || !TryComp<DamageableComponent>(ent, out var damageable))
            return;

        var healed = RegenerateBloodstream(ent.Owner);

        // The native total is cached; healthy vampires do not need either damage dictionary.
        if (_damage.GetTotalDamage((ent.Owner, damageable)) > 0)
        {
            DamageSpecifier? healing = null;
            foreach (var (type, damage) in _damage.GetPositiveDamage((ent.Owner, damageable)).DamageDict)
            {
                if (UnhealableDamage.Contains(type))
                    continue;

                healing ??= new DamageSpecifier();
                healing.DamageDict[type] = -FixedPoint2.Min(damage, RegenerationRate);
            }

            if (healing != null)
                healed |= _damage.TryChangeDamage((ent, damageable), healing, ignoreResistances: true, interruptsDoAfters: false);
        }

        if (healed)
        {
            ent.Comp.Blood -= RegenerationCost;
        }
    }

    /// <summary>
    /// Treats actual bleeding and missing physiological blood as part of the same paid regeneration cycle.
    /// </summary>
    private bool RegenerateBloodstream(EntityUid uid)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var bloodstream))
            return false;

        var healed = false;

        if (bloodstream.BleedAmount > 0)
        {
            healed = _bloodstream.TryModifyBleedAmount((uid, bloodstream), -RegenerationBleedReduction);
        }

        if (!_solutions.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var solution))
            return healed;

        var deficit = GetBloodDeficit(bloodstream, solution);

        if (deficit <= FixedPoint2.Zero)
            return healed;

        // Native regulation uses the body's own reference reagents and equilibrates to its normal blood volume.
        // Its return value alone does not guarantee a change, so charge only if actual missing blood is restored.
        if (_bloodstream.TryModifyBloodLevel((uid, bloodstream), RegenerationBloodVolume))
        {
            healed |= GetBloodDeficit(bloodstream, solution) < deficit;
        }

        return healed;
    }

    private static FixedPoint2 GetBloodDeficit(BloodstreamComponent bloodstream, Solution solution)
    {
        var deficit = FixedPoint2.Zero;

        foreach (var (reagent, quantity) in bloodstream.BloodReferenceSolution)
        {
            deficit += FixedPoint2.Max(FixedPoint2.Zero, quantity - solution.GetTotalPrototypeQuantity(reagent.Prototype));
        }

        return deficit;
    }

    private void OnSpeed(Entity<VampireComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Revoked)
            return;

        var modifier = ent.Comp.Blood < HungerThreshold ? StarvationSpeedMultiplier : 1f;
        args.ModifySpeed(modifier, modifier);
    }

    private void OnDamage(Entity<VampireComponent> ent, ref DamageModifyEvent args)
    {
        if (args.Damage.DamageDict.TryGetValue(HeatDamage, out var heat) && heat > 0)
        {
            args.Damage.DamageDict[HeatDamage] = heat * FireDamageMultiplier;
        }
    }

    private static DamageSpecifier Amount(ProtoId<DamageTypePrototype> type, FixedPoint2 amount)
    {
        var spec = new DamageSpecifier();
        spec.DamageDict[type] = amount;
        return spec;
    }

    private void OnVampireState(Entity<VampireComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
        {
            StopFeeding(ent);
            _ui.CloseUi(ent.Owner, VampireBookKey.Book);
        }

        if (args.NewMobState != MobState.Dead || ent.Comp.Blood > 0)
            return;

        if (_inventory.TryGetSlots(ent, out var slots))
        {
            foreach (var slot in slots)
            {
                _inventory.TryUnequip(ent, slot.Name, silent: true, force: true);
            }
        }

        // Snapshot because dropping an item mutates the held-entity collection.
        foreach (var held in _hands.EnumerateHeld(ent.Owner).ToArray())
        {
            _hands.TryDrop(ent.Owner, held, checkActionBlocker: false);
        }

        Spawn(Ash.Id, Transform(ent).Coordinates);
        QueueDel(ent);
    }
}
