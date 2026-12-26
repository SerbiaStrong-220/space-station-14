// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
namespace Content.Client.Administration.UI.ManageSolutions;

public sealed partial class AddReagentWindow
{
    /// <summary>
    ///     Retargets the window to a solution that may belong to another entity (e.g. splatters of a worn item).
    /// </summary>
    public void UpdateTarget(NetEntity targetEntity, string targetSolution)
    {
        _targetEntity = targetEntity;
        UpdateSolution(targetSolution);
    }
}
