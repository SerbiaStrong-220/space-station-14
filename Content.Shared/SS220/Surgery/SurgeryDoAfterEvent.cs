// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Surgery.Graph;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Surgery;

[Serializable, NetSerializable]
public sealed partial class SurgeryDoAfterEvent : SimpleDoAfterEvent
{
    public ProtoId<SurgeryGraphPrototype> SurgeryGraph;

    public string EdgeId;
    public string TargetEdge;

    /// <summary>
    /// Share of the step progress at which the step fails, rolled by the server when the step starts.
    /// Null if the step succeeds. Not sent to clients, so the result isn't known in advance.
    /// </summary>
    [NonSerialized]
    public float? FailureProgress;

    public SurgeryDoAfterEvent(ProtoId<SurgeryGraphPrototype> surgeryGraph, string targetEdgeId, string targetEdge) : base()
    {
        SurgeryGraph = surgeryGraph;
        EdgeId = targetEdgeId;
        TargetEdge = targetEdge;
    }
}
