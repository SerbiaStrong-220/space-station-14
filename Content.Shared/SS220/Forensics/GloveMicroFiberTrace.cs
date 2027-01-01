// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Forensics;

/// <summary>
/// A glove pair's identity and its type at the time the contact trace was deposited.
/// </summary>
[DataDefinition]
[Serializable, NetSerializable]
public partial record struct GloveMicroFiberTrace
{
    /// <summary>
    /// The permanent identifier of the pair of gloves.
    /// </summary>
    [DataField(required: true)]
    public string Code;

    /// <summary>
    /// The public appearance at contact, omitted when the prototype would identify a hidden item.
    /// </summary>
    [DataField]
    public EntProtoId? Prototype;

    /// <summary>
    /// The public name of the gloves at contact, independent of later renames.
    /// </summary>
    [DataField]
    public string SourceName;

    /// <summary>
    /// Name used by the analyzer and printer, including for older samples without a recorded name.
    /// </summary>
    public readonly string DisplayName => string.IsNullOrEmpty(SourceName)
        ? Loc.GetString("micro-fiber-analyzer-interface-unknown-type")
        : SourceName;

    public GloveMicroFiberTrace(string code, EntProtoId? prototype, string sourceName)
    {
        Code = code;
        Prototype = prototype;
        SourceName = sourceName;
    }

    // A changed label alone must not add another trace for the same pair and appearance.
    public readonly bool Equals(GloveMicroFiberTrace other)
    {
        return Code == other.Code && Prototype == other.Prototype;
    }

    public override readonly int GetHashCode()
    {
        return HashCode.Combine(Code, Prototype);
    }
}
