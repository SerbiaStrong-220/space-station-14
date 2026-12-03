using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.RedWings;

[Prototype("insuranceTier")]
public sealed partial class InsuranceTier : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField("nameKey", required: true)]
    public string NameKey { get; private set; } = string.Empty;
}