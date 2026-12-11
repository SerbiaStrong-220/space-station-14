// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Utility;

namespace Content.Shared.SS220.PdaIdPainter;

[RegisterComponent]
public sealed partial class IdCardStickerComponent : Component
{
    [DataField]
    public SpriteSpecifier? Appearance;
}
