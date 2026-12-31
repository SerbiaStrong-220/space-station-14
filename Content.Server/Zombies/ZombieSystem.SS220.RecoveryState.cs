// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Chat;
using Content.Server.NPC.HTN;
using Content.Server.Speech.Components;
using Content.Server.SS220.Zombies.Components;
using Content.Server.StationEvents.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.CombatMode;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.Nutrition.AnimalHusbandry;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Prying.Components;
using Content.Shared.Roles.Components;
using Content.Shared.SS220.Language.Components;
using Content.Shared.StatusEffect;
using Content.Shared.Temperature.Components;
using Content.Shared.Traits.Assorted;
using Content.Shared.Weapons.Melee;
using Content.Shared.Zombies;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server.Zombies;

public sealed partial class ZombieSystem
{
    [Dependency] private ISerializationManager _recoverySerialization = default!;
    [Dependency] private HungerSystem _recoveryHunger = default!;
    [Dependency] private HandOrganSystem _handOrgans = default!;
    [Dependency] private BodySystem _recoveryBody = default!;
    [Dependency] private ExtraHandsEquipmentSystem _recoveryExtraHands = default!;
    [Dependency] private PacificationSystem _recoveryPacification = default!;
    [Dependency] private StatusEffectsSystem _recoveryStatusEffects = default!;
    [Dependency] private PullingSystem _recoveryPulling = default!;

    private void InitializeRecoveryState()
    {
        SubscribeLocalEvent<OrganComponent, BodyRelayedEvent<CollectRecoveryOrgansEvent>>(OnCollectRecoveryOrgans);
    }

    /// <summary>
    /// Capture only the state which conversion removes or overwrites; never save equipment containers or another body.
    /// </summary>
    private void CaptureRecoveryState(EntityUid patient)
    {
        // Never reuse a snapshot from an earlier conversion, even if another system removed the zombie marker.
        RemComp<ZombieRecoveryComponent>(patient);
        if (!HasComp<HumanoidProfileComponent>(patient) || !HasComp<BodyComponent>(patient) || HasComp<HTNComponent>(patient))
            return;

        if (!IsTreatableInfection(patient) || _faction.IsMember(patient, ZombieFaction) ||
            !_mind.TryGetMind(patient, out var mindId, out var mind))
            return;

        if (mind.OwnedEntity != patient)
            return;

        // The native blood replacement routine requires a nonempty reference solution for an existing bloodstream.
        if (TryComp<BloodstreamComponent>(patient, out var blood) && blood.BloodReferenceSolution.Volume <= FixedPoint2.Zero)
            return;

        var recovery = AddComp<ZombieRecoveryComponent>(patient);
        recovery.OriginalMind = mindId;
        recovery.HadInvalidSpawnTag = _tag.HasTag(patient, InvalidForGlobalSpawnSpellTag);
        recovery.HadCannotSuicideTag = _tag.HasTag(patient, CannotSuicideTag);
        recovery.HadCombatMode = HasComp<CombatModeComponent>(patient);
        recovery.CanDisarm = _combat.GetCanDisarm(patient);
        CollectRecoveryOrgans(patient, recovery.OriginalOrgans);

        if (TryComp<DamageableComponent>(patient, out var damage))
            recovery.DamageModifier = damage.DamageModifierSetId;

        if (TryComp<TemperatureDamageComponent>(patient, out var temperature))
            recovery.ColdDamage = new DamageSpecifier(temperature.ColdDamage);

        if (TryComp<BloodstreamComponent>(patient, out var bloodstream))
            recovery.BloodLossThreshold = bloodstream.BloodlossThreshold;

        if (TryComp<HungerComponent>(patient, out var hunger))
            recovery.Hunger = _recoveryHunger.GetHunger(hunger);

        Capture<RespiratorComponent>(patient, recovery);
        Capture<BarotraumaComponent>(patient, recovery);
        Capture<HungerComponent>(patient, recovery);
        Capture<ThirstComponent>(patient, recovery);
        Capture<ReproductiveComponent>(patient, recovery);
        Capture<ReproductivePartnerComponent>(patient, recovery);
        Capture<LegsParalyzedComponent>(patient, recovery);
        Capture<ComplexInteractionComponent>(patient, recovery);
        Capture<LanguageComponent>(patient, recovery);
        Capture<SentienceTargetComponent>(patient, recovery);
        if (TryComp<PacifiedComponent>(patient, out var pacification))
        {
            recovery.PacificationWasStatusOwned =
                _recoveryStatusEffects.IsComponentOwnedByStatusEffect<PacifiedComponent>(patient, "Pacified");
            recovery.Components.Add(typeof(PacifiedComponent), _recoveryPacification.GetRecoveryConfiguration(pacification));
        }
        Capture<PullerComponent>(patient, recovery);
        if (recovery.Components.TryGetValue(typeof(PullerComponent), out var puller))
            _recoveryPulling.ClearRecoveryPull((PullerComponent) puller);

        Capture<HandsComponent>(patient, recovery);
        Capture<StaminaResistanceComponent>(patient, recovery);
        Capture<ReplacementAccentComponent>(patient, recovery);
        Capture<MeleeWeaponComponent>(patient, recovery);
        Capture<PryingComponent>(patient, recovery);
        Capture<AutoEmoteComponent>(patient, recovery);
        Capture<EmoteOnDamageComponent>(patient, recovery);
        Capture<NpcFactionMemberComponent>(patient, recovery);
    }

