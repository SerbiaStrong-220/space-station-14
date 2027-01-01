// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat;
using Content.Server.Explosion.EntitySystems;
using Content.Shared.Explosion;
using Content.Shared.Flash;
using Content.Shared.Gibbing;
using Content.Shared.Interaction.Events;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Radiation.Events;
using Content.Shared.SS220.Nucleation;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Nucleation;

public sealed partial class NucleationSystem : EntitySystem
{
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private HungerSystem _hunger = default!;

    private static readonly ProtoId<ExplosionPrototype> NucleationExplosionPrototypeId = "NucleationBurst";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NucleationComponent, OnIrradiatedEvent>(OnIrradiated);
        SubscribeLocalEvent<NucleationComponent, GibbedBeforeDeletionEvent>(OnGibbed);
        SubscribeLocalEvent<NucleationComponent, SuicideEvent>(OnSuicide, before: [typeof(SuicideSystem)]);
    }

    private void OnIrradiated(Entity<NucleationComponent> ent, ref OnIrradiatedEvent args)
    {
        if (TryComp<HungerComponent>(ent, out var hunger))
            _hunger.ModifyHunger(ent, args.TotalRads * ent.Comp.NutritionPerRad, hunger);
    }

    private void OnSuicide(Entity<NucleationComponent> ent, ref SuicideEvent args)
    {
        if (args.Handled)
            return;

        // Nucleates do not take bloodloss damage.
        args.DamageType ??= "Blunt";
    }

    private void OnGibbed(Entity<NucleationComponent> ent, ref GibbedBeforeDeletionEvent args)
    {
        if (ent.Comp.GibTriggered)
            return;

        ent.Comp.GibTriggered = true;
        var nutrition = TryComp<HungerComponent>(ent, out var hunger) ? _hunger.GetHunger(hunger) : 0f;
        var fraction = Math.Clamp(nutrition / ent.Comp.FullNutrition, 0f, 1f);
        // Even a starving nucleate bursts on death.
        var radius = MathF.Max(1f, MathF.Round(ent.Comp.MaxExplosionRadius * fraction));
        var flashRadius = MathF.Round(ent.Comp.MaxFlashRadius * fraction);
        const float slope = 1f;
        const float maxIntensity = 4f;
        _explosion.QueueExplosion(ent.Owner,
            NucleationExplosionPrototypeId,
            _explosion.RadiusToIntensity(radius, slope, maxIntensity),
            slope,
            maxIntensity,
            maxTileBreak: 0,
            canCreateVacuum: false);

        if (flashRadius > 0)
            _flash.FlashArea(ent, null, flashRadius, ent.Comp.FlashDuration, slowTo: 1f);
    }
}
