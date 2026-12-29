// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.SetSelector;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.SetSelector;

[UsedImplicitly]
public sealed class SetSelectorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SetSelectorMenu? _window;

    protected override void Open()
    {
        base.Open();

        if (!EntMan.HasComponent<SetSelectorComponent>(Owner))
            return;

        _window = this.CreateWindow<SetSelectorMenu>();
        _window.OnApprove += Approve;
        Update();
    }

    public override void Update()
    {
        if (_window == null || !EntMan.TryGetComponent<SetSelectorComponent>(Owner, out var selector))
            return;

        _window.Update(selector.PossibleSets, selector.MaxSelectedSets, selector.ToolName, selector.ToolDesc);
    }

    private void Approve(ProtoId<SelectableSetPrototype>[] selectedSets)
    {
        SendMessage(new SetSelectorApproveMessage(selectedSets));
        Close();
    }
}
