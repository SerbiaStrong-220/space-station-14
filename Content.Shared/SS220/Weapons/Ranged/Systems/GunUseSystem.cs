// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.

using Content.Shared.Hands.EntitySystems;
using Content.Shared.SS220.CCVars;
using Content.Shared.SS220.Input;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared.SS220.Weapons.Ranged.Systems;

public sealed partial class GunUseSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();

        CommandBinds.Builder
            .Bind(KeyFunctions220.UseGunInHand, InputCmdHandler.FromDelegate(HandleUseGun, handle: false, outsidePrediction: true))
            .Register<GunUseSystem>();
    }

    private void HandleUseGun(ICommonSession? session)
    {
        if (!_net.IsClient || _cfg.GetCVar(CCVars220.ControlIgnoreGunInteraction))
            return;

        if (session?.AttachedEntity is not { } user)
            return;

        if (!_hands.TryGetActiveItem(user, out var gun))
            return;

        if (HasComp<GunComponent>(gun.Value))
            RequestCycle(gun.Value);
    }

    public bool TryReplaceUseInHand(EntityUid held)
    {
        if (!_net.IsClient || !_cfg.GetCVar(CCVars220.ControlIgnoreGunInteraction))
            return false;

        if (!HasComp<GunComponent>(held))
            return false;

        if (!HasComp<ChamberMagazineAmmoProviderComponent>(held) && !HasComp<RevolverAmmoProviderComponent>(held))
            return false;

        if (TryComp<WieldableComponent>(held, out var wieldable) && (!wieldable.Wielded || wieldable.UnwieldOnUse))
            return false;

        // Consume ordinary use to prevent the server from also activating the gun.
        return RequestCycle(held);
    }

    private bool RequestCycle(EntityUid gun)
    {
        if (!TryGetNetEntity(gun, out var netGun) || netGun is not { Valid: true } validGun)
            return false;

        if (_timing.IsFirstTimePredicted)
            RaisePredictiveEvent(new GunCycleRequestEvent(validGun));

        return true;
    }
}
