// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Atmos.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.SS220.Body;
using Content.Shared.SS220.Pathology;
using Content.Shared.Temperature.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Body;

/// <summary>
/// Organs and body parts rot like corpses, but only out of a body: inside one they share the rot of the body
/// and take it along when extracted. Inserted back, the rot turns into damage of the organ: up to half of it gives the damage stacks,
/// from half the organ fails, a rotten one fails for good and poisons the body. Brains and prostheses don't rot.
/// An organ perishes whenever it is out of a body, even if it was never in one (e.g. grown in a biogenerator),
/// inside one it has no <see cref="PerishableComponent"/> and costs nothing to the rot updates,
/// a rotten one keeps only <see cref="RottingComponent"/> as the mark that it can't be repaired.
/// </summary>
public sealed partial class OrganRotSystem : EntitySystem
{
    [Dependency] private SharedRottingSystem _rotting = default!;
    [Dependency] private SharedPathologySystem _pathology = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    private static readonly ProtoId<PathologyPrototype> RottenFleshPathology = "RottenFlesh";

    /// <summary>
    /// The organ fails from this share of its rot time.
    /// </summary>
    private const float FailureRotFraction = 0.5f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<OrganRotComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<OrganRotComponent, OrganGotRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<OrganRotComponent, OrganGotInsertedEvent>(OnInserted);
        // before the pathologies are removed, which keep the failure of a rotten organ
        SubscribeLocalEvent<BodyComponent, RejuvenateEvent>(OnRejuvenate, before: [typeof(SharedPathologySystem)]);
    }

    /// <summary>
    /// The organs of a spawned body are spawned before they are inserted, they stop rotting with no rot on the insertion.
    /// </summary>
    private void OnMapInit(Entity<OrganRotComponent> ent, ref MapInitEvent args)
    {
        if (TryComp<OrganComponent>(ent, out var organ) && organ.Body is null && CanRot(ent))
            StartRotting(ent);
    }

    private void OnRemoved(Entity<OrganRotComponent> ent, ref OrganGotRemovedEvent args)
    {
        if (TerminatingOrDeleted(ent) || !CanRot(ent))
            return;

        var perishable = StartRotting(ent);

        if (TerminatingOrDeleted(args.Target))
            return;

        if (_rotting.IsRotten(ent))
            _pathology.TryChangePathologyStack(args.Target, RottenFleshPathology, -1);

        // a rotten organ comes with its rot, the new Perishable has to match it;
        // only a dead body rots, the rot left on a revived one is stale
        _rotting.TryGetRotFraction(perishable.AsNullable(), out var rot);
        if (_mobState.IsDead(args.Target) && _rotting.TryGetRotFraction(args.Target, out var bodyRot))
            rot = MathF.Max(rot, bodyRot);

        _rotting.TrySetRotFraction(perishable.AsNullable(), rot);

        // taken out of a frozen corpse the organ is still frozen, the body counts as cold as for its own rot
        if (TryComp<TemperatureComponent>(args.Target, out var bodyTemperature))
        {
            var temperature = bodyTemperature.CurrentTemperature;
            if (TryComp<InternalTemperatureComponent>(args.Target, out var internalTemperature))
                temperature = MathF.Min(temperature, internalTemperature.Temperature);

            _temperature.ForceChangeTemperature(ent, temperature);
        }
    }

    private void OnInserted(Entity<OrganRotComponent> ent, ref OrganGotInsertedEvent args)
    {
        // brains and prostheses don't rot
        if (!TryComp<PerishableComponent>(ent, out var perishable))
            return;

        RemComp<AtmosExposedComponent>(ent);

        if (TryComp<OrganComponent>(ent, out var organ) && organ.Category is { } category)
        {
            if (_rotting.IsRotten(ent))
            {
                ApplyRotDamage(args.Target, category, 1f);
                _pathology.TryAddOrStackPathology(args.Target, RottenFleshPathology);
            }
            else if (_rotting.TryGetRotFraction((ent, perishable), out var rot) && rot > 0f)
            {
                ApplyRotDamage(args.Target, category, rot);
            }
        }

        RemComp(ent, perishable);
    }

    private void OnRejuvenate(Entity<BodyComponent> ent, ref RejuvenateEvent args)
    {
        _body.TryGetOrgansWithComponent<RottingComponent>(ent.AsNullable(), out var organs);
        foreach (var organ in organs)
        {
            RemComp(organ, organ.Comp);
        }
    }

    /// <summary>
    /// The damage pathologies of the organ get stacks in proportion to the rot, from <see cref="FailureRotFraction"/> they fail.
    /// The stacks the organ already has are not lowered.
    /// </summary>
    private void ApplyRotDamage(EntityUid body, ProtoId<OrganCategoryPrototype> category, float rot)
    {
        foreach (var pathology in _prototype.EnumeratePrototypes<PathologyPrototype>())
        {
            if (!pathology.FailsOnRot || pathology.Organ != category)
                continue;

            if (rot >= FailureRotFraction)
            {
                _pathology.TryAddPathology(body, pathology.ID, level: pathology.Definition.Length - 1);
                continue;
            }

            var maxStacks = pathology.Definition[0].MaxStackCount;
            var stacks = Math.Min((int) (rot / FailureRotFraction * maxStacks), maxStacks - 1);
            if (stacks < SharedPathologySystem.OneStack)
                continue;

            if (!TryComp<PathologyHolderComponent>(body, out var holder)
                || !holder.ActivePathologies.TryGetValue(pathology.ID, out var data))
            {
                _pathology.TryAddOrStackPathology(body, pathology.ID, stacks);
                continue;
            }

            if (data.Level == 0 && data.StackCount < stacks)
                _pathology.TryChangePathologyStack(body, pathology.ID, stacks - data.StackCount);
        }
    }

    private Entity<PerishableComponent> StartRotting(Entity<OrganRotComponent> ent)
    {
        var perishable = _rotting.EnsurePerishable(ent, ent.Comp.RotAfter);
        EnsureComp<AtmosExposedComponent>(ent);
        return perishable;
    }

    private bool CanRot(EntityUid organ)
    {
        return !HasComp<BrainComponent>(organ) && !HasComp<ProsthesisComponent>(organ);
    }
}
