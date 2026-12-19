// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Explosion.EntitySystems;
using Content.Shared.Explosion.EntitySystems;
using Content.Shared.Flash;
using Content.Shared.Gibbing;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Radiation.Events;
using Content.Shared.SS220.Nucleation;

namespace Content.Server.SS220.Nucleation;

public sealed partial class NucleationSystem : EntitySystem
{
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private HungerSystem _hunger = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<NucleationComponent, OnIrradiatedEvent>(OnIrradiated);
        SubscribeLocalEvent<NucleationComponent, GibbedBeforeDeletionEvent>(OnGibbed);
    }

    private void OnIrradiated(Entity<NucleationComponent> ent, ref OnIrradiatedEvent args)
    {
        _hunger.ModifyHunger(ent, args.TotalRads * ent.Comp.NutritionPerRad);
    }

    private void OnGibbed(Entity<NucleationComponent> ent, ref GibbedBeforeDeletionEvent args)
    {
        if (ent.Comp.GibTriggered)
            return;

        ent.Comp.GibTriggered = true;
        var nutrition = _hunger.GetHunger(Comp<HungerComponent>(ent));
        var fraction = Math.Clamp(nutrition / ent.Comp.FullNutrition, 0f, 1f);
        // Even a starving nucleate bursts on death.
        var radius = MathF.Max(1f, MathF.Round(ent.Comp.MaxExplosionRadius * fraction));
        var flashRadius = MathF.Round(ent.Comp.MaxFlashRadius * fraction);
        const float slope = 1f;
        const float maxIntensity = 4f;
        _explosion.QueueExplosion(ent.Owner,
            SharedExplosionSystem.DefaultExplosionPrototypeId,
            _explosion.RadiusToIntensity(radius, slope, maxIntensity),
            slope,
            maxIntensity,
            maxTileBreak: 0,
            canCreateVacuum: false);

        if (flashRadius > 0)
            _flash.FlashArea(ent, null, flashRadius, ent.Comp.FlashDuration, slowTo: 1f);
    }
}
