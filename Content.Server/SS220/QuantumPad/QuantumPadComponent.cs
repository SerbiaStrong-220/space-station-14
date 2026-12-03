// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.QuantumPad;

[RegisterComponent, Access(typeof(QuantumPadSystem))]
public sealed partial class QuantumPadComponent : Component
{
    [DataField]
    public EntityUid? Partner;
}
