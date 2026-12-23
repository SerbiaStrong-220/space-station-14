// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Alert;
using Content.Shared.Mobs;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.SS220.ChangeSpeedDoAfters.Events;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.SS220.Mood.Events;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.SS220.Mood.Systems;

public sealed partial class SharedMoodSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private AlertsSystem _alerts = default!;

    private static readonly ProtoId<AlertPrototype> MoodAlert = "Mood";

    public override void Initialize()
    {
        SubscribeLocalEvent<MoodComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<MoodComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MoodComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MoodComponent, RefreshMovementSpeedModifiersEvent>(OnMovement);
        SubscribeLocalEvent<MoodComponent, BeforeDoAfterStartEvent>(OnDoAfter);
        SubscribeLocalEvent<MoodComponent, HungerGetDecayMultiplierEvent>(OnHungerDecay);
        SubscribeLocalEvent<MoodletComponent, StatusEffectAppliedEvent>(OnMoodletApplied);
        SubscribeLocalEvent<MoodletComponent, StatusEffectRemovedEvent>(OnMoodletRemoved);
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<MoodComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var mood, out var meta))
        {
            if (!mood.Active || meta.EntityPaused || _timing.CurTime < mood.NextUpdate)
                continue;

            var elapsed = (_timing.CurTime - mood.NextUpdate + mood.UpdateInterval).TotalSeconds;
            mood.NextUpdate = _timing.CurTime + mood.UpdateInterval;
            TryAdjustSanity((uid, mood), ResolveSanityRate(mood.Mood) * (float) elapsed);
        }
    }

    private void OnInit(Entity<MoodComponent> ent, ref ComponentInit args)
    {
        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.UpdateInterval;
    }

    private void OnMapInit(Entity<MoodComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.UpdateInterval;
        UpdateState(ent);
    }

    private void OnShutdown(Entity<MoodComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Active = false;
        _movement.RefreshMovementSpeedModifiers(ent);
        if (_net.IsClient || TerminatingOrDeleted(ent))
            return;

        _alerts.ClearAlert(ent.Owner, MoodAlert);
        _hunger.RefreshMoodDecayRate(ent.Owner);
        foreach (var effect in ent.Comp.Moodlets.Values)
        {
            if (!TerminatingOrDeleted(effect))
                QueueDel(effect);
        }
        ent.Comp.Moodlets.Clear();
    }

    /// <summary>
    /// Applies or refreshes a moodlet after MoodletAddAttemptEvent; category replacement occurs when the effect is applied.
    /// </summary>
    public bool TryAddMoodlet(Entity<MoodComponent?> ent, EntProtoId prototype)
    {
        if (_net.IsClient || !Resolve(ent.Owner, ref ent.Comp, false) || !ent.Comp.Active ||
            !_prototypes.Resolve(prototype, out var entityPrototype) ||
            !entityPrototype.TryGetComponent<MoodletComponent>(out var definition, _factory))
            return false;

        var attempt = new MoodletAddAttemptEvent(prototype);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return false;

        // Status effect deletion is deferred. Never refresh a replaced/expired instance awaiting deletion.
        if (_status.TryGetStatusEffect(ent, prototype, out var previous) && EntityManager.IsQueuedForDeletion(previous.Value))
            Del(previous.Value);

        return _status.TryUpdateStatusEffectDuration(ent, prototype, definition.Duration);
    }

    /// <summary>
    /// Removes a category from the total immediately; deletion of its status-effect entity is deferred.
    /// </summary>
    public bool TryRemoveMoodlet(Entity<MoodComponent?> ent, string category)
    {
        if (_net.IsClient || !Resolve(ent.Owner, ref ent.Comp, false) ||
            !ent.Comp.Moodlets.Remove(category, out var effect))
            return false;

        if (!TerminatingOrDeleted(effect))
            QueueDel(effect);
        Recalculate((ent.Owner, ent.Comp));
        return true;
    }

    /// <summary>
    /// Applies a finite point delta after SanityChangeAttemptEvent and clamps the result to the owner's bounds.
    /// Returns true for an accepted change even if clamping leaves the value unchanged.
    /// </summary>
    public bool TryAdjustSanity(Entity<MoodComponent?> ent, float change)
    {
        if (_net.IsClient || !Resolve(ent.Owner, ref ent.Comp, false) || !ent.Comp.Active || !float.IsFinite(change))
            return false;

        var attempt = new SanityChangeAttemptEvent(change);
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled || !float.IsFinite(attempt.Change))
            return false;

        ent.Comp.Sanity = Math.Clamp(ent.Comp.Sanity + attempt.Change, ent.Comp.MinimumSanity, ent.Comp.MaximumSanity);
        UpdateState((ent.Owner, ent.Comp));
        return true;
    }

    private void OnMoodletApplied(Entity<MoodletComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (_net.IsClient || !TryComp<MoodComponent>(args.Target, out var mood) || !mood.Active)
            return;

        if (mood.Moodlets.TryGetValue(ent.Comp.Category, out var previous) && previous != ent.Owner &&
            !TerminatingOrDeleted(previous))
            QueueDel(previous);

        mood.Moodlets[ent.Comp.Category] = ent;
        Recalculate((args.Target, mood));
    }

    private void OnMoodletRemoved(Entity<MoodletComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (_net.IsClient || !TryComp<MoodComponent>(args.Target, out var mood) ||
            !mood.Moodlets.TryGetValue(ent.Comp.Category, out var current) || current != ent.Owner)
            return;

        mood.Moodlets.Remove(ent.Comp.Category);
        Recalculate((args.Target, mood));
    }

    private void Recalculate(Entity<MoodComponent> ent)
    {
        var score = 0f;
        foreach (var effect in ent.Comp.Moodlets.Values)
        {
            if (!TryComp<MoodletComponent>(effect, out var moodlet))
                continue;

            score += moodlet.Change * Math.Max(0f,
                moodlet.Change >= 0f ? ent.Comp.PositiveMultiplier : ent.Comp.NegativeMultiplier);
        }
        ent.Comp.Score = score;
        UpdateState(ent);
    }

    /// <summary>
    /// Updates a variable-strength cause without creating another status effect or changing its lifetime.
    /// </summary>
    public bool TrySetMoodletChange(Entity<MoodComponent?> ent, string category, float change)
    {
        if (_net.IsClient || !float.IsFinite(change) || !Resolve(ent.Owner, ref ent.Comp, false) ||
            !ent.Comp.Active || !ent.Comp.Moodlets.TryGetValue(category, out var effect) ||
            !TryComp<MoodletComponent>(effect, out var moodlet) || TerminatingOrDeleted(effect))
            return false;

        moodlet.Change = change;
        Recalculate((ent.Owner, ent.Comp));
        return true;
    }

    private void UpdateState(Entity<MoodComponent> ent)
    {
        var previous = ent.Comp.MentalState;
        ent.Comp.Mood = ResolveMoodLevel(ent.Comp.Score);
        ent.Comp.MentalState = ResolveSanityLevel(ent.Comp.Sanity);
        Dirty(ent);
        _alerts.ShowAlert(ent.Owner, MoodAlert, (short) ent.Comp.Mood);
        if (previous != ent.Comp.MentalState)
        {
            _movement.RefreshMovementSpeedModifiers(ent);
            _hunger.RefreshMoodDecayRate(ent.Owner);
        }
        var changed = new MoodStateChangedEvent();
        RaiseLocalEvent(ent, ref changed);
    }

    private void OnMovement(Entity<MoodComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Active && ent.Comp.MovementMultipliers.TryGetValue(ent.Comp.MentalState, out var multiplier))
            args.ModifySpeed(multiplier, multiplier);
    }

    private void OnDoAfter(Entity<MoodComponent> ent, ref BeforeDoAfterStartEvent args)
    {
        if (!ent.Comp.Active)
            return;

        if (ent.Comp.DoAfterMultipliers.TryGetValue(ent.Comp.MentalState, out var multiplier))
            args.Args.DelayModifier *= multiplier;

        if (_net.IsClient || args.ShouldCancel)
            return;

        var attempt = new MoodWorkAttemptEvent(args.Args);
        RaiseLocalEvent(ent, ref attempt);
        args.ShouldCancel |= attempt.Cancelled;
    }

    private void OnHungerDecay(Entity<MoodComponent> ent, ref HungerGetDecayMultiplierEvent args)
    {
        if (ent.Comp.Active && ent.Comp.HungerMultipliers.TryGetValue(ent.Comp.MentalState, out var multiplier))
            args.Multiplier *= multiplier;
    }

    public static MoodLevel ResolveMoodLevel(float score) => score switch
    {
        <= -20f => MoodLevel.Depressed,
        < -15f => MoodLevel.VerySad,
        < -10f => MoodLevel.Sad,
        < -3f => MoodLevel.Down,
        < 2f => MoodLevel.Indifferent,
        < 6f => MoodLevel.Content,
        < 10f => MoodLevel.Happy,
        < 15f => MoodLevel.VeryHappy,
        _ => MoodLevel.Ecstatic,
    };

    public static SanityLevel ResolveSanityLevel(float sanity) => sanity switch
    {
        < 25f => SanityLevel.Insane,
        < 50f => SanityLevel.Crazy,
        < 75f => SanityLevel.Unstable,
        < 100f => SanityLevel.Disturbed,
        < 125f => SanityLevel.Neutral,
        _ => SanityLevel.Great,
    };

    public static float ResolveSanityRate(MoodLevel mood) => mood switch
    {
        MoodLevel.Depressed => -0.4f,
        MoodLevel.VerySad => -0.25f,
        MoodLevel.Sad => -0.15f,
        MoodLevel.Down => -0.05f,
        MoodLevel.Indifferent => 0.1f,
        MoodLevel.Content => 0.15f,
        MoodLevel.Happy => 0.2f,
        MoodLevel.VeryHappy => 0.25f,
        MoodLevel.Ecstatic => 0.4f,
        _ => throw new ArgumentOutOfRangeException(nameof(mood)),
    };
}
