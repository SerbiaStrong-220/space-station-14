using Content.Shared.SS220.TTS.Requirements;
using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.TTS.Prototypes;

/// <summary>
/// Prototype represent available TTS voices
/// </summary>
[Prototype]
public sealed partial class TtsVoicePrototype : IPrototype, ISerializationHooks
{
    [Dependency] private ILocalizationManager _loc = default!;

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public string Name = string.Empty;
    public string LocalizedName => _loc.GetString(Name);

    [DataField]
    public string Description = string.Empty;
    public string LocalizedDescription => _loc.TryGetString($"{Name}.desc", out var localizedDescription) ? localizedDescription : Description;

    [DataField]
    public List<ProtoId<TtsVoiceCategoryPrototype>> Categories = [];

    [DataField]
    public TtsProvider Provider = TtsProvider.NTTS;

    [DataField(required: true)]
    public string Speaker = string.Empty;

    [DataField]
    public TtsVoiceRequirement? Requirement;

    /// <summary>
    /// Whether the voice is hidden from the voice editors
    /// </summary>
    [DataField]
    public bool EditorHidden = false;

    void ISerializationHooks.AfterDeserialization()
    {
        IoCManager.InjectDependencies(this);
    }
}
