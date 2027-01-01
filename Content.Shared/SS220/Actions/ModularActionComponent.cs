// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
// CrystallEdge (MIT), © 2017-2025 Space Wizards Federation. See NOTICE.CrystallEdge.md.

using Content.Shared.Actions;
using Content.Shared.EntityEffects;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Actions;

/// <summary>Declares server-side effects for a modular action. Cooldown and other costs are consumed when at least one effect was applied or its legacy handler ran.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ModularActionComponent : Component
{
    /// <summary>Effects applied to the performer.</summary>
    [DataField]
    public List<EntityEffect> CasterEffects = new();

    /// <summary>Effects applied only when the action supplies an entity target.</summary>
    [DataField]
    public List<EntityEffect> TargetEffects = new();

    /// <summary>Effects using the selected location or the caster location for instant actions.</summary>
    [DataField]
    public List<ModularPositionEffect> PositionEffects = new();
}

/// <summary>Describes effects at the selected position, including optional effects on nearby entities.</summary>
[DataDefinition]
public sealed partial class ModularPositionEffect
{
    /// <summary>Entities spawned at the location.</summary>
    [DataField]
    public List<EntProtoId> Spawn = new();

    /// <summary>Optional spell projectile launched towards the location.</summary>
    [DataField]
    public EntProtoId? Projectile;

    /// <summary>Search radius for area effects; nonpositive values disable area effects.</summary>
    [DataField]
    public float Radius;

    /// <summary>Optional restriction on recipients of area effects.</summary>
    [DataField]
    public EntityWhitelist? AreaWhitelist;

    /// <summary>Whether the caster can receive area effects.</summary>
    [DataField]
    public bool IncludeCaster;

    /// <summary>Effects applied to permitted entities in the radius.</summary>
    [DataField]
    public List<EntityEffect> AreaEffects = new();
}

public sealed partial class InstantModularActionEvent : InstantActionEvent;

public sealed partial class EntityModularActionEvent : EntityTargetActionEvent;

public sealed partial class WorldModularActionEvent : WorldTargetActionEvent;
