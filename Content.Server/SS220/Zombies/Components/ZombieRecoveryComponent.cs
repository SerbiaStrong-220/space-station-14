// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Zombies;
using Content.Shared.SS220.Zombies.Events;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Body;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Zombies.Components;

/// <summary>
/// Round-local restoration data for the original mind and the properties overwritten by zombification.
/// No hands, held objects, organs, minds or other entities are spawned from this record.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(ZombieSystem), Other = AccessPermissions.Read)]
public sealed partial class ZombieRecoveryComponent : Component
{
    public EntityUid OriginalMind;
    public ZombieRecoveryDoAfterEvent? ActiveTreatment;
    public DoAfterId? TreatmentId;
    public EntityUid? TreatingUser;
    public EntityUid? TreatmentSolution;
    public TimeSpan NextMaterialCheck;
    public readonly Dictionary<Type, Component> Components = new();
    public ProtoId<DamageModifierSetPrototype>? DamageModifier;
    public DamageSpecifier? ColdDamage;
    public float? BloodLossThreshold;
    public float? Hunger;
    public bool? CanDisarm;
    public bool HadCombatMode;
    public bool PacificationWasStatusOwned;
    public bool HadInvalidSpawnTag;
    public bool HadCannotSuicideTag;
    public readonly Dictionary<ProtoId<OrganCategoryPrototype>, EntityUid> OriginalOrgans = new();
}
