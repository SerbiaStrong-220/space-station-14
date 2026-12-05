// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Lobby.UI;

public sealed class SpeciesOptionButton : OptionButton
{
    private string? _unavailableReason;

    public void AddSpecies(string label, int id, string? unavailableReason)
    {
        _unavailableReason = unavailableReason;
        try
        {
            AddItem(label, id);
            SetItemDisabled(GetIdx(id), unavailableReason != null);
        }
        finally
        {
            _unavailableReason = null;
        }
    }

    public override void ButtonOverride(Button button)
    {
        button.ToolTip = _unavailableReason;
    }
}
