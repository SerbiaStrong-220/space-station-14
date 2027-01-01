using System.Runtime.CompilerServices;
using System.Threading;
using Content.Shared.Administration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.Administration;

/// <summary>
/// This handles the server portion of quick dialogs, including opening them.
/// </summary>
public sealed partial class QuickDialogSystem : EntitySystem
{
    //SS220-revenant-update begin
    // Only expired opt-in dialogs can be acknowledged late. Keep a bounded per-session history.
    private const int MaxExpiredDescriptionDialogs = 8;
    private readonly ConditionalWeakTable<ICommonSession, Queue<int>> _expiredDescriptionDialogs = new();

    private bool IsExpiredDescriptionDialog(ICommonSession session, int id)
    {
        return _expiredDescriptionDialogs.TryGetValue(session, out var expired) && expired.Contains(id);
    }

    private void ExpireDescriptionDialog(ICommonSession session, int id)
    {
        if (!_openDialogsByUser.TryGetValue(session.UserId, out var dialogs) || !dialogs.Contains(id) ||
            !_openDialogs.Remove(id, out var callbacks))
            return;

        dialogs.Remove(id);
        var expired = _expiredDescriptionDialogs.GetOrCreateValue(session);
        if (expired.Count >= MaxExpiredDescriptionDialogs)
            expired.Dequeue();

        expired.Enqueue(id);
        callbacks.cancelAction.Invoke();
    }

    private void OpenDialogInternal(ICommonSession session, string title, string description, List<QuickDialogEntry> entries,
        QuickDialogButtonFlag buttons, Action<QuickDialogResponseEvent> okAction, Action cancelAction, TimeSpan? timeout = null)
    //SS220-revenant-update end
    {
        var did = GetDialogId();
        RaiseNetworkEvent(
            new QuickDialogDescOpenEvent(
                title,
                description,
                entries,
                did,
                //SS220-revenant-update begin
                buttons,
                timeout),
                //SS220-revenant-update end
            session
        );

        //SS220-revenant-update begin
        if (timeout is { } duration && duration > TimeSpan.Zero)
        {
            var cancellation = new CancellationTokenSource();
            var completed = false;
            bool Complete()
            {
                if (completed)
                    return false;

                completed = true;
                cancellation.Cancel();
                cancellation.Dispose();
                return true;
            }

            _openDialogs.Add(did, (response =>
            {
                if (Complete())
                    okAction(response);
            }, () =>
            {
                if (Complete())
                    cancelAction();
            }));
            Timer.Spawn(duration, () => ExpireDescriptionDialog(session, did), cancellation.Token);
        }
        else
        {
            _openDialogs.Add(did, (okAction, cancelAction));
        }
        //SS220-revenant-update end
        if (!_openDialogsByUser.ContainsKey(session.UserId))
            _openDialogsByUser.Add(session.UserId, new List<int>());

        _openDialogsByUser[session.UserId].Add(did);
    }

    private void OpenDialogInternalForTtsVoicePreferences(ICommonSession session, string title, string description, EntityUid target, List<QuickDialogEntry> entries,
        QuickDialogButtonFlag buttons, Action<QuickDialogResponseEvent> okAction, Action cancelAction)
    {
        if (!TryGetNetEntity(target, out var netEntity))
            return;

        var did = GetDialogId();
        RaiseNetworkEvent(
            new QuickDialogTtsVoicePreferencesOpenEvent(
                title,
                description,
                netEntity.Value,
                entries,
                did,
                buttons),
            session
        );

        _openDialogs.Add(did, (okAction, cancelAction));
        if (!_openDialogsByUser.ContainsKey(session.UserId))
            _openDialogsByUser.Add(session.UserId, []);

        _openDialogsByUser[session.UserId].Add(did);
    }
}
