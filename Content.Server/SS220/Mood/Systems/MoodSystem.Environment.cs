// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Atmos.Rotting;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.SS220.Mood.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Mood.Systems;

public sealed partial class MoodSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>
    /// Geometric range in meters; this approximation does not trace walls or atmospheric propagation.
    /// </summary>
    private const float EnvironmentRange = 3f;

    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";

    private static readonly ProtoId<ReagentPrototype> Vomit = "Vomit";

    private static readonly TimeSpan EnvironmentInterval = TimeSpan.FromSeconds(1);

    private void InitializeEnvironment()
    {
        SubscribeLocalEvent<MoodComponent, MoveEvent>(OnObserverMoved);
        SubscribeLocalEvent<MoodEnvironmentChangedEvent>(OnEnvironmentChanged);
        SubscribeLocalEvent<PuddleComponent, ComponentShutdown>(OnPuddleRemoved);
        SubscribeLocalEvent<PuddleComponent, MoveEvent>(OnPuddleMoved);
        SubscribeLocalEvent<RottingComponent, ComponentStartup>(OnRottingStarted);
        SubscribeLocalEvent<RottingComponent, ComponentShutdown>(OnRottingStopped);
        SubscribeLocalEvent<RottingComponent, MoveEvent>(OnRottingMoved);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<MoodComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var mood, out var transform, out var meta))
        {
            if (!mood.Active || !mood.EnvironmentDirty || meta.EntityPaused || _timing.CurTime < mood.NextEnvironmentUpdate)
                continue;

            mood.EnvironmentDirty = false;
            mood.NextEnvironmentUpdate = _timing.CurTime + EnvironmentInterval;
            RefreshEnvironment((uid, mood), transform);
        }
    }

    private void OnObserverMoved(Entity<MoodComponent> ent, ref MoveEvent args)
    {
        ent.Comp.EnvironmentDirty = true;
    }

    private void MarkEnvironmentAround(EntityUid source)
    {
        MarkEnvironmentAt(Transform(source).Coordinates);
    }

    private void MarkEnvironmentAt(EntityCoordinates coordinates)
    {
        // Detaching children during map deletion raises MoveEvent after the map's broadphase is removed.
        if (!TryComp(coordinates.EntityId, out TransformComponent? transform) ||
            transform.MapUid is not { } map || TerminatingOrDeleted(map))
            return;

        foreach (var observer in _lookup.GetEntitiesInRange<MoodComponent>(coordinates, EnvironmentRange))
            observer.Comp.EnvironmentDirty = true;
    }

    private void OnEnvironmentChanged(ref MoodEnvironmentChangedEvent args) => MarkEnvironmentAround(args.Source);

    private void OnPuddleRemoved(Entity<PuddleComponent> ent, ref ComponentShutdown args) => MarkEnvironmentAround(ent);

    private void OnRottingStarted(Entity<RottingComponent> ent, ref ComponentStartup args) => MarkEnvironmentAround(ent);

    private void OnRottingStopped(Entity<RottingComponent> ent, ref ComponentShutdown args) => MarkEnvironmentAround(ent);

    /// <summary>
    /// Invalidates both positions so characters left behind also lose the source's moodlet.
    /// </summary>
    private void MarkMovedEnvironment(EntityUid source, ref MoveEvent args)
    {
        MarkEnvironmentAround(source);
        MarkEnvironmentAt(args.OldPosition);
    }

    private void OnPuddleMoved(Entity<PuddleComponent> ent, ref MoveEvent args) => MarkMovedEnvironment(ent, ref args);

    private void OnRottingMoved(Entity<RottingComponent> ent, ref MoveEvent args) => MarkMovedEnvironment(ent, ref args);

    private void RefreshEnvironment(Entity<MoodComponent> ent, TransformComponent transform)
    {
        var dirty = false;
        var puddles = ent.Comp.NearbyPuddles;
        puddles.Clear();
        _lookup.GetEntitiesInRange(transform.Coordinates, EnvironmentRange, puddles);
        foreach (var puddle in puddles)
        {
            if (TerminatingOrDeleted(puddle) ||
                !_solutions.TryGetSolution(puddle.Owner, puddle.Comp.SolutionName, out _, out var solution))
                continue;

            if (solution.GetTotalPrototypeQuantity(Blood) > 0 || solution.GetTotalPrototypeQuantity(Vomit) > 0)
            {
                dirty = true;
                break;
            }
        }
        if (dirty)
            _mood.TryAddMoodlet((ent.Owner, ent.Comp), "MoodletDirtyEnvironment");
        else
            _mood.TryRemoveMoodlet((ent.Owner, ent.Comp), "environment");

        var rotting = ent.Comp.NearbyRotting;
        rotting.Clear();
        _lookup.GetEntitiesInRange(transform.Coordinates, EnvironmentRange, rotting);
        var smells = false;
        foreach (var source in rotting)
        {
            if (source.Owner != ent.Owner && !TerminatingOrDeleted(source))
            {
                smells = true;
                break;
            }
        }
        if (smells)
            _mood.TryAddMoodlet((ent.Owner, ent.Comp), "MoodletBadSmell");
        else
            _mood.TryRemoveMoodlet((ent.Owner, ent.Comp), "smell");
    }
}
