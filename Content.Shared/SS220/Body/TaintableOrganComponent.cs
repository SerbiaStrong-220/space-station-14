// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Body;

/// <summary>
/// An organ that keeps the infection of the body it was taken from.
/// Put into another body, an organ of a zombie or of an infected body infects it and poisons it.
/// </summary>
[RegisterComponent]
public sealed partial class TaintableOrganComponent : Component
{
    [ViewVariables]
    public bool Zombified;
}
