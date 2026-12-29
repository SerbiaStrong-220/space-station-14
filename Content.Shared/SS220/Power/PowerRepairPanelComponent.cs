// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Power;

/// <summary>
/// Physical access to a power controller for repairs and deconstruction, without a wires interface or UI verbs.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(PowerRepairPanelSystem))]
public sealed partial class PowerRepairPanelComponent : Component
{
    /// <summary>
    /// Whether the controller is accessible behind the maintenance cover.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Open;

    /// <summary>
    /// Time required to open or close the cover with a screwdriver.
    /// </summary>
    [DataField]
    public TimeSpan OpenDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Sound played when opening the cover.
    /// </summary>
    [DataField]
    public SoundSpecifier OpenSound = new SoundPathSpecifier("/Audio/Machines/screwdriveropen.ogg");

    /// <summary>
    /// Sound played when closing the cover.
    /// </summary>
    [DataField]
    public SoundSpecifier CloseSound = new SoundPathSpecifier("/Audio/Machines/screwdriverclose.ogg");
}
