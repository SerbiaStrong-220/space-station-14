// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Server.Administration.Logs;
using Content.Server.CartridgeLoader;
using Content.Server.DeviceNetwork.Systems;
using Content.Server.SS220.Messenger;
using Content.Shared.CartridgeLoader;
using Content.Shared.CartridgeLoader.Cartridges;
using Content.Shared.Database;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.SS220.CartridgeLoader.Cartridges;
using Content.Shared.SS220.Messenger;
using Content.Shared.PDA.Ringer;

namespace Content.Server.SS220.CartridgeLoader.Cartridges;

public sealed partial class MessengerClientCartridgeSystem : EntitySystem
{
    [Dependency] private CartridgeLoaderSystem _cartridgeLoader = default!;
    [Dependency] private DeviceNetworkSystem _deviceNetwork = default!;
    [Dependency] private MessengerServerSystem _messengerServer = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;

    [Dependency] private EntityQuery<MessengerServerComponent> _serverQuery = default!;

    private readonly LocId _serverNotFound = "messenger-error-server-not-found";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MessengerClientCartridgeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, CartridgeMessageEvent>(OnUiMessage);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, CartridgeAddedEvent>(OnInstall);
        SubscribeLocalEvent<MessengerClientCartridgeComponent, DeviceNetworkPacketEvent>(OnNetworkPacket);
    }

    public override void Update(float frameTime)
    {
        // The marker is the first component in the query, so idle cartridges are not visited.
        if (Count<ActiveMessengerClientCartridgeComponent>() == 0)
            return;

        var query = EntityQueryEnumerator<ActiveMessengerClientCartridgeComponent, MessengerClientCartridgeComponent>();

        while (query.MoveNext(out var uid, out _, out var cartridge))
        {
            if (cartridge.SendState && TryQueueFullState((uid, cartridge)))
                cartridge.SendState = false;

            // States set to one loader within a tick overwrite each other, so send one per update.
            if (cartridge.Loader.IsValid() && cartridge.PendingStates.TryDequeue(out var state))
                _cartridgeLoader.UpdateCartridgeUiState(cartridge.Loader, state);

            // Failed full-state requests (including cooldowns) must be retried on subsequent ticks.
            if (!cartridge.SendState && cartridge.PendingStates.Count == 0)
                RemCompDeferred<ActiveMessengerClientCartridgeComponent>(uid);
        }
    }

    private void OnShutdown(Entity<MessengerClientCartridgeComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemCompDeferred<ActiveMessengerClientCartridgeComponent>(ent);
    }

    private void RequestFullState(Entity<MessengerClientCartridgeComponent> ent)
    {
        ent.Comp.SendState = true;
        EnsureComp<ActiveMessengerClientCartridgeComponent>(ent);
    }

    private void QueueState(Entity<MessengerClientCartridgeComponent> ent, BoundUserInterfaceState state)
    {
        ent.Comp.PendingStates.Enqueue(state);
        EnsureComp<ActiveMessengerClientCartridgeComponent>(ent);
    }

    private bool TryQueueFullState(Entity<MessengerClientCartridgeComponent> ent)
    {
        if (ent.Comp.ActiveServer is not { Valid: true } serverUid)
            return false;

        if (!_serverQuery.TryComp(serverUid, out var server))
        {
            Log.Error($"Got messenger cartridge {ToPrettyString(ent)} with entity {ToPrettyString(serverUid)} without {nameof(MessengerServerComponent)}");
            return false;
        }

        if (!_messengerServer.TryRestoreContactUiState((serverUid, server), ent.Comp.Loader, out var state))
            return false;

        ent.Comp.PendingStates.Enqueue(state);

        return true;
    }

    private void OnInstall(Entity<MessengerClientCartridgeComponent> ent, ref CartridgeAddedEvent args)
    {
        ent.Comp.Loader = args.Loader;
        _messengerServer.OnCartridgeInstalled(ent, args.Loader);
    }

    private void OnUiReady(Entity<MessengerClientCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        if (ent.Comp.ActiveServer != null)
            return;

        BroadcastCommand(ent, args.Loader, MessengerNetworkCommand.CheckServer);
        QueueState(ent, new MessengerErrorUiState(_serverNotFound));
    }

    private void OnUiMessage(Entity<MessengerClientCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        switch (args)
        {
            case MessengerUpdateStateUiEvent e:
                OnUpdateStateRequest(ent, e);
                break;
            case MessengerSendMessageUiEvent e:
                OnSendMessage(ent, e);
                break;
            case MessengerMarkReadUiEvent e:
                OnMarkRead(ent, e);
                break;
            case MessengerSetNameLockUiEvent e:
                OnSetNameLock(ent, e);
                break;
            case MessengerSetChatMuteUiEvent e:
                OnSetChatMute(ent, e);
                break;
        }
    }

    private void OnSetChatMute(Entity<MessengerClientCartridgeComponent> ent, MessengerSetChatMuteUiEvent e)
    {
        if (!TryGetServerAddress(ent.Comp, out var serverAddress))
            return;

        var payload = CreatePayload(MessengerNetworkCommand.SetChatMute, e.LoaderUid);
        payload[MessengerNetworkKey.ChatId.ToString()] = e.ChatId;
        payload[MessengerNetworkKey.ChatMuted.ToString()] = e.Muted;

        _deviceNetwork.QueuePacket(ent.Owner, serverAddress, payload);
    }

    private void OnSetNameLock(Entity<MessengerClientCartridgeComponent> ent, MessengerSetNameLockUiEvent e)
    {
        if (!TryGetServerAddress(ent.Comp, out var serverAddress))
            return;

        var payload = CreatePayload(MessengerNetworkCommand.SetNameLock, e.LoaderUid);
        payload[MessengerNetworkKey.NameLocked.ToString()] = e.Locked;

        _deviceNetwork.QueuePacket(ent.Owner, serverAddress, payload);
    }

    private void OnMarkRead(Entity<MessengerClientCartridgeComponent> ent, MessengerMarkReadUiEvent e)
    {
        if (!TryGetServerAddress(ent.Comp, out var serverAddress))
            return;

        var payload = CreatePayload(MessengerNetworkCommand.MarkRead, e.LoaderUid);
        payload[MessengerNetworkKey.ChatId.ToString()] = e.ChatId;

        _deviceNetwork.QueuePacket(ent.Owner, serverAddress, payload);
    }

    /// <summary>
    /// The ui sends the ids it already has, the server answers with the missing ones.
    /// </summary>
    private void OnUpdateStateRequest(Entity<MessengerClientCartridgeComponent> ent, MessengerUpdateStateUiEvent e)
    {
        if (e.IsFullState)
        {
            RequestFullState(ent);
            return;
        }

        if (!TryGetServerAddress(ent.Comp, out var serverAddress))
            return;

        var payload = CreatePayload(MessengerNetworkCommand.StateUpdate, e.LoaderUid);

        if (e.CurrentContacts is { Count: > 0 })
            payload[MessengerNetworkKey.ContactsIds.ToString()] = e.CurrentContacts;

        if (e.CurrentMessages is { Count: > 0 })
            payload[MessengerNetworkKey.MessagesIds.ToString()] = e.CurrentMessages;

        if (e.CurrentChats is { Count: > 0 })
            payload[MessengerNetworkKey.CurrentChatIds.ToString()] = e.CurrentChats;

        _deviceNetwork.QueuePacket(ent.Owner, serverAddress, payload);
    }

    private void OnSendMessage(Entity<MessengerClientCartridgeComponent> ent, MessengerSendMessageUiEvent e)
    {
        if (!TryGetServerAddress(ent.Comp, out var serverAddress))
            return;

        var payload = CreatePayload(MessengerNetworkCommand.MessageSend, e.LoaderUid);
        payload[MessengerNetworkKey.ChatId.ToString()] = e.ChatId;
        payload[MessengerNetworkKey.MessageText.ToString()] = e.MessageText;

        if (e.ReplyToId != null)
            payload[MessengerNetworkKey.ReplyToId.ToString()] = e.ReplyToId.Value;

        _deviceNetwork.QueuePacket(ent.Owner, serverAddress, payload);

        _adminLogger.Add(LogType.MessengerClientCartridge,
            LogImpact.Low,
            $"Message send: sender entity: {ToPrettyString(ent.Owner):entity}, message: {e.MessageText}, chatID: {e.ChatId}");
    }

    private void OnNetworkPacket(Entity<MessengerClientCartridgeComponent> ent, ref DeviceNetworkPacketEvent args)
    {
        if (!args.Data.TryGetValue(MessengerNetworkKey.Command.ToString(),
                out MessengerNetworkCommand? command))
            return;

        switch (command)
        {
            case MessengerNetworkCommand.Info:
                OnServerInfo(ent, args.Sender, args.SenderAddress);
                break;
            case MessengerNetworkCommand.ClientContact:
                OnClientContact(ent, args.Data);
                break;
            case MessengerNetworkCommand.Contact:
                OnContacts(ent, args.Data);
                break;
            case MessengerNetworkCommand.Chat:
                OnChats(ent, args.Data);
                break;
            case MessengerNetworkCommand.Messages:
                OnMessages(ent, args.Data);
                break;
            case MessengerNetworkCommand.NewMessage:
                OnNewMessage(ent, args.Data);
                break;
        }
    }

    /// <summary>
    /// The server announced itself: remember its address and request the full state.
    /// </summary>
    private void OnServerInfo(Entity<MessengerClientCartridgeComponent> ent, EntityUid server, string address)
    {
        ent.Comp.ActiveServer ??= server;
        ent.Comp.ServerAddresses[server] = address;
        RequestFullState(ent);
    }

    private void OnClientContact(Entity<MessengerClientCartridgeComponent> ent, NetworkPayload data)
    {
        if (data.TryGetValue(MessengerNetworkKey.Contact.ToString(), out MessengerContact? contact))
            QueueState(ent, new MessengerClientContactUiState(contact));
    }

    private void OnContacts(Entity<MessengerClientCartridgeComponent> ent, NetworkPayload data)
    {
        if (TryGetItems(data,
                MessengerNetworkKey.Contact,
                MessengerNetworkKey.ContactList,
                out List<MessengerContact> contacts))
        {
            QueueState(ent, new MessengerContactUiState(contacts));
        }
    }

    private void OnChats(Entity<MessengerClientCartridgeComponent> ent, NetworkPayload data)
    {
        if (TryGetItems(data,
                MessengerNetworkKey.Chat,
                MessengerNetworkKey.ChatList,
                out List<MessengerChat> chats))
        {
            QueueState(ent, new MessengerChatUpdateUiState(chats));
        }
    }

    private void OnMessages(Entity<MessengerClientCartridgeComponent> ent, NetworkPayload data)
    {
        if (TryGetItems(data,
                MessengerNetworkKey.Message,
                MessengerNetworkKey.MessageList,
                out List<MessengerMessage> messages))
        {
            QueueState(ent, new MessengerMessagesUiState(messages));
        }
    }

    private void OnNewMessage(Entity<MessengerClientCartridgeComponent> ent, NetworkPayload data)
    {
        if (!data.TryGetValue(MessengerNetworkKey.Message.ToString(), out MessengerMessage? message)
            || !data.TryGetValue(MessengerNetworkKey.ChatId.ToString(), out ChatUid? chatId))
            return;

        if (!data.ContainsKey(MessengerNetworkKey.Silent.ToString()))
            RaiseLocalEvent(ent.Comp.Loader, new RingerPlayRingtoneMessage());

        QueueState(ent, new MessengerNewChatMessageUiState(chatId.Value, message));
    }

    private void BroadcastCommand(EntityUid senderUid, EntityUid loaderUid, MessengerNetworkCommand command)
    {
        var mapId = Transform(loaderUid).MapID;

        foreach (var frequency in _messengerServer.ActiveServersFrequency(mapId))
        {
            _deviceNetwork.QueuePacket(senderUid, null, CreatePayload(command, GetNetEntity(loaderUid)), frequency: frequency);
        }
    }

    /// <summary>
    /// Packet of the cartridge: the command and the device whose id card is the authentication of the client.
    /// </summary>
    private static NetworkPayload CreatePayload(MessengerNetworkCommand command, NetEntity netLoader)
    {
        return new NetworkPayload
        {
            [MessengerNetworkKey.Command.ToString()] = command,
            [MessengerNetworkKey.DeviceUid.ToString()] = netLoader,
        };
    }

    /// <summary>
    /// Packets carry either a single item or a list of them. Collects both into a new list.
    /// </summary>
    /// <returns>True if there is at least one item.</returns>
    public static bool TryGetItems<T>(NetworkPayload data,
        MessengerNetworkKey itemKey,
        MessengerNetworkKey listKey,
        out List<T> items)
        where T : class
    {
        items = new List<T>();

        if (data.TryGetValue(itemKey.ToString(), out T? item))
            items.Add(item);

        if (data.TryGetValue(listKey.ToString(), out List<T>? list))
            items.AddRange(list);

        return items.Count > 0;
    }

    private static bool TryGetServerAddress(MessengerClientCartridgeComponent cartridge, [NotNullWhen(true)] out string? address)
    {
        address = null;
        return cartridge.ActiveServer is { } server && cartridge.ServerAddresses.TryGetValue(server, out address);
    }
}
