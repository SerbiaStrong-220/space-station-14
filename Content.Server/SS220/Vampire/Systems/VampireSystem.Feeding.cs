// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Server.SS220.Vampire.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.Drunk;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Kitchen.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.SS220.Grab;
using Content.Shared.SS220.Ipc;
using Content.Shared.SS220.Vampire;
using Content.Shared.SS220.Vampire.Events;
using Content.Shared.Stacks;
using Content.Shared.SSDIndicator;
using Content.Shared.StatusEffectNew;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedDrunkSystem _drunk = default!;
    [Dependency] private StatusEffectsSystem _effects = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private PullingSystem _feedingPulling = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedAudioSystem _feedingAudio = default!;

    private static readonly ProtoId<TagPrototype> BloodpackTag = "Bloodpack";
    private static readonly EntProtoId MonkeyPrototype = "MobMonkey";
    private static readonly EntProtoId SyndicateMonkeyPrototype = "MobBaseSyndicateMonkey";
    private static readonly EntProtoId SeeingRainbowEffect = "StatusEffectSeeingRainbow";

    private static readonly ProtoId<ReagentPrototype>[] EdibleBlood =
        ["Blood", "CopperBlood", "AmmoniaBlood", "SulfurBlood", "InsectBlood", "ZombieBlood"];

    private static readonly TimeSpan SipInterval = TimeSpan.FromSeconds(3.5);
    private static readonly TimeSpan FeedCooldown = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BloodReactionDuration = TimeSpan.FromSeconds(10);

    private static readonly SoundSpecifier FeedingHeartbeat = new SoundPathSpecifier("/Audio/SS220/Effects/Heartbeat/heartbeat.ogg");

    private const int SipVolume = 50;
    private const float ContainerDrinkVolume = 50f;
    private const float AnimalBloodEfficiency = 0.5f;
    private const float SipRange = 1.6f;
    private const float MinimumDrinkVolume = 1f;

    private void InitializeFeeding()
    {
        SubscribeLocalEvent<VampireComponent, VampireSipDoAfterEvent>(OnSipCompleted);
    }

    private bool TryBeginFeed(Entity<VampireComponent> ent)
    {
        if (ent.Comp.Prey != null)
        {
            StopFeeding(ent);
            return true;
        }

        if (_hands.TryGetActiveItem(ent.Owner, out var item))
        {
            if (TryDrinkStoredBlood(ent, item.Value))
            {
                EndFeedCooldown(ent);
                return true;
            }
        }

        if (ent.Comp.Blood >= Capacity)
            return false;

        if (!TryGetFeedTarget(ent, out var prey, out var target))
            return false;

        ent.Comp.Prey = prey;
        ent.Comp.PreyMind = target.Mind;
        ent.Comp.ContinuousFeedBlood = FixedPoint2.Zero;

        if (!StartSipCycle(ent, prey))
        {
            ent.Comp.Prey = null;
            ent.Comp.PreyMind = null;
            ent.Comp.FeedDoAfter = null;
            return false;
        }

        if (ent.Comp.Actions.TryGetValue(VampireAbility.Feed, out var action))
        {
            _actions.SetUseDelay(action, null);
            _actions.SetToggled(action, true);
        }

        _popup.PopupEntity(Loc.GetString("vampire-feed-start"), ent.Owner, ent.Owner);
        _popup.PopupEntity(Loc.GetString("vampire-feed-victim-start"), prey, prey);
        PlayHeartbeat(ent, prey);

        return true;
    }

    /// <summary>
    /// Both participants see a native private progress bar on their own entity.
    /// Only completion of the vampire's action can cause blood transfer.
    /// </summary>
    private bool StartSipCycle(Entity<VampireComponent> ent, EntityUid prey)
    {
        ent.Comp.SipCompleted = false;
        ent.Comp.NextSip = _timing.CurTime + SipInterval;

        var sip = new DoAfterArgs(EntityManager, ent.Owner, SipInterval, new VampireSipDoAfterEvent(), ent.Owner, prey)
        {
            Hidden = true,
            DistanceThreshold = SipRange,
            BreakOnDamage = true,
            CancelDuplicate = false,
        };

        if (!_doAfter.TryStartDoAfter(sip, out ent.Comp.FeedDoAfter))
            return false;

        // Feeding has its own fixed cadence, not a generic work/skill delay. Native DoAfter
        // applies global and trait multipliers during startup, so align the display/complete
        // time with the original vampire interval. NextSip also guards instant do-afters.
        sip.Delay = SipInterval;

        // The victim's bar is explanatory, not an interaction or permission to draw blood.
        // It must not be prevented by restraint, stun, or unrelated hand actions.
        var indicator = new DoAfterArgs(EntityManager, prey, SipInterval, new VampirePreyProgressEvent(), prey, ent.Owner)
        {
            Hidden = true,
            RequireCanInteract = false,
            DistanceThreshold = null,
            CancelDuplicate = false,
        };

        if (_doAfter.TryStartDoAfter(indicator, out ent.Comp.PreyDoAfter))
        {
            // Native traits/global modifiers run during startup. The explanatory bar follows
            // the actual duration of the vampire's action rather than the victim's traits.
            indicator.Delay = SipInterval;
        }

        return true;
    }

    /// <summary>
    /// The original heartbeat is a single 0.435-second cycle. Play it once per second,
    /// rather than looping it at an unintended 138 beats per minute.
    /// </summary>
    private void PlayHeartbeat(Entity<VampireComponent> ent, EntityUid prey)
    {
        _feedingAudio.Stop(ent.Comp.FeedingAudio);
        ent.Comp.FeedingAudio = _feedingAudio.PlayGlobal(FeedingHeartbeat, Filter.Entities(ent.Owner, prey), false,
            AudioParams.Default.WithVolume(-2f))?.Entity;
        ent.Comp.NextHeartbeat = _timing.CurTime + HeartbeatInterval;
    }

    private void OnSipCompleted(Entity<VampireComponent> ent, ref VampireSipDoAfterEvent args)
    {
        if (ent.Comp.Prey is not { } prey || args.Target != prey || args.Handled)
            return;

        args.Handled = true;

        if (args.Cancelled)
        {
            StopFeeding(ent);
            return;
        }

        ent.Comp.SipCompleted = true;
    }

    private bool CanBeginFeed(Entity<VampireComponent> ent)
    {
        if (ent.Comp.Prey != null)
            return true;

        if (ent.Comp.Blood >= Capacity)
            return false;

        var availableCapacity = Capacity - ent.Comp.Blood;
        if (availableCapacity >= MinimumDrinkVolume &&
            _hands.TryGetActiveItem(ent.Owner, out var item))
        {
            var storedVolume = GetBloodpackVolume(item.Value);

            if (storedVolume > 0 && storedVolume <= availableCapacity)
                return true;

            if (_solutions.TryGetDrainableSolution(item.Value, out _, out var contents) &&
                HasEdibleBlood(contents))
                return true;
        }

        return TryGetFeedTarget(ent, out _, out _);
    }

    private bool TryGetFeedTarget(Entity<VampireComponent> ent, out EntityUid prey, out FeedTarget info)
    {
        prey = default;
        info = default;
        TryComp<GrabberComponent>(ent, out var grabber);
        var heldTarget = grabber?.Grabbing ?? _feedingPulling.GetPulling(ent.Owner);
        if (heldTarget is not { } target || !CanSip(ent, target, out info, grabber))
            return false;

        prey = target;
        return true;
    }

    private static bool IsEdibleBlood(string reagentPrototype)
    {
        foreach (var blood in EdibleBlood)
        {
            if (blood.Id == reagentPrototype)
                return true;
        }

        return false;
    }

    private static bool HasEdibleBlood(Solution contents)
    {
        foreach (var reagent in contents.Contents)
        {
            if (IsEdibleBlood(reagent.Reagent.Prototype))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Matches the native extractor yield of SS220 medical stacks rather than hard-coding blood pack contents.
    /// </summary>
    private float GetBloodpackVolume(EntityUid item)
    {
        if (!_tags.HasTag(item, BloodpackTag) || !TryComp<StackComponent>(item, out var stack))
            return 0f;

        if (_stacks.GetCount((item, stack)) <= 0)
            return 0f;

        if (!TryComp<ExtractableComponent>(item, out var extract) || extract.JuiceSolution == null)
            return 0f;

        double amount = 0;

        foreach (var reagent in extract.JuiceSolution.Contents)
        {
            if (IsEdibleBlood(reagent.Reagent.Prototype))
            {
                amount += (float) reagent.Quantity;
            }
        }

        return (float) amount;
    }

    private bool TryDrinkBloodpack(Entity<VampireComponent> ent, EntityUid item)
    {
        var amount = GetBloodpackVolume(item);

        // A stack charge is indivisible: do not consume a whole pack for a partial gain.
        if (amount <= 0 || amount > Capacity - ent.Comp.Blood)
            return false;

        if (!_stacks.TryUse(item, 1))
            return false;

        ent.Comp.Blood += amount;
        return true;
    }

    private bool TryDrinkStoredBlood(Entity<VampireComponent> ent, EntityUid item)
    {
        if (TryDrinkBloodpack(ent, item))
            return true;

        if (!_solutions.TryGetDrainableSolution(item, out var solution, out var contents))
            return false;

        return TryDrinkSolution(ent, solution.Value, contents, ContainerDrinkVolume);
    }

    private readonly record struct FeedTarget(ProtoId<SpeciesPrototype>? Species, bool Animal, EntityUid? Mind, bool Player);

    private bool CanSip(Entity<VampireComponent> ent, EntityUid prey, out FeedTarget info, GrabberComponent? grabber = null)
    {
        info = default;
        if (prey == ent.Owner || TerminatingOrDeleted(ent.Owner) || TerminatingOrDeleted(prey) ||
            EntityManager.IsQueuedForDeletion(ent.Owner) || EntityManager.IsQueuedForDeletion(prey))
            return false;

        if (!_mobs.IsAlive(ent) || !_mobs.IsAlive(prey))
            return false;

        var grabbed = Resolve(ent.Owner, ref grabber, false) && grabber.Grabbing == prey;
        if (!grabbed && _feedingPulling.GetPulling(ent.Owner) != prey)
            return false;

        if (!TryComp<BloodstreamComponent>(prey, out var stream) || HasComp<IpcComponent>(prey))
            return false;

        TryComp<HumanoidProfileComponent>(prey, out var profile);
        var animal = profile == null;
        if (animal && !IsMonkey(prey))
            return false;

        // The native monkeys can be pulled, but are not SS220-grabbable. Only that
        // specific food source can use the ordinary pull instead of a combat grab.
        if (!animal && !grabbed)
            return false;

        // Diona and slime still cause their intentional adverse feeding reaction. Other
        // bodies must actually have eligible blood, not a food or chemical substitute.
        if (!RejectsBlood(profile?.Species) && !HasEdibleBlood(stream.BloodReferenceSolution))
            return false;

        if (!CanFeedOnMind(ent.Owner, out _, out _) || !CanFeedOnMind(prey, out var mind, out var player))
            return false;

        // A new occupant of a body must begin a new feed. Never inherit a previous session's DNA progress.
        if (ent.Comp.Prey == prey && ent.Comp.PreyMind != mind)
            return false;

        if (!_interaction.InRangeUnobstructed(ent.Owner, prey, SipRange))
            return false;

        info = new FeedTarget(profile?.Species, animal, mind, player);
        return true;
    }

    private static bool RejectsBlood(ProtoId<SpeciesPrototype>? species)
    {
        return species == SlimePerson || species == Diona;
    }

    /// <summary>
    /// NPCs remain food sources, but an absent player cannot be drained on an abandoned body.
    /// This is checked at the start and again before every transfer, including on disconnect.
    /// </summary>
    private bool CanFeedOnMind(EntityUid body, out EntityUid? mindId, out bool player)
    {
        mindId = null;
        player = false;
        if (!_minds.TryGetMind(body, out var owner, out var mind))
            return true;

        mindId = owner;
        if (mind.UserId is not { } user)
            return mind.OriginalOwnerUserId == null;

        if (TryComp<SSDIndicatorComponent>(body, out var ssd) && ssd.IsSSD)
            return false;

        if (!_players.TryGetSessionById(user, out var session) || session.Status != SessionStatus.InGame || session.AttachedEntity != body)
            return false;

        player = true;
        return true;
    }

    private bool IsMonkey(EntityUid uid)
    {
        if (Prototype(uid) is not { } prototype)
            return false;

        foreach (var parent in _prototypes.EnumerateParents(prototype, includeSelf: true))
        {
            if (parent.ID == MonkeyPrototype.Id || parent.ID == SyndicateMonkeyPrototype.Id)
                return true;
        }

        return false;
    }

    private FixedPoint2 DrawBlood(EntityUid prey, FixedPoint2 maximum, bool rejectsBlood)
    {
        if (!TryComp<BloodstreamComponent>(prey, out var stream))
            return FixedPoint2.Zero;

        if (!_solutions.TryGetSolution(prey, stream.BloodSolutionName, out var solution, out var blood))
            return FixedPoint2.Zero;

        // Snapshot because removing a reagent mutates the solution while the sip is processed.
        // Only remove blood-type reagents present in this species' own reference solution.
        FixedPoint2 removed = 0;

        foreach (var reagent in blood.Contents.ToArray())
        {
            if (removed >= maximum)
                break;

            if (!rejectsBlood && !IsEdibleBlood(reagent.Reagent.Prototype))
                continue;

            var reference = stream.BloodReferenceSolution.GetTotalPrototypeQuantity(reagent.Reagent.Prototype);

            if (reference <= 0)
                continue;

            var amount = FixedPoint2.Min(reagent.Quantity, maximum - removed);

            if (amount > 0)
            {
                removed += _solutions.RemoveReagent(solution.Value, reagent.Reagent, amount);
            }
        }

        return removed;
    }

    private bool TryDrinkSolution(Entity<VampireComponent> ent,
        Entity<SolutionComponent> solution,
        Solution contents,
        float maximum)
    {
        var room = FixedPoint2.New(Math.Min(maximum, Capacity - ent.Comp.Blood));

        if (room < MinimumDrinkVolume)
            return false;

        FixedPoint2 drawn = 0;

        // Snapshot because RemoveReagent mutates contents.
        foreach (var reagent in contents.Contents.ToArray())
        {
            if (!IsEdibleBlood(reagent.Reagent.Prototype))
            {
                continue;
            }

            drawn += _solutions.RemoveReagent(
                solution,
                reagent.Reagent,
                FixedPoint2.Min(reagent.Quantity, room - drawn));

            if (drawn >= room)
            {
                break;
            }
        }

        ent.Comp.Blood += (float) drawn;
        return drawn > 0;
    }

    private void Sip(Entity<VampireComponent> ent, EntityUid prey)
    {
        if (!CanSip(ent, prey, out var target))
        {
            StopFeeding(ent);
            return;
        }

        var species = target.Species;
        var rejectsBlood = RejectsBlood(species);
        var room = Math.Max(0f, Capacity - ent.Comp.Blood);
        var maximum = rejectsBlood ? SipVolume : Math.Min(SipVolume, target.Animal ? room / AnimalBloodEfficiency : room);
        var actual = DrawBlood(prey, FixedPoint2.New(maximum), rejectsBlood);
        if (actual <= 0)
        {
            StopFeeding(ent);
            return;
        }

        var credited = rejectsBlood ? 0f : (float) actual * (target.Animal ? AnimalBloodEfficiency : 1f);
        ent.Comp.Blood += credited;

        // NPCs, player-controlled animals and stored blood cannot grant player experience.
        // Diona and slime grant experience from actual drawn fluid but no usable reserve or DNA.
        if (target.Player && !target.Animal)
        {
            AwardFeedingExperience(ent, actual);
            if (!rejectsBlood)
                RecordDnaSample(ent, prey, actual);
        }

        if (species == Arachnid || species == Moth)
            _drunk.TryApplyDrunkenness(ent, BloodReactionDuration);

        if (species == Vox)
            _effects.TryAddStatusEffectDuration(ent.Owner, SeeingRainbowEffect, BloodReactionDuration);

        if (rejectsBlood)
            ent.Comp.CoughUntil = _timing.CurTime + BloodReactionDuration;

        var feedback = rejectsBlood
            ? Loc.GetString("vampire-feed-rejected")
            : Loc.GetString("vampire-feed-success", ("amount", credited));

        _popup.PopupEntity(feedback, ent.Owner, ent.Owner);
        _popup.PopupEntity(Loc.GetString("vampire-feed-victim-success"), prey, prey);
        RefreshBlood(ent);

        // Native mob state, not an artificial percentage of the victim's blood, ends the feed.
        if (actual < SipVolume || ent.Comp.Blood >= Capacity || !_mobs.IsAlive(prey))
        {
            StopFeeding(ent);
            return;
        }

        if (!StartSipCycle(ent, prey))
            StopFeeding(ent);
    }

    private void StopFeeding(Entity<VampireComponent> ent, bool notify = true)
    {
        if (ent.Comp.Prey is not { } prey)
            return;

        ent.Comp.Prey = null;
        ent.Comp.PreyMind = null;
        ent.Comp.ContinuousFeedBlood = FixedPoint2.Zero;
        ent.Comp.SipCompleted = false;

        if (_doAfter.IsRunning(ent.Comp.FeedDoAfter))
        {
            _doAfter.Cancel(ent.Comp.FeedDoAfter);
        }

        if (_doAfter.IsRunning(ent.Comp.PreyDoAfter))
        {
            _doAfter.Cancel(ent.Comp.PreyDoAfter);
        }

        ent.Comp.FeedDoAfter = null;
        ent.Comp.PreyDoAfter = null;
        ent.Comp.FeedingAudio = _feedingAudio.Stop(ent.Comp.FeedingAudio);

        if (!TerminatingOrDeleted(ent.Owner))
        {
            EndFeedCooldown(ent);
            RefreshBook(ent);

            if (notify)
            {
                _popup.PopupEntity(Loc.GetString("vampire-feed-stopped"), ent.Owner, ent.Owner);
            }
        }

        if (notify && !TerminatingOrDeleted(prey))
        {
            _popup.PopupEntity(Loc.GetString("vampire-feed-victim-stop"), prey, prey);
        }
    }

    private void EndFeedCooldown(Entity<VampireComponent> ent)
    {
        if (!ent.Comp.Actions.TryGetValue(VampireAbility.Feed, out var action))
            return;

        _actions.SetToggled(action, false);
        _actions.SetUseDelay(action, FeedCooldown);
        _actions.SetCooldown(action, FeedCooldown);
    }
}
