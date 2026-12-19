// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Collections.Generic;
using System.Threading.Tasks;
using Content.Server.SS220.ExplosionAftermath;
using Content.Shared.SS220.ExplosionAftermath;
using Content.Shared.SS220.TTS;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Asynchronous;
using Robust.Shared.Player;

namespace Content.Server.SS220.TTS;

public sealed partial class TtsSystem
{
    [Dependency] private StatusEffectsSystem _blastStatus = default!;
    [Dependency] private ITaskManager _blastTasks = default!;

    private EntityQuery<BlastHearingRevisionComponent> _blastHearingRevisions;

    private void InitializeBlastHearingLoss()
    {
        _blastHearingRevisions = GetEntityQuery<BlastHearingRevisionComponent>();
        SubscribeLocalEvent<BlastHearingLossComponent, StatusEffectAppliedEvent>(OnBlastHearingLossApplied);
    }

    private void OnBlastHearingLossApplied(Entity<BlastHearingLossComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (TerminatingOrDeleted(args.Target) || EntityManager.IsQueuedForDeletion(args.Target))
            return;

        EnsureComp<BlastHearingRevisionComponent>(args.Target).Revision++;
    }

    private bool HasBlastHearingLoss(EntityUid? listener)
    {
        return listener is { } uid
            && _blastStatus.HasStatusEffect(uid, BlastHearingLossComponent.EffectPrototype);
    }

    private bool TryPrepareBlastTtsRequest(ITtsRequest request, out Func<ICommonSession, bool> canReceive)
    {
        // Capture on the game thread before synthesis starts; a later recovery must not revive old speech.
        var snapshots = new Dictionary<ICommonSession, (EntityUid? Listener, uint Revision)>();
        switch (request)
        {
            case ITtsSpokeRequest spoke:
                CaptureBlastTtsReceivers(spoke.Receivers, snapshots);
                break;
            case TtsRadioRequest radio:
                foreach (var receiver in radio.Receivers)
                {
                    if (_playerManager.TryGetSessionByEntity(receiver.Actor, out var session))
                        CaptureBlastTtsReceiver(session, snapshots);
                }
                break;
            case TtsAnnouncementRequest announcement:
                CaptureBlastTtsReceivers(announcement.Receivers, snapshots);
                break;
            case TtsTelepathyRequest telepathy:
                CaptureBlastTtsReceivers(telepathy.Receivers, snapshots);
                break;
            case TtsVoiceTestRequest voiceTest:
                CaptureBlastTtsReceivers(voiceTest.Receivers, snapshots);
                break;
        }

        canReceive = receiver => CanReceiveBlastTts(receiver, snapshots);
        return snapshots.Count > 0;
    }

    private void CaptureBlastTtsReceivers(IEnumerable<ICommonSession> receivers,
        Dictionary<ICommonSession, (EntityUid? Listener, uint Revision)> snapshots)
    {
        foreach (var receiver in receivers)
            CaptureBlastTtsReceiver(receiver, snapshots);
    }

    private void CaptureBlastTtsReceiver(ICommonSession receiver,
        Dictionary<ICommonSession, (EntityUid? Listener, uint Revision)> snapshots)
    {
        var listener = receiver.AttachedEntity;
        if (!IsValidReceiver(receiver) || HasBlastHearingLoss(listener)
            || listener is { } uid && TerminatingOrDeleted(uid))
        {
            return;
        }

        var revision = _blastHearingRevisions.TryComp(listener, out var history) ? history.Revision : 0;
        snapshots[receiver] = (listener, revision);
    }

    private bool CanReceiveBlastTts(ICommonSession receiver,
        Dictionary<ICommonSession, (EntityUid? Listener, uint Revision)> snapshots)
    {
        if (!snapshots.TryGetValue(receiver, out var snapshot) || receiver.AttachedEntity != snapshot.Listener)
            return false;

        if (snapshot.Listener is not { } listener)
            return true;

        if (TerminatingOrDeleted(listener) || EntityManager.IsQueuedForDeletion(listener)
            || HasBlastHearingLoss(listener))
        {
            return false;
        }

        var revision = _blastHearingRevisions.TryComp(listener, out var history) ? history.Revision : 0;
        return revision == snapshot.Revision;
    }

    private Task<int> SendBlastAwareTtsMessages(List<(MsgPlayTts Message, ICommonSession Receiver)> messages,
        Func<ICommonSession, bool> canReceive)
    {
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _blastTasks.RunOnMainThread(() =>
        {
            try
            {
                // All messages are prepared before scheduling. The caller retains pooled audio until this completes.
                var sent = 0;
                foreach (var (message, receiver) in messages)
                {
                    if (!IsValidReceiver(receiver) || !canReceive(receiver))
                        continue;

                    _netManager.ServerSendMessage(message, receiver.Channel);
                    sent++;
                }

                completion.SetResult(sent);
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        return completion.Task;
    }
}
