// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.NPC.Components;
using Content.Shared.Weapons.Melee;

namespace Content.Shared.SS220.Zombies.Cloning;

/// <summary>
/// Detached configuration of the components zombification modifies before normal body cloning.
/// It is not a snapshot of equipment, other entities, or the mind.
/// </summary>
public sealed class ZombieCloningState
{
    public PullerComponent? Puller;
    public MeleeWeaponComponent? MeleeWeapon;
    public NpcFactionMemberComponent? Faction;
    public DamageSpecifier? ColdDamage;
    public PacifiedComponent? Pacified;
}
