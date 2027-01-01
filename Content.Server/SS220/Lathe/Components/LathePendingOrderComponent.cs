// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Materials;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.Lathe.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class LathePendingOrderComponent : Component
{
    [ViewVariables]
    public EntityUid? Lathe;

    [ViewVariables]
    public ProtoId<LatheRecipePrototype> Recipe;

    [ViewVariables]
    public int Quantity;

    [ViewVariables]
    public Guid Token;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Expires;

    public Dictionary<ProtoId<MaterialPrototype>, int> Materials = new();
}
