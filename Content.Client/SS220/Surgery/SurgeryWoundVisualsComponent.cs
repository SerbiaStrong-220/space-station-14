// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Utility;

namespace Content.Client.SS220.Surgery;

/// <summary>
/// Draws the wounds of the ongoing operations on the body of the patient.
/// </summary>
[RegisterComponent]
public sealed partial class SurgeryWoundVisualsComponent : Component
{
    /// <summary>
    /// RSI with the states named "{SurgeryPuppetPart}-{wound stage}", e.g. "LeftArm-0". Nothing is drawn for a missing state.
    /// </summary>
    [DataField(required: true)]
    public ResPath Sprite;

    /// <summary>
    /// Sprite layers of the drawn wounds, removed on every redraw.
    /// </summary>
    [ViewVariables]
    public List<string> AddedLayers = new();
}
