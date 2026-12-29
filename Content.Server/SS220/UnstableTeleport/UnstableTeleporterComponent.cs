// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.UnstableTeleport;

[RegisterComponent]
public sealed partial class UnstableTeleporterComponent : Component
{
    [DataField]
    public int BloodLoss = 20;

    [DataField]
    public int MinDistance = 4;

    [DataField]
    public int MaxDistance = 8;

    [DataField]
    public int EmergencyRange = 3;

    [DataField]
    public float RechargeChance = 0.1f;

    [DataField]
    public float EmpChance = 0.5f;

    public float RechargeElapsed;
}
