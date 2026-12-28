using Content.Shared.Administration;
using JetBrains.Annotations;
using Robust.Shared.Player;

namespace Content.Server.Administration;

public sealed partial class QuickDialogSystem
{
    [PublicAPI]
    public void OpenDialog<T1>(ICommonSession session, string title, string description, string prompt, Action<T1> okAction,
        Action? cancelAction = null, int? maxLength = null, TimeSpan? timeout = null) //SS220-revenant-update
    {
        OpenDialogInternal(
            session,
            title,
            description,
            new List<QuickDialogEntry>
            {
                new("1", TypeToEntryType(typeof(T1)), prompt, maxLength: maxLength) //SS220-revenant-update
            },
            QuickDialogButtonFlag.OkButton | QuickDialogButtonFlag.CancelButton,
            (ev =>
            {
                //SS220-revenant-update begin
                if (ev.Responses == null || !ev.Responses.TryGetValue("1", out var input) || input == null ||
                    (maxLength is { } limit && input.Length > limit))
                {
                    cancelAction?.Invoke();
                    return;
                }

                if (TryParseQuickDialog<T1>(TypeToEntryType(typeof(T1)), input, out var v1))
                //SS220-revenant-update end
                    okAction.Invoke(v1);
                else
                {
                    session.Channel.Disconnect("Replied with invalid quick dialog data.");
                    cancelAction?.Invoke();
                }
            }),
            cancelAction ?? (() => { }), timeout //SS220-revenant-update
        );
    }

    [PublicAPI]
    public void OpenDialogForTtsVoicePrefereces(ICommonSession session, string title, string description, string prompt, Action<string> okAction,
        EntityUid target, Action? cancelAction = null)
    {
        OpenDialogInternalForTtsVoicePreferences(
            session,
            title,
            description,
            target,
            [
                new("1", TypeToEntryType(typeof(string)), prompt)
            ],
            QuickDialogButtonFlag.OkButton | QuickDialogButtonFlag.CancelButton,
            (ev =>
            {
                if (TryParseQuickDialog<string>(TypeToEntryType(typeof(string)), ev.Responses["1"], out var v1))
                    okAction.Invoke(v1);
                else
                {
                    session.Channel.Disconnect("Replied with invalid quick dialog data.");
                    cancelAction?.Invoke();
                }
            }),
            cancelAction ?? (() => { })
        );
    }
}