    private void CollectRecoveryOrgans(EntityUid patient, Dictionary<ProtoId<OrganCategoryPrototype>, EntityUid> organs)
    {
        if (!TryComp<BodyComponent>(patient, out var body))
            return;

        var ev = new CollectRecoveryOrgansEvent(organs);
        _recoveryBody.RelayEvent((patient, body), ref ev);
    }

    private void OnCollectRecoveryOrgans(Entity<OrganComponent> ent, ref BodyRelayedEvent<CollectRecoveryOrgansEvent> args)
    {
        if (ent.Comp.Category is { } category)
            args.Args.Organs.TryAdd(category, ent.Owner);
    }

    [ByRefEvent]
    private readonly record struct CollectRecoveryOrgansEvent(Dictionary<ProtoId<OrganCategoryPrototype>, EntityUid> Organs);

    private void Capture<T>(EntityUid patient, ZombieRecoveryComponent recovery) where T : Component
    {
        if (TryComp<T>(patient, out var component))
            recovery.Components.Add(typeof(T), (Component) _recoverySerialization.CreateCopy(component, notNullableOverride: true));
    }

    private void RestoreRecoveryPacification(EntityUid patient, ZombieRecoveryComponent recovery)
    {
        if (!recovery.Components.ContainsKey(typeof(PacifiedComponent)))
            return;

        if (recovery.PacificationWasStatusOwned)
        {
            // A temporary Pax/Harai effect only survives while its original status still owns the component.
            if (_recoveryStatusEffects.IsComponentOwnedByStatusEffect<PacifiedComponent>(patient, "Pacified", requireUnexpired: true))
                Restore<PacifiedComponent>(patient, recovery);

            return;
        }

        // Permanent pacifism must not be lost when a temporary effect applied to the zombie expires.
        var wasTemporary = _recoveryStatusEffects.ReleaseStatusComponentOwnership<PacifiedComponent>(patient, "Pacified");
        Restore<PacifiedComponent>(patient, recovery, replace: wasTemporary);
    }

    private void Restore<T>(EntityUid patient, ZombieRecoveryComponent recovery, bool replace = false) where T : Component
    {
        if (replace)
            RemComp<T>(patient);

        if (!HasComp<T>(patient) && recovery.Components.TryGetValue(typeof(T), out var snapshot))
            AddComp(patient, snapshot);
    }

    /// <summary>
    /// Resolves the original and current components only when a field-level reversal is necessary.
    /// Missing originals are removed; missing current components are restored from their captured configuration.
    /// </summary>
    private bool ResolveChangedComponent<T>(EntityUid patient, ZombieRecoveryComponent recovery,
        [NotNullWhen(true)] out T? current, [NotNullWhen(true)] out T? original) where T : Component
    {
        current = null;
        original = null;
        if (!recovery.Components.TryGetValue(typeof(T), out var snapshot))
        {
            RemComp<T>(patient);
            return false;
        }

        original = (T) snapshot;
        if (TryComp(patient, out current))
            return true;

        AddComp(patient, original);
        return false;
    }

    private void RestoreCombatAndAccent(EntityUid patient, ZombieRecoveryComponent recovery)
    {
        if (ResolveChangedComponent<MeleeWeaponComponent>(patient, recovery, out var melee, out var originalMelee))
        {
            melee.Animation = originalMelee.Animation;
            melee.WideAnimation = originalMelee.WideAnimation;
            melee.AltDisarm = originalMelee.AltDisarm;
            melee.Range = originalMelee.Range;
            melee.Angle = originalMelee.Angle;
            melee.HitSound = originalMelee.HitSound;
            melee.Damage = originalMelee.Damage;
            Dirty(patient, melee);
        }

        if (ResolveChangedComponent<PryingComponent>(patient, recovery, out var prying, out var originalPrying))
        {
            prying.PryPowered = originalPrying.PryPowered;
            prying.Force = originalPrying.Force;
            prying.SpeedModifier = originalPrying.SpeedModifier;
            Dirty(patient, prying);
        }

        if (ResolveChangedComponent<StaminaResistanceComponent>(patient, recovery, out var stamina, out var originalStamina))
        {
            stamina.DamageCoefficient = originalStamina.DamageCoefficient;
            Dirty(patient, stamina);
        }

        if (ResolveChangedComponent<ReplacementAccentComponent>(patient, recovery, out var accent, out var originalAccent))
            accent.Accent = originalAccent.Accent;
    }

