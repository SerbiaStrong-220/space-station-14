// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Silicons.StationAi;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Silicons.StationAi.UI;

[UsedImplicitly]
public sealed class StationAiEyeSpeedBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private StationAiEyeSpeedWindow? _window;
    private uint _lastRequestId;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<StationAiEyeSpeedWindow>();
        _window.OnApply += SendSpeed;
    }

    private void SendSpeed(float speed)
    {
        SendMessage(new StationAiSetEyeSpeedMessage(speed, ++_lastRequestId));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not StationAiEyeSpeedState speedState)
            return;

        // The same speed can be selected more than once before the first reply arrives.
        if (_lastRequestId != 0 && speedState.RequestId != _lastRequestId)
            return;

        _window?.SetState(speedState);
    }
}
