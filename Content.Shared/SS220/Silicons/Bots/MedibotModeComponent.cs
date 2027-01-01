// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Silicons.Bots;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MedibotModeComponent : Component
{
    [DataField, AutoNetworkedField]
    public MedibotMode Mode = MedibotMode.Large;

    [DataField]
    public Dictionary<MedibotMode, float> Radii = new()
    {
        { MedibotMode.Large, 7f },
        { MedibotMode.Medium, 3.5f },
        { MedibotMode.Small, 2f },
        { MedibotMode.Off, 0f },
    };
}

public enum MedibotMode : byte
{
    Large,
    Medium,
    Small,
    Off,
}
