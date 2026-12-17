// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.SetSelector;

[Serializable, NetSerializable]
public sealed class SetSelectorApproveMessage(ProtoId<SelectableSetPrototype>[] selectedSets) : BoundUserInterfaceMessage
{
    public readonly ProtoId<SelectableSetPrototype>[] SelectedSets = selectedSets;
}

[Serializable, NetSerializable]
public enum SetSelectorUIKey : byte
{
    Key
}
