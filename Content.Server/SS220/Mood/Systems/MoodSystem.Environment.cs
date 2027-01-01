// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Fluids.Components;
using Content.Shared.Humanoid;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.SS220.Mood.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Mood.Systems;

public sealed partial class MoodSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ChatSystem _emotes = default!;

    private const float EnvironmentRange = 7f;
    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";
    private static readonly ProtoId<ReagentPrototype> Vomit = "Vomit";
    private static readonly EntProtoId VisualHorror = "MoodletVisualHorror";
    private static readonly TimeSpan EnvironmentInterval = TimeSpan.FromSeconds(1);

    private void InitializeEnvironment()
    {
        SubscribeLocalEvent<MoodComponent, MoveEvent>(OnObserverMoved);
        SubscribeLocalEvent<MoodComponent, BlindnessChangedEvent>(OnObserverBlindnessChanged);
        SubscribeLocalEvent<MoodEnvironmentChangedEvent>(OnEnvironmentChanged);
        SubscribeLocalEvent<PuddleComponent, ComponentShutdown>(OnPuddleRemoved);
        SubscribeLocalEvent<PuddleComponent, MoveEvent>(OnPuddleMoved);
        SubscribeLocalEvent<MobStateChangedEvent>(OnCorpseStateChanged);
        SubscribeLocalEvent<MobStateComponent, MoveEvent>(OnCorpseMoved);
        SubscribeLocalEvent<MobStateComponent, ComponentShutdown>(OnCorpseRemoved);
        SubscribeLocalEvent<OccluderComponent, DoorStateChangedEvent>(OnEnvironmentDoorChanged);
        SubscribeLocalEvent<OccluderComponent, ComponentShutdown>(OnEnvironmentOccluderRemoved);
        SubscribeLocalEvent<OccluderComponent, MapInitEvent>(OnEnvironmentOccluderAdded);
    }

    public override void Update(float frameTime)
    {
        UpdateEpisodes();
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MoodComponent, MoodVisualMemoryComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var mood, out var memory, out var transform, out var meta))
        {
            if (!mood.Active || meta.EntityPaused || now < mood.NextEnvironmentUpdate)
                continue;

            var elapsed = now - mood.NextEnvironmentUpdate + EnvironmentInterval;
            mood.NextEnvironmentUpdate = now + EnvironmentInterval;
            memory.Clock += elapsed;
            if (!mood.EnvironmentDirty && !memory.HasVisibleScene && memory.Exposure <= TimeSpan.Zero)
                continue;

            mood.EnvironmentDirty = false;
            RefreshEnvironment((uid, mood), memory, transform, elapsed);
        }
    }

    private void OnObserverMoved(Entity<MoodComponent> ent, ref MoveEvent args) => ent.Comp.EnvironmentDirty = true;

    private void OnObserverBlindnessChanged(Entity<MoodComponent> ent, ref BlindnessChangedEvent args) => ent.Comp.EnvironmentDirty = true;

    private void MarkEnvironmentAround(EntityUid source)
    {
        if (TryComp<TransformComponent>(source, out var transform))
            MarkEnvironmentAt(transform.Coordinates);
    }

    private void MarkEnvironmentAt(EntityCoordinates coordinates)
    {
        // Map deletion raises child moves after the map's broadphase has already gone away.
        if (!TryComp(coordinates.EntityId, out TransformComponent? transform) ||
            transform.MapUid is not { } map || TerminatingOrDeleted(map))
            return;

        foreach (var observer in _lookup.GetEntitiesInRange<MoodComponent>(coordinates, EnvironmentRange))
            observer.Comp.EnvironmentDirty = true;
    }

    private void OnEnvironmentChanged(ref MoodEnvironmentChangedEvent args) => MarkEnvironmentAround(args.Source);

    private void OnPuddleRemoved(Entity<PuddleComponent> ent, ref ComponentShutdown args) => MarkEnvironmentAround(ent);

    private void OnCorpseStateChanged(MobStateChangedEvent args) => MarkEnvironmentAround(args.Target);

    private void OnCorpseRemoved(Entity<MobStateComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.CurrentState == MobState.Dead)
            MarkEnvironmentAround(ent);
    }

    private void OnEnvironmentDoorChanged(Entity<OccluderComponent> ent, ref DoorStateChangedEvent args) => MarkEnvironmentAround(ent);

    private void OnEnvironmentOccluderRemoved(Entity<OccluderComponent> ent, ref ComponentShutdown args) => MarkEnvironmentAround(ent);

    private void OnEnvironmentOccluderAdded(Entity<OccluderComponent> ent, ref MapInitEvent args) => MarkEnvironmentAround(ent);

    private void MarkMovedEnvironment(EntityUid source, ref MoveEvent args)
    {
        MarkEnvironmentAround(source);
        MarkEnvironmentAt(args.OldPosition);
    }

    private void OnPuddleMoved(Entity<PuddleComponent> ent, ref MoveEvent args) => MarkMovedEnvironment(ent, ref args);

    private void OnCorpseMoved(Entity<MobStateComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.CurrentState == MobState.Dead)
            MarkMovedEnvironment(ent, ref args);
    }

    private bool CanSeeHorror(EntityUid observer, EntityUid source, float range)
    {
        return !TerminatingOrDeleted(source) &&
            _containers.IsInSameOrTransparentContainer(observer, source, userSeeInsideSelf: false) &&
            _examine.InRangeUnOccluded(observer, source, range, ignoreInsideBlocker: false);
    }

    private void RefreshEnvironment(Entity<MoodComponent> ent, MoodVisualMemoryComponent memory,
        TransformComponent transform, TimeSpan elapsed)
    {
        var canSee = (!TryComp<BlindableComponent>(ent, out var blind) || !blind.IsBlind) &&
            (!TryComp<MobStateComponent>(ent, out var mob) || mob.CurrentState == MobState.Alive);
        var severitySquared = 0f;
        var shockSquared = 0f;
        var bloodShockSquared = 0f;
        var bloodVolume = 0f;
        memory.VisibleFluids.Clear();
        if (canSee)
        {
            memory.Puddles.Clear();
            _lookup.GetEntitiesInRange(transform.Coordinates, memory.Range, memory.Puddles);
            foreach (var puddle in memory.Puddles)
            {
                if (!CanSeeHorror(ent, puddle, memory.Range) ||
                    !_solutions.TryGetSolution(puddle.Owner, puddle.Comp.SolutionName, out _, out var solution))
                    continue;

                var volume = (solution.GetTotalPrototypeQuantity(Blood) + solution.GetTotalPrototypeQuantity(Vomit)).Float();
                if (volume <= 0f)
                    continue;

                var sourceTransform = Transform(puddle);
                if ((sourceTransform.GridUid ?? sourceTransform.MapUid) is not { } anchor)
                    continue;
                var cell = (anchor, _transform.GetGridOrMapTilePosition(puddle, sourceTransform));
                memory.VisibleFluids.TryGetValue(cell, out var current);
                memory.VisibleFluids[cell] = current + volume;
                bloodVolume += volume;
            }

            foreach (var (cell, volume) in memory.VisibleFluids)
            {
                var severity = volume >= memory.LargeBloodVolume ? memory.LargePuddlePenalty :
                    volume >= memory.SmallBloodVolume ? memory.SmallPuddlePenalty : 0f;
                if (severity <= 0f)
                    continue;

                severitySquared += severity * severity;
                memory.BloodMemory.TryGetValue(cell, out var previous);
                if (memory.Clock - previous.Seen > memory.MemoryDuration)
                    previous.Severity = 0f;
                var shock = severity >= memory.LargePuddlePenalty ? memory.LargePuddleShock : memory.SmallPuddleShock;
                var previousShock = previous.Severity >= memory.LargePuddlePenalty ? memory.LargePuddleShock :
                    previous.Severity > 0f ? memory.SmallPuddleShock : 0f;
                bloodShockSquared += Math.Max(0f, shock * shock - previousShock * previousShock);
                if (!memory.BloodMemory.ContainsKey(cell) && memory.BloodMemory.Count >= memory.MemoryLimit)
                    ForgetOldestBlood(memory);
                memory.BloodMemory[cell] = (Math.Max(severity, previous.Severity), memory.Clock);
            }

            // A new tile is not necessarily new blood: the fluid system splits existing puddles when spreading.
            if (bloodVolume > memory.BloodScenePeakVolume + 0.001f)
                shockSquared += bloodShockSquared;
            memory.BloodScenePeakVolume = Math.Max(memory.BloodScenePeakVolume, bloodVolume);

            memory.Corpses.Clear();
            _lookup.GetEntitiesInRange(transform.Coordinates, memory.Range, memory.Corpses);
            foreach (var corpse in memory.Corpses)
            {
                if (corpse.Owner == ent.Owner || corpse.Comp.CurrentState != MobState.Dead ||
                    !CanSeeHorror(ent, corpse, memory.Range))
                    continue;

                var humanoid = HasComp<HumanoidProfileComponent>(corpse);
                var small = TryComp<ItemComponent>(corpse, out var item) &&
                    _prototypes.Index(item.Size) <= _prototypes.Index(memory.SmallCorpseSize);
                var severity = humanoid ? memory.HumanoidCorpsePenalty :
                    small ? memory.SmallCorpsePenalty : memory.AnimalCorpsePenalty;
                severitySquared += severity * severity;
                var seen = memory.CorpseMemory.TryGetValue(corpse, out var previous);
                if (!seen || memory.Clock - previous > memory.MemoryDuration)
                {
                    var shock = humanoid ? severity * 0.75f : severity * 0.5f;
                    shockSquared += shock * shock;
                }
                if (!seen && memory.CorpseMemory.Count >= memory.MemoryLimit)
                    ForgetOldestCorpse(memory);
                memory.CorpseMemory[corpse] = memory.Clock;
            }
        }

        if (bloodVolume <= 0f)
            memory.BloodScenePeakVolume = 0f;

        var adaptation = ResolveHorrorReaction(memory);
        memory.HasVisibleScene = severitySquared > 0f;
        if (memory.HasVisibleScene)
        {
            memory.Exposure = TimeSpan.FromSeconds(Math.Min(memory.FullHabituation.TotalSeconds,
                (memory.Exposure + elapsed).TotalSeconds));
            if (_mood.TryAddMoodlet((ent.Owner, ent.Comp), VisualHorror))
                _mood.TrySetMoodletChange((ent.Owner, ent.Comp), "visual-horror", -Math.Min(memory.MaximumMoodPenalty,
                    MathF.Sqrt(severitySquared)) * adaptation);

            var shock = Math.Min(memory.MaximumShock, MathF.Sqrt(shockSquared)) * adaptation;
            if (shock > 0f && _mood.TryAdjustSanity((ent.Owner, ent.Comp), -shock) && memory.Clock >= memory.NextScream)
            {
                memory.NextScream = memory.Clock + memory.ScreamInterval;
                if (shock >= memory.ScreamThreshold)
                    _emotes.TryEmoteWithChat(ent, "Scream", ChatTransmitRange.Normal);
                else
                    _popup.PopupEntity(Loc.GetString("mood-horror-startled"), ent, ent);
            }
        }
        else
        {
            // Habituation fades five times slower than it is acquired.
            memory.Exposure = TimeSpan.FromSeconds(Math.Max(0, memory.Exposure.TotalSeconds - elapsed.TotalSeconds / 5));
        }
    }

    private static float ResolveHorrorReaction(MoodVisualMemoryComponent memory)
    {
        var seconds = memory.Exposure.TotalSeconds;
        if (seconds <= memory.PartialHabituation.TotalSeconds)
            return (float)(1 - 0.5 * seconds / Math.Max(1, memory.PartialHabituation.TotalSeconds));
        var progress = Math.Clamp((seconds - memory.PartialHabituation.TotalSeconds) /
            Math.Max(1, (memory.FullHabituation - memory.PartialHabituation).TotalSeconds), 0, 1);
        return 0.5f + (memory.MinimumReaction - 0.5f) * (float) progress;
    }

    private static void ForgetOldestBlood(MoodVisualMemoryComponent memory)
    {
        var oldest = TimeSpan.MaxValue;
        (EntityUid, Vector2i) key = default;
        foreach (var (cell, value) in memory.BloodMemory)
        {
            if (value.Seen >= oldest)
                continue;
            oldest = value.Seen;
            key = cell;
        }
        memory.BloodMemory.Remove(key);
    }

    private static void ForgetOldestCorpse(MoodVisualMemoryComponent memory)
    {
        var oldest = TimeSpan.MaxValue;
        EntityUid key = default;
        foreach (var (source, seen) in memory.CorpseMemory)
        {
            if (seen >= oldest)
                continue;
            oldest = seen;
            key = source;
        }
        memory.CorpseMemory.Remove(key);
    }
}
