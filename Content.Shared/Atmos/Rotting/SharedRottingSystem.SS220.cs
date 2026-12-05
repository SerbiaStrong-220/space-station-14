// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.Atmos.Rotting;

public abstract partial class SharedRottingSystem
{
    /// <summary>
    /// Makes the entity perish from now on, e.g. an organ taken out of a body. It gives off no gases.
    /// </summary>
    public Entity<PerishableComponent> EnsurePerishable(EntityUid uid, TimeSpan rotAfter)
    {
        if (TryComp<PerishableComponent>(uid, out var existing))
            return (uid, existing);

        var perishable = AddComp<PerishableComponent>(uid);
        perishable.RotAfter = rotAfter;
        perishable.MolsPerSecondPerUnitMass = 0f;
        perishable.RotNextUpdate = _timing.CurTime + perishable.PerishUpdateRate;
        Dirty(uid, perishable);
        return (uid, perishable);
    }

    /// <summary>
    /// How far the entity has rotted as a share of <see cref="PerishableComponent.RotAfter"/>:
    /// below 1 while it perishes, 1 and more once it rots. False if the entity doesn't perish.
    /// </summary>
    public bool TryGetRotFraction(Entity<PerishableComponent?> ent, out float fraction)
    {
        fraction = 0f;
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.RotAfter <= TimeSpan.Zero)
            return false;

        fraction = TryComp<RottingComponent>(ent, out var rotting)
            ? 1f + (float) (rotting.TotalRotTime / ent.Comp.RotAfter)
            : (float) (ent.Comp.RotAccumulator / ent.Comp.RotAfter);

        return true;
    }

    /// <summary>
    /// Sets the rot progress as a share of <see cref="PerishableComponent.RotAfter"/>, e.g. to carry it between entities with different rot times.
    /// From 1 the entity rots. False if the entity doesn't perish.
    /// </summary>
    public bool TrySetRotFraction(Entity<PerishableComponent?> ent, float fraction)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        fraction = MathF.Max(fraction, 0f);
        if (fraction < 1f)
        {
            RemComp<RottingComponent>(ent);
            ent.Comp.RotAccumulator = ent.Comp.RotAfter * fraction;
            DirtyField(ent.Owner, ent.Comp, nameof(PerishableComponent.RotAccumulator));
            return true;
        }

        ent.Comp.RotAccumulator = ent.Comp.RotAfter;
        DirtyField(ent.Owner, ent.Comp, nameof(PerishableComponent.RotAccumulator));

        if (!TryComp<RottingComponent>(ent, out var rotting))
        {
            rotting = AddComp<RottingComponent>(ent);
            rotting.NextRotUpdate = _timing.CurTime + rotting.RotUpdateRate;
            var ev = new BeginRottingEvent();
            RaiseLocalEvent(ent, ref ev);
        }

        rotting.TotalRotTime = ent.Comp.RotAfter * (fraction - 1f);
        return true;
    }
}
