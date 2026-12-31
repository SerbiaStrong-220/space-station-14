using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Actions.Events;

/// <summary>
/// The event that triggers when an action doafter is completed or cancelled
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ActionDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// The action performer
    /// </summary>
    public readonly NetEntity Performer;

    /// <summary>
    /// The original action use delay, used for repeating actions
    /// </summary>
    public readonly TimeSpan? OriginalUseDelay;

    /// <summary>
    /// The original request, for validating
    /// </summary>
    public readonly RequestPerformActionEvent Input;

    //SS220-actions-refactor begin
    /// <summary>
    /// Whether the action must remain granted to the performer during delayed execution.
    /// </summary>
    public readonly bool RequireOwned;

    /// <summary>
    /// Whether completion is predicted by the client.
    /// </summary>
    public readonly bool Predicted;

    /// <summary>
    /// The original action provider, which must not change before completion.
    /// </summary>
    public readonly NetEntity Provider;

    public ActionDoAfterEvent(NetEntity performer, TimeSpan? originalUseDelay, RequestPerformActionEvent input,
        bool requireOwned, bool predicted, NetEntity provider)
    {
        Performer = performer;
        OriginalUseDelay = originalUseDelay;
        Input = input;
        RequireOwned = requireOwned;
        Predicted = predicted;
        Provider = provider;
    }
    //SS220-actions-refactor end

    public override DoAfterEvent Clone() => this;
}
