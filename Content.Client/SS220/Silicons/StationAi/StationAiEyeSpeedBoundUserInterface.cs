// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Silicons.StationAi;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Silicons.StationAi;

[UsedImplicitly]
public sealed class StationAiEyeSpeedBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private StationAiEyeSpeedWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<StationAiEyeSpeedWindow>();
        _window.OnApply += speed => SendMessage(new StationAiSetEyeSpeedMessage(speed));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is StationAiEyeSpeedState speedState)
            _window?.SetState(speedState);
    }
}
