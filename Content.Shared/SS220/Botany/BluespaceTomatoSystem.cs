// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Botany;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Botany;

public sealed partial class BluespaceTomatoSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ScramOnTriggerSystem _scram = default!;

    private static readonly EntProtoId TeleportEffect = "EffectBluespaceTomatoSparks";

    private const float MinPotency = 1f;
    private const float MaxPotency = 50f;
    private const float BaseRange = 2f;
    private const float MaxRange = 7f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BluespaceTomatoComponent, UseInHandEvent>(OnUse, before: [typeof(IngestionSystem)]);
        SubscribeLocalEvent<BluespaceTomatoComponent, IngestedEvent>(OnIngested);
        SubscribeLocalEvent<BluespaceTomatoComponent, ThrowDoHitEvent>(OnHit);
    }

    private void OnUse(Entity<BluespaceTomatoComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryTeleport(ent, args.User);
    }

    private void OnIngested(Entity<BluespaceTomatoComponent> ent, ref IngestedEvent args)
    {
        TryTeleportWithEffects(args.Target, Vector2.One);
    }

    private void OnHit(Entity<BluespaceTomatoComponent> ent, ref ThrowDoHitEvent args)
    {
        if (TryComp<MobStateComponent>(args.Target, out var mob) && !_mobs.IsDead(args.Target, mob))
            TryTeleport(ent, args.Target);
    }

    private void TryTeleport(Entity<BluespaceTomatoComponent> ent, EntityUid target)
    {
        if (_net.IsClient || TerminatingOrDeleted(ent))
            return;

        if (!_appearance.TryGetData<float>(ent, ProduceVisuals.Potency, out var potency))
            potency = ent.Comp.DefaultPotency;

        var fraction = (Math.Clamp(potency, MinPotency, MaxPotency) - MinPotency) / (MaxPotency - MinPotency);
        var range = BaseRange + (MaxRange - BaseRange) * fraction;
        if (TryTeleportWithEffects(target, new Vector2(1f, range)))
            QueueDel(ent);
    }

    private bool TryTeleportWithEffects(EntityUid target, Vector2 radius)
    {
        if (_net.IsClient)
            return false;

        var origin = _transform.GetMapCoordinates(target);
        if (!_scram.TryScram(target, radius))
            return false;

        Spawn(TeleportEffect, origin);
        Spawn(TeleportEffect, _transform.GetMapCoordinates(target));
        return true;
    }
}
