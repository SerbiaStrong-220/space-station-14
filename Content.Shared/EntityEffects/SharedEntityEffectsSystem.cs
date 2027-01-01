using Content.Shared.Administration.Logs;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.EntityConditions;
using Content.Shared.FixedPoint;
using Content.Shared.Random.Helpers;
using Robust.Shared.Timing;

namespace Content.Shared.EntityEffects;

/// <summary>
/// This handles entity effects.
/// Specifically it handles the receiving of events for causing entity effects, and provides
/// public API for other systems to take advantage of entity effects.
/// </summary>
public sealed partial class SharedEntityEffectsSystem : EntitySystem, IEntityEffectRaiser
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ISharedAdminLogManager _adminLog = default!;
    [Dependency] private readonly SharedEntityConditionsSystem _condition = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ReactiveComponent, ReactionEntityEvent>(OnReactive);
    }

    private void OnReactive(Entity<ReactiveComponent> entity, ref ReactionEntityEvent args)
    {
        var scale = args.ReagentQuantity.Quantity.Float();

        if (args.Reagent.ReactiveEffects != null && entity.Comp.ReactiveGroups != null)
        {
            foreach (var (key, val) in args.Reagent.ReactiveEffects)
            {
                if (!val.Methods.Contains(args.Method))
                    continue;

                if (!entity.Comp.ReactiveGroups.TryGetValue(key, out var group))
                    continue;

                if (!group.Contains(args.Method))
                    continue;

                ApplyEffects(entity, val.Effects, scale);
            }
        }

        if (entity.Comp.Reactions != null)
        {
            foreach (var entry in entity.Comp.Reactions)
            {
                if (!entry.Methods.Contains(args.Method))
                    continue;

                if (entry.Reagents == null || entry.Reagents.Contains(args.Reagent.ID))
                    ApplyEffects(entity, entry.Effects, scale);
            }
        }
    }

    /// <inheritdoc cref="ApplyEffects(EntityUid,EntityEffect[],float,EntityUid?)"/>
    public void ApplyEffects(EntityUid target, EntityEffect[] effects, FixedPoint2 scale, EntityUid? user = null)
    {
        ApplyEffects(target, effects, scale.Float(), user); //SS220-actions-refactor
    }

    /// <summary>
    /// Applies a list of entity effects to a target entity.
    /// </summary>
    /// <param name="target">Entity being targeted by the effects</param>
    /// <param name="effects">Effects we're applying to the entity</param>
    /// <param name="scale">Optional scale multiplier for the effects</param>
    /// <param name="user">The entity causing the effect.</param>
    public void ApplyEffects(EntityUid target, EntityEffect[] effects, float scale = 1f, EntityUid? user = null)
    {
        // do all effects, if conditions apply
        foreach (var effect in effects)
        {
            TryApplyEffect(target, effect, scale, user);
        }
    }

    /// <summary>
    /// Applies an entity effect to a target if all conditions pass.
    /// </summary>
    /// <param name="target">Target we're applying an effect to</param>
    /// <param name="effect">Effect we're applying</param>
    /// <param name="scale">Optional scale multiplier for the effect.</param>
    /// <param name="user">The entity causing the effect.</param>
    /// <returns>True if all conditions pass, preserving legacy chemistry semantics.</returns> //SS220-actions-refactor
    public bool TryApplyEffect(EntityUid target, EntityEffect effect, float scale = 1f, EntityUid? user = null)
    {
        return TryApplyEffectInternal(target, effect, scale, user, out _); //SS220-actions-refactor
    }

    //SS220-actions-refactor begin
    /// <summary>
    /// Applies a checked effect and reports whether it was applied, not applied, or dispatched to a legacy handler.
    /// Unlike <see cref="TryApplyEffect(EntityUid, EntityEffect, float, EntityUid?)"/>, passing the conditions alone does not count as application.
    /// </summary>
    public EntityEffectResult ApplyCheckedEffect(EntityUid target, EntityEffect effect, float scale = 1f, EntityUid? user = null)
    {
        TryApplyEffectInternal(target, effect, scale, user, out var result);
        return result;
    }

    private bool TryApplyEffectInternal(EntityUid target, EntityEffect effect, float scale, EntityUid? user, out EntityEffectResult result)
    {
        result = EntityEffectResult.NotApplied;
        if (TerminatingOrDeleted(target) || !float.IsFinite(scale) || scale < effect.MinScale)
            return false;

        // TODO: Replace with proper random prediciton when it exists.
        if (effect.Probability <= 1f && !SharedRandomExtensions.PredictedProb(_timing, effect.Probability, GetNetEntity(target), GetNetEntity(user)))
        {
            return false;
        }

        // See if conditions apply
        if (!_condition.TryConditions(target, effect.Conditions))
            return false;

        result = ApplyEffectInternal(target, effect, scale, user);
        return true;
    }
    //SS220-actions-refactor end

    /// <summary>
    /// Applies an <see cref="EntityEffect"/> to a given target.
    /// This doesn't check conditions so you should only call this if you know what you're doing!
    /// </summary>
    /// <param name="target">Target we're applying an effect to</param>
    /// <param name="effect">Effect we're applying</param>
    /// <param name="scale">Optional scale multiplier for the effect.</param>
    /// <param name="user">The entity causing the effect.</param>
    public void ApplyEffect(EntityUid target, EntityEffect effect, float scale = 1f, EntityUid? user = null)
    {
        ApplyEffectInternal(target, effect, scale, user); //SS220-actions-refactor
    }

    private EntityEffectResult ApplyEffectInternal(EntityUid target, EntityEffect effect, float scale, EntityUid? user) //SS220-actions-refactor
    {
        // Clamp the scale if the effect doesn't allow scaling.
        if (!effect.Scaling)
            scale = Math.Min(scale, 1f);

        if (effect.Impact is { } level)
        {
            _adminLog.Add(
                effect.LogType,
                level,
                $"Entity effect {effect.GetType().Name:effect}"
                + $" applied on entity {target:entity}"
                + $" at {Transform(target).Coordinates:coordinates}"
                + $" with a scale multiplier of {scale}"
            );
        }

        return effect.RaiseEvent(target, this, scale, user); //SS220-actions-refactor
    }

    /// <summary>
    /// Raises an effect to an entity. You should not be calling this unless you know what you're doing.
    /// </summary>
    public EntityEffectResult RaiseEffectEvent<T>(EntityUid target, T effect, float scale, EntityUid? user) where T : EntityEffectBase<T> //SS220-actions-refactor
    {
        var effectEv = new EntityEffectEvent<T>(effect, scale, user);
        RaiseLocalEvent(target, ref effectEv);
        return effectEv.Result; //SS220-actions-refactor
    }
}

