// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.IdCardSticker;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class AppliedIdCardStickerComponent : Component
{
    /// <summary>
    /// Prototype of the cosmetic sticker rendered above the card's original sprite.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? Sticker;
}
