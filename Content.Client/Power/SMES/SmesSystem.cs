using Content.Shared.SMES;
using Robust.Client.GameObjects;

namespace Content.Client.Power.SMES;

public sealed class SmesVisualizerSystem : VisualizerSystem<SmesComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, SmesComponent comp, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        if (!AppearanceSystem.TryGetData<int>(uid, SmesVisuals.LastChargeLevel, out var level, args.Component) || level == 0)
        {
            SpriteSystem.LayerSetVisible((uid, args.Sprite), SmesVisualLayers.Charge, false);
        }
        else
        {
            SpriteSystem.LayerSetVisible((uid, args.Sprite), SmesVisualLayers.Charge, true);
            SpriteSystem.LayerSetRsiState((uid, args.Sprite), SmesVisualLayers.Charge, $"{comp.ChargeOverlayPrefix}{level}");
        }

        // SS220-port-smes-resprite begin
        if (!AppearanceSystem.TryGetData<SmesPowerFlow>(uid, SmesVisuals.PowerFlow, out var flow, args.Component))
        {
            flow = SmesPowerFlow.Idle;
        }

        var inputActive = flow is SmesPowerFlow.Input or SmesPowerFlow.InputAndOutput;
        var outputActive = flow is SmesPowerFlow.Output or SmesPowerFlow.InputAndOutput;
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), SmesVisualLayers.Input, $"{comp.InputOverlayPrefix}{(inputActive ? 1 : 0)}");
        SpriteSystem.LayerSetRsiState((uid, args.Sprite), SmesVisualLayers.Output, $"{comp.OutputOverlayPrefix}{(outputActive ? 2 : 0)}");
        // SS220-port-smes-resprite end
    }
}

public enum SmesVisualLayers : byte
{
    Input,
    Charge,
    Output,
}