/// <summary>
/// This is a basic abstract entity effect containing all the data an entity effect needs to affect entities with effects...
/// </summary>
/// <typeparam name="T">The Component that is required for the effect</typeparam>
/// <typeparam name="TEffect">The Entity Effect itself</typeparam>
public abstract partial class EntityEffectSystem<T, TEffect> : EntitySystem where T : Component where TEffect : EntityEffectBase<TEffect>
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<T, EntityEffectEvent<TEffect>>(OnEffect); //SS220-actions-refactor
    }

    //SS220-actions-refactor begin
    private void OnEffect(Entity<T> entity, ref EntityEffectEvent<TEffect> args)
    {
        var result = EffectWithResult(entity, ref args);
        if ((int) result > (int) args.Result)
            args.Result = result;
    }

    /// <summary>
    /// Override when a handler can determine its outcome. Return NotApplied only if no effect occurred;
    /// otherwise an action may skip its cost. Legacy handlers are conservatively unconfirmed.
    /// </summary>
    protected virtual EntityEffectResult EffectWithResult(Entity<T> entity, ref EntityEffectEvent<TEffect> args)
    {
        Effect(entity, ref args);
        return EntityEffectResult.Unconfirmed;
    }
    //SS220-actions-refactor end

    protected abstract void Effect(Entity<T> entity, ref EntityEffectEvent<TEffect> args);
}

/// <summary>
/// Used to raise an EntityEffect without losing the type of effect.
/// </summary>
public interface IEntityEffectRaiser
{
    EntityEffectResult RaiseEffectEvent<T>(EntityUid target, T effect, float scale, EntityUid? user) where T : EntityEffectBase<T>; //SS220-actions-refactor
}
