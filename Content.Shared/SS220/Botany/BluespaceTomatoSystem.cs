// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Botany;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.SS220.Teleport.Systems;
using Content.Shared.Throwing;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Botany;

public sealed partial class BluespaceTomatoSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedTeleportSystem _teleport = default!;

    private static readonly EntProtoId TeleportEffect = "EffectBluespaceTomatoSparks";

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
        if (_net.IsServer && !TryTeleport(ent, args.User))
            _popup.PopupEntity(Loc.GetString("bluespace-tomato-no-safe-location"), args.User, args.User);
    }

    private void OnIngested(Entity<BluespaceTomatoComponent> ent, ref IngestedEvent args)
    {
        TryTeleportWithEffects(args.Target, new Vector2(ent.Comp.BiteRange));
    }

    private void OnHit(Entity<BluespaceTomatoComponent> ent, ref ThrowDoHitEvent args)
    {
        if (TryComp<MobStateComponent>(args.Target, out var mob) && !_mobs.IsDead(args.Target, mob))
            TryTeleport(ent, args.Target);
    }

    private bool TryTeleport(Entity<BluespaceTomatoComponent> ent, EntityUid target)
    {
        if (_net.IsClient || TerminatingOrDeleted(ent) || ent.Comp.TeleportSpent)
            return false;

        if (!_appearance.TryGetData<float>(ent, ProduceVisuals.Potency, out var potency))
            potency = ent.Comp.DefaultPotency;

        var comp = ent.Comp;
        var fraction = comp.MaxPotency > comp.MinPotency
            ? Math.Clamp((potency - comp.MinPotency) / (comp.MaxPotency - comp.MinPotency), 0f, 1f)
            : 1f;
        var range = comp.BaseRange + (comp.MaxRange - comp.BaseRange) * fraction;

        comp.TeleportSpent = true;
        if (!TryTeleportWithEffects(target, new Vector2(comp.MinRange, range)))
        {
            comp.TeleportSpent = false;
            return false;
        }

        QueueDel(ent);
        return true;
    }

    private bool TryTeleportWithEffects(EntityUid target, Vector2 radius)
    {
        if (_net.IsClient)
            return false;

        var origin = _transform.GetMapCoordinates(target);
        if (!_teleport.TryScram(target, radius))
            return false;

        Spawn(TeleportEffect, origin);
        Spawn(TeleportEffect, _transform.GetMapCoordinates(target));
        return true;
    }
}
