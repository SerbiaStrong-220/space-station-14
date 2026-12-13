// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Nucleation;

[RegisterComponent, Access(typeof(NucleationSystem))]
public sealed partial class NucleationDeathComponent : Component
{
    public bool GibTriggered;
}
