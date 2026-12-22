// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Robust.Shared.Containers;

namespace Content.Server.SS220.Destructible.Thresholds.Behaviors;

/// <summary>
/// Applies the specified damage to all entities directly contained
/// in any of the owner's containers when a damage threshold is reached.
/// Damage ignores resistances.
/// </summary>
[DataDefinition]
public sealed partial class DamageAllContainedEntitiesBehavior : IThresholdBehavior
{
    /// <summary>
    /// The types and amounts of damage applied to each contained entity.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier Damage { get; set; } = new();

    /// <summary>
    /// Collects entities from all the owner's containers and applies
    /// damage to each of them, ignoring resistances.
    /// </summary>
    /// <remarks>
    /// Targets are collected before applying damage because damaging
    /// an entity may change the contents of its container.
    /// </remarks>
    /// <param name="owner">The entity whose damage threshold was reached.</param>
    /// <param name="system">The system executing the threshold behavior.</param>
    /// <param name="cause">The entity that caused the threshold to be reached, if any.</param>
    public void Execute(EntityUid owner, DestructibleSystem system, EntityUid? cause = null)
    {
        if (!system.EntityManager.TryGetComponent<ContainerManagerComponent>(owner, out var containerManager))
            return;

        var damageableSystem = system.EntityManager.System<DamageableSystem>();

        var targets = containerManager.Containers.Values.SelectMany(container => container.ContainedEntities).ToArray();

        foreach (var entity in targets)
        {
            damageableSystem.TryChangeDamage(entity, Damage, true, origin: owner);
        }
    }
}
