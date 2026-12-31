// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.ExplosionAftermath;
using Content.Shared.SS220.ExplosionAftermath;
using Content.Shared.SS220.TTS;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Player;

namespace Content.Server.SS220.TTS;

public sealed partial class TtsSystem
{
    [Dependency] private StatusEffectsSystem _blastStatus = default!;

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

    // Capture before synthesis. A listener who lost and regained hearing must not hear old speech.
    private readonly record struct TtsReceiver(ICommonSession Session, EntityUid? Listener, uint Revision);

    private bool TryCaptureReceiver(ICommonSession session, out TtsReceiver receiver)
    {
        receiver = default;
        if (!IsValidReceiver(session))
            return false;

        var listener = session.AttachedEntity;
        if (listener is { } uid && (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid)
            || _blastStatus.HasStatusEffect(uid, BlastHearingLossComponent.EffectPrototype)))
            return false;

        var revision = _blastHearingRevisions.TryComp(listener, out var history) ? history.Revision : 0;
        receiver = new TtsReceiver(session, listener, revision);
        return true;
    }

    private List<TtsReceiver> CaptureReceivers(HashSet<ICommonSession> sessions)
    {
        var receivers = new List<TtsReceiver>(sessions.Count);
        foreach (var session in sessions)
        {
            if (TryCaptureReceiver(session, out var receiver))
                receivers.Add(receiver);
        }

        return receivers;
    }

    private bool CanReceiveTts(TtsReceiver receiver)
    {
        return TryCaptureReceiver(receiver.Session, out var current) && current == receiver;
    }

    private void SendTtsMessage(MsgPlayTts message, List<TtsReceiver> receivers)
    {
        foreach (var receiver in receivers)
        {
            if (CanReceiveTts(receiver))
                _netManager.ServerSendMessage(message, receiver.Session.Channel);
        }
    }
}