    private void RestoreFactions(EntityUid patient, ZombieRecoveryComponent recovery)
    {
        if (!TryComp<NpcFactionMemberComponent>(patient, out var current))
        {
            Restore<NpcFactionMemberComponent>(patient, recovery);
            return;
        }

        _faction.RemoveFaction((patient, current), ZombieFaction);
        if (recovery.Components.TryGetValue(typeof(NpcFactionMemberComponent), out var snapshot))
        {
            _faction.AddFactions((patient, current), ((NpcFactionMemberComponent) snapshot).Factions);
            return;
        }

        if (current.Factions.Count == 0 && current.AddFriendlyFactions == null && current.AddHostileFactions == null)
            RemComp(patient, current);
    }

    private static bool IsOriginalOrgan(ZombieRecoveryComponent recovery, Dictionary<ProtoId<OrganCategoryPrototype>, EntityUid> organs,
        ProtoId<OrganCategoryPrototype> category)
    {
        return recovery.OriginalOrgans.TryGetValue(category, out var original) &&
               organs.TryGetValue(category, out var current) && original == current;
    }

    /// <summary>
    /// Restore the same body in place. Damage, death history, jobs, inventory and mind ownership are not reset.
    /// </summary>
    private void RecoverZombie(EntityUid patient, ZombieRecoveryComponent recovery)
    {
        var zombie = Comp<ZombieComponent>(patient);
        // The current organ may belong to a donor; do not overwrite the appearance of a replacement.
        var organs = new Dictionary<ProtoId<OrganCategoryPrototype>, EntityUid>();
        CollectRecoveryOrgans(patient, organs);
        if (zombie.BeforeZombifiedProfiles != null)
            _visualBody.ApplyProfiles(patient, zombie.BeforeZombifiedProfiles.Where(x => IsOriginalOrgan(recovery, organs, x.Key)).ToDictionary());

        if (zombie.BeforeZombifiedMarkings != null)
            _visualBody.ApplyMarkings(patient, zombie.BeforeZombifiedMarkings.Where(x => IsOriginalOrgan(recovery, organs, x.Key)).ToDictionary());

        if (zombie.BeforeZombifiedBloodReagents.Volume > FixedPoint2.Zero)
            _bloodstream.ChangeBloodReagents(patient, zombie.BeforeZombifiedBloodReagents);
        if (recovery.BloodLossThreshold is { } bloodLossThreshold)
            _bloodstream.SetBloodLossThreshold(patient, bloodLossThreshold);

        _damageable.SetDamageModifierSetId(patient, recovery.DamageModifier);
        if (recovery.ColdDamage is { } coldDamage && TryComp<TemperatureDamageComponent>(patient, out var temperature))
            temperature.ColdDamage = coldDamage;

        RemComp<PendingZombieComponent>(patient);
        RemComp<ZombifyOnDeathComponent>(patient);
        // Detach the registered snapshot before zombie shutdown; the local recovery data is used for restoration below.
        RemComp<ZombieRecoveryComponent>(patient);
        RemComp<ZombieComponent>(patient);
        if (_role.MindHasRole<ZombieRoleComponent>(recovery.OriginalMind))
            _role.MindRemoveRole<ZombieRoleComponent>(recovery.OriginalMind);

        if (!recovery.HadInvalidSpawnTag)
            _tag.RemoveTag(patient, InvalidForGlobalSpawnSpellTag);

        if (!recovery.HadCannotSuicideTag)
            _tag.RemoveTag(patient, CannotSuicideTag);

        Restore<RespiratorComponent>(patient, recovery);
        Restore<BarotraumaComponent>(patient, recovery);
        Restore<HungerComponent>(patient, recovery);
        if (recovery.Hunger is { } hunger)
            _recoveryHunger.SetHunger(patient, hunger);

        Restore<ThirstComponent>(patient, recovery);
        Restore<ReproductiveComponent>(patient, recovery);
        Restore<ReproductivePartnerComponent>(patient, recovery);
        Restore<LegsParalyzedComponent>(patient, recovery);
        Restore<ComplexInteractionComponent>(patient, recovery);
        Restore<LanguageComponent>(patient, recovery);
        Restore<SentienceTargetComponent>(patient, recovery);
        Restore<PullerComponent>(patient, recovery);
        RestoreRecoveryPacification(patient, recovery);
        RestoreCombatAndAccent(patient, recovery);
        Restore<AutoEmoteComponent>(patient, recovery, replace: true);
        Restore<EmoteOnDamageComponent>(patient, recovery, replace: true);
        RestoreFactions(patient, recovery);

        if (recovery.Components.TryGetValue(typeof(HandsComponent), out var hands))
        {
            _hands.RestoreEmptyHandConfiguration(patient, (HandsComponent) hands);
            _handOrgans.RestoreOrganHands(patient);
            _recoveryExtraHands.RestoreEquippedHands(patient);
        }

        if (recovery.HadCombatMode)
            _combat.SetCanDisarm(patient, recovery.CanDisarm);
        else
            RemComp<CombatModeComponent>(patient);

        if (TryComp<HTNComponent>(patient, out var htn))
        {
            _npc.SleepNPC(patient, htn);
            RemComp(patient, htn);
        }

        _movementSpeedModifier.RefreshMovementSpeedModifiers(patient);
        _nameMod.RefreshNameModifiers(patient);
        _identity.QueueIdentityUpdate(patient);
    }
}
