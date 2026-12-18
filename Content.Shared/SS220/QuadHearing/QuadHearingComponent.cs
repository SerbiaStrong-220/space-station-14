using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.QuadHearing;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access([typeof(SharedQuadHearingSystem)], Other = AccessPermissions.Read)]
public sealed partial class QuadHearingComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool ShowEffect = true;

    /// <summary>
    /// Minimum distance from the player at which new overlay targets can be registered.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MinDistance = 5f;

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleActionEntity;

    [DataField, AutoNetworkedField]
    public Dictionary<ProtoId<QuadHearingTargetPrototype>, float>? HearingRangeOverride = null;
}
