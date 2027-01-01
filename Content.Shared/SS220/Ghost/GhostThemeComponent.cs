// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Ghost;

/// <summary>
/// Replicates the theme applied to an observer by the server.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class GhostThemeComponent : Component
{
    [AutoNetworkedField]
    public ProtoId<GhostThemePrototype> Theme = GhostThemePrototype.Default;
}

/// <summary>
/// A player's request to apply and save a ghost theme.
/// </summary>
[Serializable, NetSerializable]
public sealed class SelectGhostThemeEvent(uint requestId, ProtoId<GhostThemePrototype> theme) : EntityEventArgs
{
    /// <summary>
    /// Minimum interval between selection requests, enforced by the server.
    /// </summary>
    public static readonly TimeSpan SelectionInterval = TimeSpan.FromSeconds(0.15);

    public readonly uint RequestId = requestId;
    public readonly ProtoId<GhostThemePrototype> Theme = theme;
}

/// <summary>
/// Acknowledges the applied theme. An empty result means the server rejected the request.
/// </summary>
[Serializable, NetSerializable]
public sealed class GhostThemeResultEvent(uint requestId, ProtoId<GhostThemePrototype>? accepted) : EntityEventArgs
{
    public readonly uint RequestId = requestId;
    public readonly ProtoId<GhostThemePrototype>? Accepted = accepted;
}

/// <summary>
/// Opens the appearance picker for the observer performing the action.
/// </summary>
public sealed partial class OpenGhostThemeActionEvent : InstantActionEvent;

/// <summary>
/// Opens the appearance picker on the observing player's client.
/// </summary>
[Serializable, NetSerializable]
public sealed class OpenGhostThemeWindowEvent : EntityEventArgs;
