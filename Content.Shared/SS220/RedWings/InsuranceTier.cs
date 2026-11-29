using Robust.Shared.Serialization;

namespace Content.Shared.SS220.RedWings;

[Serializable, NetSerializable]
[DataDefinition]
public sealed partial class InsuranceTier
{
    [DataField(required: true)]
    public string Id = string.Empty;

    [DataField(required: true)]
    public float Weight;

    [DataField(required: true)]
    public string NameKey = string.Empty;
}