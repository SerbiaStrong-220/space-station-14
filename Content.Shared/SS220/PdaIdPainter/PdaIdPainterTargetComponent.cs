using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.SS220.PdaIdPainter;

[RegisterComponent]
[NetworkedComponent]
[AutoGenerateComponentState(true)]
public sealed partial class PdaIdPainterTargetComponent : Component
{
    [DataField]
    [AutoNetworkedField]
    public EntProtoId? NewProto;

    [DataField]
    [AutoNetworkedField]
    public SpriteSpecifier? Sticker;
}
