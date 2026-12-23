// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.SS220.SetSelector;

[Prototype]
public sealed partial class SelectableSetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Localization key for the set name displayed in the selection menu.
    /// </summary>
    [DataField(required: true)]
    public LocId Name { get; private set; }

    /// <summary>
    /// Localization key for the set description displayed in the selection menu.
    /// </summary>
    [DataField(required: true)]
    public LocId Description { get; private set; }

    /// <summary>
    /// Icon representing the set in the selection menu.
    /// </summary>
    [DataField]
    public SpriteSpecifier Sprite { get; private set; } = SpriteSpecifier.Invalid;

    /// <summary>
    /// Entities spawned when this set is selected and confirmed.
    /// Each entry spawns a separate entity.
    /// </summary>
    [DataField]
    public IReadOnlyList<EntProtoId> Content { get; private set; } = [];
}
