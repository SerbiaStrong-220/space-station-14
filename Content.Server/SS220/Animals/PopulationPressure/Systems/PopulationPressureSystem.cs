// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Interaction;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.SS220.Animals.PopulationPressure.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Animals.PopulationPressure.Systems;

/// <summary>
/// Lets crowded NPC populations fight in melee without creating permanent faction hostilities.
/// </summary>
public sealed partial class PopulationPressureSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InteractionSystem _interaction = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private NPCCombatSystem _npcCombat = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;

    // Bound broadphase and obstruction checks even if hundreds of animals spawn in one tick.
    private static readonly TimeSpan BatchInterval = TimeSpan.FromSeconds(0.5);
    private const int ChecksPerBatch = 4;
    private const int CandidatesPerBatch = 64;
    private const int VisibilityChecksPerPopulationSlot = 4;

    private readonly HashSet<Entity<PopulationPressureComponent>> _nearby = [];
    private readonly List<Entity<PopulationPressureComponent>> _visibilityCandidates = [];
    private readonly List<EntityUid> _pendingChecks = [];
    // Stable round-robin queue. Nodes are allocated only on component initialization,
    // removed by lifecycle, and moved in O(1) without restarting an ECS query.
    private readonly LinkedList<EntityUid> _candidates = new();
    private readonly Dictionary<EntityUid, LinkedListNode<EntityUid>> _candidateNodes = [];
    private TimeSpan _nextBatch;

    public override void Initialize()
    {
        base.Initialize();
        // If a normal NPC attack and a crowd fight are both due, the crowd fight consumes the same weapon cooldown.
        UpdatesBefore.Add(typeof(NPCCombatSystem));
        SubscribeLocalEvent<PopulationPressureComponent, ComponentStartup>(OnPressureStartup);
        SubscribeLocalEvent<PopulationPressureComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<PopulationPressureComponent, ComponentShutdown>(OnPressureShutdown);
    }

    public override void Shutdown()
    {
        _candidates.Clear();
        _candidateNodes.Clear();
        _pendingChecks.Clear();
        _nearby.Clear();
        _visibilityCandidates.Clear();
        base.Shutdown();
    }

    private void OnPressureStartup(Entity<PopulationPressureComponent> ent, ref ComponentStartup args)
    {
        if (!_candidateNodes.ContainsKey(ent.Owner))
            _candidateNodes.Add(ent.Owner, _candidates.AddLast(ent.Owner));
    }

    private void OnMapInit(Entity<PopulationPressureComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.NextCheck != default)
            return;

        var interval = ent.Comp.CheckInterval.TotalSeconds;
        if (interval <= 0)
            return;

        // Animals which hatch together should not all query the same area in the same frame.
        ent.Comp.NextCheck = _timing.CurTime + TimeSpan.FromSeconds(_random.NextFloat(0, (float) interval));
    }

    private void OnPressureShutdown(Entity<PopulationPressureComponent> ent, ref ComponentShutdown args)
    {
        RemoveCandidate(ent.Owner);
    }

    private void RemoveCandidate(EntityUid uid)
    {
        if (_candidateNodes.Remove(uid, out var node))
            _candidates.Remove(node);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_npc.Enabled || !_npcCombat.Enabled)
            return;

        var now = _timing.CurTime;
        if (now < _nextBatch)
            return;

        _nextBatch = now + BatchInterval;
        _pendingChecks.Clear();

        // Inspect at most one round of the queue, and never an unbounded prefix of the ECS query.
        var candidates = Math.Min(CandidatesPerBatch, _candidates.Count);
        for (var i = 0; i < candidates && _pendingChecks.Count < ChecksPerBatch; i++)
        {
            if (_candidates.First is not { } node)
                break;

            var uid = node.Value;
            if (!TryComp<PopulationPressureComponent>(uid, out var pressure) || pressure.Deleted ||
                TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
            {
                RemoveCandidate(uid);
                continue;
            }

            // Preserve round-robin order for both selected and skipped animals.
            _candidates.RemoveFirst();
            _candidates.AddLast(node);

            if (IsPaused(uid) || Transform(uid).MapID == MapId.Nullspace ||
                !HasComp<ActiveNPCComponent>(uid) || !TryComp<MeleeWeaponComponent>(uid, out var weapon))
            {
                continue;
            }

            if (now < pressure.NextCheck || now < pressure.NextFight || !IsConfigured(pressure))
                continue;

            if (weapon.NextAttack > now)
            {
                pressure.NextCheck = weapon.NextAttack;
                continue;
            }

            // Do not catch up missed checks after lag or an extended pause.
            pressure.NextCheck = now + pressure.CheckInterval;
            _pendingChecks.Add(uid);
        }

        // Damage can delete an animal or remove ActiveNPC. Never mutate the enumerated components mid-scan.
        foreach (var uid in _pendingChecks)
        {
            if (!TryComp<PopulationPressureComponent>(uid, out var pressure) || pressure.NextFight > now)
                continue;

            if (!IsEligible((uid, pressure)) || !TryComp(uid, out TransformComponent? xform))
                continue;

            if (!TryComp<MeleeWeaponComponent>(uid, out var weapon) || weapon.NextAttack > now)
                continue;

            TryFight((uid, pressure), xform, weapon, now);
        }

        _nearby.Clear();
        _visibilityCandidates.Clear();
    }

    private void TryFight(Entity<PopulationPressureComponent> animal, TransformComponent xform,
        MeleeWeaponComponent weapon, TimeSpan now)
    {
        var pressure = animal.Comp;
        _nearby.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, pressure.Radius, _nearby, LookupFlags.Uncontained | LookupFlags.Approximate);

        // Avoid raycasts when the approximate lookup cannot contain enough animals.
        if (_nearby.Count < pressure.PopulationLimit)
            return;

        Entity<PopulationPressureComponent>? opponent = null;
        var population = 1;
        var visibilityChecks = 0;
        var visibilityBudget = (long) pressure.PopulationLimit * VisibilityChecksPerPopulationSlot;

        // Rotate the broadphase result when its size exceeds the raycast budget, so a stable
        // hash-set prefix behind walls cannot permanently hide an otherwise eligible enclosure.
        _visibilityCandidates.Clear();
        _visibilityCandidates.AddRange(_nearby);
        var first = _visibilityCandidates.Count > visibilityBudget ? _random.Next(_visibilityCandidates.Count) : 0;
        for (var i = 0; i < _visibilityCandidates.Count; i++)
        {
            var other = _visibilityCandidates[(first + i) % _visibilityCandidates.Count];
            if (other.Owner == animal.Owner || other.Comp.Group != pressure.Group)
                continue;

            if (other.Comp.Faction != pressure.Faction)
                continue;

            if (!IsEligible(other) || !TryComp(other, out TransformComponent? otherXform))
                continue;

            if (!xform.Coordinates.TryDistance(EntityManager, otherXform.Coordinates, out var distance) || distance > pressure.Radius)
                continue;

            // Do not mistake animals behind a wall or a closed door for a crowded enclosure.
            if (++visibilityChecks > visibilityBudget)
                break;

            if (!_interaction.InRangeUnobstructed(animal.Owner, other.Owner, pressure.Radius))
                continue;

            population++;

            if (opponent == null && IsAvailableOpponent(animal.Owner, other, weapon.Range, distance, now))
                opponent = other;

            if (population > pressure.PopulationLimit && opponent != null)
                break;
        }

        if (population <= pressure.PopulationLimit || opponent is not { } target)
            return;

        // Both animals participate, but neither is locked into combat or gains a faction exception.
        pressure.NextFight = now + pressure.CheckInterval;
        target.Comp.NextFight = now + target.Comp.CheckInterval;
        Attack(animal, target);
        Attack(target, animal);
    }

    private bool IsAvailableOpponent(EntityUid animal, Entity<PopulationPressureComponent> other,
        float attackRange, float distance, TimeSpan now)
    {
        if (now < other.Comp.NextFight || distance > attackRange)
            return false;

        if (!TryComp(other, out MeleeWeaponComponent? weapon) || weapon.NextAttack > now)
            return false;

        if (distance > weapon.Range)
            return false;

        return !_factions.IsIgnored(animal, other.Owner) && !_factions.IsIgnored(other.Owner, animal);
    }

    private static bool IsConfigured(PopulationPressureComponent pressure)
    {
        return pressure.Enabled && pressure.CheckInterval > TimeSpan.Zero && pressure.PopulationLimit > 0 &&
               pressure.Radius > 0 && float.IsFinite(pressure.Radius);
    }

    private bool IsEligible(Entity<PopulationPressureComponent> animal)
    {
        var uid = animal.Owner;
        if (animal.Comp.Deleted || !IsConfigured(animal.Comp))
            return false;

        if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) || IsPaused(uid))
            return false;

        if (Transform(uid).MapID == MapId.Nullspace)
            return false;

        if (!_mobState.IsAlive(uid) || !HasComp<ActiveNPCComponent>(uid))
            return false;

        if (!TryComp<HTNComponent>(uid, out var htn) || !htn.Enabled)
            return false;

        if (HasComp<ActorComponent>(uid) || HasComp<ZombieComponent>(uid))
            return false;

        if (_containers.IsEntityOrParentInContainer(uid))
            return false;

        if (TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind)
            return false;

        // The original, exclusive faction also excludes conversions that add a new hostile faction
        // without removing the original one.
        if (!TryComp<NpcFactionMemberComponent>(uid, out var faction) || faction.Factions.Count != 1)
            return false;

        return _factions.IsMember((uid, faction), animal.Comp.Faction.Id);
    }

    private void Attack(Entity<PopulationPressureComponent> attacker, Entity<PopulationPressureComponent> target)
    {
        // The previous strike can kill a participant or change its state. Validate again before retaliation.
        if (!IsEligible(attacker) || !IsEligible(target))
            return;

        if (attacker.Comp.Group != target.Comp.Group || attacker.Comp.Faction != target.Comp.Faction)
            return;

        if (_factions.IsIgnored(attacker.Owner, target.Owner) || !TryComp(attacker, out MeleeWeaponComponent? weapon))
            return;

        if (!_interaction.InRangeUnobstructed(attacker.Owner, target.Owner, weapon.Range))
            return;

        // Use the animal's innate attack and the same cooldown / attack blockers as ordinary melee.
        // Never equip a weapon, alter a faction, switch combat mode or target a nearby bystander.
        _melee.AttemptLightAttack(attacker.Owner, attacker.Owner, weapon, target.Owner, checkCombatMode: false);
    }
}
