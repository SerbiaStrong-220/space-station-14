using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared.EntityEffects.Effects.Body;

/// <summary>
/// Modifies eye damage by a given amount, modified by scale, floored to an integer.
/// </summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class EyeDamageEntityEffectSystem : EntityEffectSystem<MetaDataComponent, EyeDamage>
{
    [Dependency] private readonly BlindableSystem _blindable = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<EyeDamage> args)
    {
        EffectWithResult(entity, ref args); //SS220-actions-refactor
    }

    //SS220-actions-refactor begin
    /// <inheritdoc/>
    protected override EntityEffectResult EffectWithResult(Entity<MetaDataComponent> entity, ref EntityEffectEvent<EyeDamage> args)
    {
        var amount = (int) Math.Floor(args.Effect.Amount * args.Scale);
        if (amount == 0 || !TryComp<BlindableComponent>(entity, out var blindable))
            return EntityEffectResult.NotApplied;

        var previousDamage = blindable.EyeDamage;
        _blindable.AdjustEyeDamage((entity.Owner, blindable), amount);

        // Updating eyesight raises events even when clamping leaves the damage unchanged.
        return blindable.EyeDamage != previousDamage ? EntityEffectResult.Applied : EntityEffectResult.Unconfirmed;
    }
    //SS220-actions-refactor end
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class EyeDamage : EntityEffectBase<EyeDamage>
{
    /// <summary>
    /// The amount of eye damage we're adding or removing
    /// </summary>
    [DataField]
    public int Amount = -1;

    public override string EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
        => Loc.GetString("entity-effect-guidebook-eye-damage", ("chance", Probability), ("deltasign", MathF.Sign(Amount)));
}
