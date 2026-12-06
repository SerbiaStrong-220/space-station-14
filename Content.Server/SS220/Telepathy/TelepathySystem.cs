// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Server.Administration.Logs;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.SS220.Telepathy;
using Content.Shared.SS220.TTS;
using Content.Shared.SS220.TTS.Components;
using Content.Shared.SS220.UpdateChannels;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Telepathy;

/// <summary>
/// This handles events related to sending messages over the telepathy channel
/// </summary>
public sealed partial class TelepathySystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private INetManager _netMan = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    /// <summary>
    /// Maps each private channel ID to the prototype that defines its display and hearing settings.
    /// </summary>
    private readonly SortedDictionary<ProtoId<TelepathyChannelPrototype>, ProtoId<TelepathyChannelPrototype>> _dynamicChannels = [];

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStart);

        SubscribeLocalEvent<TelepathyComponent, ComponentInit>(OnComponentInit);
        SubscribeLocalEvent<TelepathyComponent, ComponentRemove>(OnComponentRemove);

        SubscribeLocalEvent<TelepathyComponent, TelepathySendEvent>(OnTelepathySend);
        SubscribeLocalEvent<TelepathyAnnouncementSendEvent>(OnTelepathyAnnouncementSend);
    }

    private void OnRoundStart(RoundStartedEvent args)
    {
        foreach (var channel in _dynamicChannels.Keys.ToList())
        {
            FreeUniqueTelepathyChannel(channel);
        }
    }

    private void OnComponentInit(Entity<TelepathyComponent> ent, ref ComponentInit args)
    {
        if (TryComp<ActorComponent>(ent.Owner, out var actor))
            RaiseNetworkEvent(new UpdateChannelEvent(), actor.PlayerSession);
    }

    private void OnComponentRemove(Entity<TelepathyComponent> ent, ref ComponentRemove args)
    {
        if (TryComp<ActorComponent>(ent.Owner, out var actor))
            RaiseNetworkEvent(new UpdateChannelEvent(), actor.PlayerSession);
    }

    private void OnTelepathyAnnouncementSend(TelepathyAnnouncementSendEvent args)
    {
        SendMessageToEveryoneWithRightChannel(args.TelepathyChannel, args.Message, null);
    }

    private void OnTelepathySend(Entity<TelepathyComponent> ent, ref TelepathySendEvent args)
    {
        if (ent.Comp.TelepathyChannelPrototype is not { } telepathyChannel)
            return;

        if (!CanSendTelepathy(ent))
            return;

        SendMessageToEveryoneWithRightChannel(telepathyChannel, args.Message, ent);
    }

    /// <summary>
    /// Creates a private channel with the settings of <paramref name="channelPrototype"/>.
    /// </summary>
    public ProtoId<TelepathyChannelPrototype> TakeUniqueTelepathyChannel(ProtoId<TelepathyChannelPrototype> channelPrototype)
    {
        ProtoId<TelepathyChannelPrototype> id = $"unique-telepathy-{Guid.NewGuid():N}";
        _dynamicChannels.Add(id, channelPrototype);

        Log.Debug($"The channel with ID {id} was added to dynamics ones and used.");
        return id;
    }

    /// <summary>
    /// Returns channel with <paramref name="protoId"/> to free channels pool.
    /// if <paramref name="delete"/> than checks and delete any other TelepathyComponent left with that id.
    /// </summary>
    public void FreeUniqueTelepathyChannel(ProtoId<TelepathyChannelPrototype> protoId, bool delete = true)
    {
        if (!_dynamicChannels.TryGetValue(protoId, out _)) // SS220 removing-telepathy-from-a-slave fix
        {
            Log.Error($"Tried to free unregistered channel, passed id was {protoId}");
            return;
        }

        Log.Debug($"Freed channel with id {protoId}");
        _dynamicChannels.Remove(protoId);
        var query = EntityQueryEnumerator<TelepathyComponent>();
        while (query.MoveNext(out var uid, out var telepathyComponent))
        {
            if (telepathyComponent.TelepathyChannelPrototype == protoId
                && !telepathyComponent.Deleted)
            {
                if (delete)
                    RemComp(uid, telepathyComponent);
                else
                    Log.Warning($"Fried channel, but telepathy components with this id {protoId} still exists");
            }
        }
    }

    private void SendMessageToEveryoneWithRightChannel(ProtoId<TelepathyChannelPrototype> rightTelepathyChannel, string message, EntityUid? senderUid)
    {
        var hearingChannelPrototype = _dynamicChannels.GetValueOrDefault(rightTelepathyChannel, rightTelepathyChannel);
        if (!_prototype.TryIndex(hearingChannelPrototype, out var prototype))
        {
            Log.Error($"Tried to send a message on channel {rightTelepathyChannel} with unknown telepathy prototype {hearingChannelPrototype}");
            return;
        }

        var channelParameters = prototype.ChannelParameters;

        List<EntityUid> telephatyTtsRecievers = [];

        var telepathyQuery = EntityQueryEnumerator<TelepathyComponent>();
        while (telepathyQuery.MoveNext(out var receiverUid, out var receiverTelepathy))
        {
            if (rightTelepathyChannel == receiverTelepathy.TelepathyChannelPrototype || receiverTelepathy.ReceiveAllChannels)
            {
                SendMessageToChat(receiverUid, message, senderUid, channelParameters);
                telephatyTtsRecievers.Add(receiverUid);
            }
        }

        if (senderUid != null)
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Telepathy message were send from {ToPrettyString(senderUid):user}: {message}, telepathy channel: {rightTelepathyChannel.Id}");
        else
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Announce telepathy message: {message}, were send in telepathy channel: {rightTelepathyChannel.Id}");

        if (senderUid == null || !HasComp<TtsComponent>(senderUid))
            return;

        var ev = new TelepathySpokeEvent(
            senderUid.Value, message, [.. telephatyTtsRecievers], rightTelepathyChannel, hearingChannelPrototype);
        RaiseLocalEvent(ref ev);
    }


    private void SendMessageToChat(EntityUid receiverUid, string messageString, EntityUid? senderUid, ChannelParameters telepathyChannelParameters)
    {
        var netSource = _entityManager.GetNetEntity(receiverUid);
        var wrappedMessage = GetWrappedTelepathyMessage(messageString, senderUid, telepathyChannelParameters);
        var message = new ChatMessage(
            ChatChannel.Telepathy,
            messageString,
            wrappedMessage,
            netSource,
            null
        );

        if (!TryComp(receiverUid, out ActorComponent? actor))
            return;

        if (actor.PlayerSession == null)
            return;

        _netMan.ServerSendMessage(new MsgChatMessage() { Message = message }, actor.PlayerSession.Channel);
    }

    private string GetWrappedTelepathyMessage(string messageString, EntityUid? senderUid, ChannelParameters telepathyChannelParameters)
    {
        if (senderUid == null)
        {
            return Loc.GetString(
                "chat-manager-send-telepathy-announce",
                ("announce", FormattedMessage.EscapeText(messageString)),
                 ("channel", $"\\[{Loc.GetString(telepathyChannelParameters.Name)}\\]"),
                ("color", telepathyChannelParameters.Color)
            );
        }

        return Loc.GetString(
            "chat-manager-send-telepathy-message",
            ("channel", $"\\[{Loc.GetString(telepathyChannelParameters.Name)}\\]"),
            ("message", FormattedMessage.EscapeText(messageString)),
            ("senderName", GetSenderName(senderUid)),
            ("color", telepathyChannelParameters.Color)
        );
    }

    private string GetSenderName(EntityUid? senderUid)
    {
        var nameEv = new TransformSpeakerNameEvent(senderUid!.Value, Name(senderUid.Value));
        RaiseLocalEvent(senderUid.Value, nameEv);
        var name = Name(nameEv.Sender);
        return name;
    }

    private bool CanSendTelepathy(EntityUid sender)
    {
        var args = new TelepathySendAttemptEvent(sender, false);
        RaiseLocalEvent(sender, ref args);
        return !args.Cancelled;
    }
}
