// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Cloning.Events;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.SS220.Zombies.Cloning;
using Content.Shared.Temperature.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Zombies;
using Robust.Shared.Serialization.Manager;

namespace Content.Server.Zombies;

public sealed partial class ZombieSystem
{
    [Dependency] private ISerializationManager _cloningSerialization = default!;
    [Dependency] private PullingSystem _cloningPulling = default!;
    [Dependency] private PacificationSystem _cloningPacification = default!;

    private void CaptureZombieCloningState(EntityUid patient, ZombieComponent zombie)
    {
        if (!HasComp<HumanoidProfileComponent>(patient))
            return;

        var state = new ZombieCloningState
        {
            Puller = CopyCloningComponent<PullerComponent>(patient),
            MeleeWeapon = CopyCloningComponent<MeleeWeaponComponent>(patient),
            Faction = CopyCloningComponent<NpcFactionMemberComponent>(patient),
            Pacified = _cloningPacification.GetPermanentCloningConfiguration(patient),
        };

        // A clone must never inherit the old entity's pull relationship or throw cooldown.
        if (state.Puller is { } puller)
        {
            _cloningPulling.ClearRecoveryPull(puller);
            puller.NextThrow = TimeSpan.Zero;
        }

        if (TryComp<TemperatureDamageComponent>(patient, out var temperature))
            state.ColdDamage = new DamageSpecifier(temperature.ColdDamage);

        zombie.CloningState = state;
    }

    private T? CopyCloningComponent<T>(EntityUid patient) where T : Component
    {
        return TryComp<T>(patient, out var component)
            ? _cloningSerialization.CreateCopy(component, notNullableOverride: true)
            : null;
    }

    private void RestoreZombieCloningState(ZombieComponent zombie, CloningEvent args)
    {
        if (zombie.CloningState is not { } state)
            return;

        var clone = args.CloneUid;
        var copied = args.Settings.Components;
        var events = args.Settings.EventComponents;

        if (events.Contains(Factory.GetComponentName<PullerComponent>()))
            RestoreCloningComponent(clone, state.Puller);

        if (copied.Contains(Factory.GetComponentName<MeleeWeaponComponent>()))
            RestoreCloningMelee(clone, state.MeleeWeapon);

        if (copied.Contains(Factory.GetComponentName<NpcFactionMemberComponent>()))
        {
            RestoreCloningComponent(clone, state.Faction);
            // Initial infected already receive the Zombie faction before transformation.
            if (TryComp<NpcFactionMemberComponent>(clone, out var faction))
                _faction.RemoveFaction((clone, faction), ZombieFaction);
        }

        if (copied.Contains(Factory.GetComponentName<TemperatureDamageComponent>()) &&
            state.ColdDamage is { } coldDamage && TryComp<TemperatureDamageComponent>(clone, out var temperature))
        {
            temperature.ColdDamage = new DamageSpecifier(coldDamage);
        }

        if (events.Contains(Factory.GetComponentName<PacifiedComponent>()))
            RestoreCloningComponent(clone, state.Pacified);
    }

    private void RestoreCloningComponent<T>(EntityUid clone, T? original) where T : Component
    {
        RemComp<T>(clone);
        if (original != null)
            AddComp(clone, _cloningSerialization.CreateCopy(original, notNullableOverride: true));
    }

    private void RestoreCloningMelee(EntityUid clone, MeleeWeaponComponent? original)
    {
        if (original == null)
        {
            RemComp<MeleeWeaponComponent>(clone);
            return;
        }

        if (!TryComp<MeleeWeaponComponent>(clone, out var melee))
        {
            AddComp(clone, _cloningSerialization.CreateCopy(original, notNullableOverride: true));
            return;
        }

        // Revert just the fields changed by the bite transformation, preserving other clone settings.
        var snapshot = _cloningSerialization.CreateCopy(original, notNullableOverride: true);
        melee.Animation = snapshot.Animation;
        melee.WideAnimation = snapshot.WideAnimation;
        melee.AltDisarm = snapshot.AltDisarm;
        melee.Range = snapshot.Range;
        melee.Angle = snapshot.Angle;
        melee.HitSound = snapshot.HitSound;
        melee.Damage = snapshot.Damage;
        Dirty(clone, melee);
    }
}
