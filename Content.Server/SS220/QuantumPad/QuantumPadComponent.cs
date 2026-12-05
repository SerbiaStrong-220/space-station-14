// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.QuantumPad;

[RegisterComponent, Access(typeof(QuantumPadSystem))]
public sealed partial class QuantumPadComponent : Component
{
    [DataField(required: true)]
    public ProtoId<TagPrototype> LinkToolTag;

    [DataField(required: true)]
    public ProtoId<AccessLevelPrototype> LinkAccess;

    [DataField(required: true)]
    public string TeleportDelayId = default!;
}
