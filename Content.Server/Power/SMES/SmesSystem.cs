using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Rounding;
using Content.Shared.SMES;
using JetBrains.Annotations;
using Robust.Shared.Timing;

namespace Content.Server.Power.SMES;

[UsedImplicitly]
internal sealed class SmesSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _gameTiming = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedBatterySystem _battery = default!;

    // SS220-port-smes-resprite begin
    private static readonly TimeSpan VisualUpdateInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextVisualUpdate;
    // SS220-port-smes-resprite end

    public override void Initialize()
    {
        base.Initialize();

        UpdatesAfter.Add(typeof(PowerNetSystem));

        SubscribeLocalEvent<SmesComponent, MapInitEvent>(OnMapInit);
    }

    // SS220-port-smes-resprite begin
    private void OnMapInit(EntityUid uid, SmesComponent component, MapInitEvent args)
    {
        UpdateSmesState(uid, component, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // A battery can supply and receive power at the same time without changing its stored charge.
        // Sample only SMES entities once a second, even when no charge changed event was raised.
        var now = _gameTiming.CurTime;
        if (now < _nextVisualUpdate)
        {
            return;
        }

        _nextVisualUpdate = now + VisualUpdateInterval;
        var query = EntityQueryEnumerator<SmesComponent>();
        while (query.MoveNext(out var uid, out var smes))
        {
            UpdateSmesState(uid, smes);
        }
    }

    private void UpdateSmesState(EntityUid uid, SmesComponent smes, bool initial = false)
    {
        var now = _gameTiming.CurTime;
        var newLevel = CalcChargeLevel(uid);
        if (initial || newLevel != smes.LastChargeLevel)
        {
            if (initial || now >= smes.LastChargeLevelTime + smes.VisualsChangeDelay)
            {
                smes.LastChargeLevel = newLevel;
                smes.LastChargeLevelTime = now;
                _appearance.SetData(uid, SmesVisuals.LastChargeLevel, newLevel);
            }
        }

        var newFlow = CalcPowerFlow(uid);
        if (initial || newFlow != smes.LastPowerFlow)
        {
            if (initial || now >= smes.LastPowerFlowTime + smes.VisualsChangeDelay)
            {
                smes.LastPowerFlow = newFlow;
                smes.LastPowerFlowTime = now;
                _appearance.SetData(uid, SmesVisuals.PowerFlow, newFlow);
            }
        }
    }
    // SS220-port-smes-resprite end

    private int CalcChargeLevel(EntityUid uid, BatteryComponent? battery = null)
    {
        if (!Resolve(uid, ref battery, false))
            return 0;

        var currentCharge = _battery.GetCharge((uid, battery));
        return ContentHelpers.RoundToLevels(currentCharge, battery.MaxCharge, 6);
    }

    // SS220-port-smes-resprite begin
    private SmesPowerFlow CalcPowerFlow(EntityUid uid, PowerNetworkBatteryComponent? netBattery = null)
    {
        if (!Resolve(uid, ref netBattery, false))
        {
            return SmesPowerFlow.Idle;
        }

        if (netBattery.CurrentReceiving > 0f)
        {
            return netBattery.CurrentSupply > 0f ? SmesPowerFlow.InputAndOutput : SmesPowerFlow.Input;
        }

        return netBattery.CurrentSupply > 0f ? SmesPowerFlow.Output : SmesPowerFlow.Idle;
    }
    // SS220-port-smes-resprite end
}
