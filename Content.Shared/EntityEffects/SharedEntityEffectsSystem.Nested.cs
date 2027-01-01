using Robust.Shared.Prototypes;

namespace Content.Shared.EntityEffects;

/// <summary>
/// Entity effects API counterparts using <see cref="EntityEffectPrototype"/> instead of <see cref="EntityEffect"/>.
// </summary>
public sealed partial class SharedEntityEffectsSystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;

    /// <summary>
    /// <c>TryApplyEffect</c> overload using a <see cref="EntityEffectPrototype"/> instead of <see cref="EntityEffect"/>.
    /// </summary>
    public void TryApplyEffect(EntityUid target, [ForbidLiteral] ProtoId<EntityEffectPrototype> id, float scale = 1f, EntityUid? user = null)
    {
        ApplyCheckedEffect(target, id, scale, user); //SS220-actions-refactor
    }

    //SS220-actions-refactor begin
    /// <summary>
    /// Checks the prototype's conditions, applies its effects, and returns their strongest application result.
    /// </summary>
    public EntityEffectResult ApplyCheckedEffect(EntityUid target, ProtoId<EntityEffectPrototype> id, float scale = 1f, EntityUid? user = null)
    {
        var proto = _proto.Index(id);
        if (TerminatingOrDeleted(target) || !float.IsFinite(scale) || !_condition.TryConditions(target, proto.Conditions))
            return EntityEffectResult.NotApplied;

        var result = EntityEffectResult.NotApplied;
        foreach (var effect in proto.Effects)
        {
            if (TerminatingOrDeleted(target))
                break;

            var next = ApplyCheckedEffect(target, effect, scale, user);
            if ((int) next > (int) result)
                result = next;
        }

        return result;
    }
    //SS220-actions-refactor end
}
