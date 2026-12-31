namespace Content.Shared.Actions.Events;

//SS220-actions-refactor begin
/// <summary>
/// Raised on an action entity before being used to:
/// 1. Make sure client is sending the correct kind of target (if any)
/// 2. Do any validation on the target, if needed
/// 3. Give the action system an event to raise on the performer, to actually do the action.
/// Repeated at delayed execution. Handlers must only validate and populate the event,
/// never consume resources or perform stateful confirmation.
/// </summary>
[ByRefEvent]
public struct ActionValidateEvent
{
    /// <summary>
    /// Request event the client sent.
    /// </summary>
    public RequestPerformActionEvent Input;

    /// <summary>
    /// User trying to use the action.
    /// </summary>
    public EntityUid User;

    /// <summary>
    /// Entity providing this action to the user, used for logging.
    /// </summary>
    public EntityUid Provider;

    /// <summary>
    /// If set to true, this action cannot be performed (invalid input or unmet prerequisites).
    /// </summary>
    public bool Invalid;

    /// <summary>
    /// This check is not predicted by the client, so feedback should be sent by the server.
    /// </summary>
    public bool ServerOnly;
}
//SS220-actions-refactor end
