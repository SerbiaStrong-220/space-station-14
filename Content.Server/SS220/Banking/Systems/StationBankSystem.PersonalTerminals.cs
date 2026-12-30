// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Destructible;
using Content.Server.Power.Components;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.PDA;
using Content.Shared.PowerCell;
using Content.Shared.SS220.Banking;
using Content.Shared.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    public const string BankCardSlot = "bank-card";
    private static readonly TimeSpan SessionIdle = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan SessionAuthentication = TimeSpan.FromMinutes(2);
    [Dependency] private ItemSlotsSystem _bankSlots = default!;
    [Dependency] private PowerCellSystem _bankPowerCell = default!;
    [Dependency] private SharedContainerSystem _bankContainers = default!;

    private void InitializePersonalTerminals()
    {
        SubscribeLocalEvent<PersonalBankTerminalComponent, BoundUserInterfaceMessageAttempt>(OnPersonalOpenAttempt);
        SubscribeLocalEvent<PersonalBankTerminalComponent, OpenPersonalBankMessage>(OnOpenPdaBank);
        SubscribeLocalEvent<PersonalBankTerminalComponent, BoundUIOpenedEvent>(OnPersonalOpened);
        SubscribeLocalEvent<PersonalBankTerminalComponent, BoundUIClosedEvent>(OnPersonalClosed);
        SubscribeLocalEvent<PersonalBankTerminalComponent, PersonalBankRequest>(OnPersonalRequest);
        SubscribeLocalEvent<PersonalBankTerminalComponent, EntInsertedIntoContainerMessage>(OnBankCardInserted);
        SubscribeLocalEvent<PersonalBankTerminalComponent, EntRemovedFromContainerMessage>(OnBankCardRemoved);
        InitializeBankInteractions();
    }

    private bool CanUseTerminal(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor)
    {
        if (!IsBankEntityAvailable(terminal) || !IsBankEntityAvailable(actor))
            return false;

        if (!HasComp<ActorComponent>(actor))
            return false;

        if (terminal.Comp.Mode == PersonalBankMode.Atm && !IsAtmOperational(terminal))
            return false;

        if (terminal.Comp.Mode == PersonalBankMode.Payment && !_bankPowerCell.HasCharge(terminal.Owner, PaymentCharge))
            return false;

        return _actionBlocker.CanInteract(actor, terminal) && _interaction.InRangeAndAccessible(actor, terminal.Owner);
    }

    private bool IsAtmOperational(EntityUid terminal)
    {
        if (!TryComp<ApcPowerReceiverComponent>(terminal, out var power))
            return false;

        if (!power.Powered || power.PowerDisabled)
            return false;

        if (!Transform(terminal).Anchored)
            return false;

        return !TryComp<DestructibleComponent>(terminal, out var damage) || !damage.IsBroken;
    }

    private EntityUid? ResolveTerminalStation(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor)
    {
        if (terminal.Comp.Mode == PersonalBankMode.Atm)
            return _station.GetOwningStation(terminal.Owner);

        // A portable device follows its actual container owner's grid, not a remote account's home station.
        var location = _bankContainers.TryGetOuterContainer(terminal, Transform(terminal), out var outer)
            ? outer.Owner
            : terminal.Owner;
        var station = _station.GetOwningStation(location);
        return station == _station.GetOwningStation(actor) ? station : null;
    }

    private bool UpdatePersonalStation(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session)
    {
        var station = ResolveTerminalStation(terminal, session.Actor);
        if (session.Station == station)
            return false;

        EndAuthentication(session);
        session.Station = station;
        session.Token = NewToken();
        // A confirmation for the previous station's invoice must not be presented on the new station.
        if (terminal.Comp.Mode == PersonalBankMode.Payment && session.PaymentInvoiceSerial != null)
            ClosePersonalSession(terminal, session);

        return true;
    }

    private bool CanOpenPersonal(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor)
    {
        if (!CanUseTerminal(terminal, actor))
            return false;

        if (terminal.Comp.Mode == PersonalBankMode.Pda && !_ui.IsUiOpen(terminal.Owner, PdaUiKey.Key, actor))
            return false;

        if (terminal.Comp.Mode == PersonalBankMode.Payment)
        {
            if (!TryComp<PersonalBankSessionComponent>(terminal, out var presented) || presented.Actor != actor)
                return false;

            return GetPresentedPaymentCard(presented) != null;
        }

        if (!TryComp<PersonalBankSessionComponent>(terminal, out var session) || session.Actor == actor)
            return true;

        return !SessionValid(terminal, session);
    }

    private void OnPersonalOpenAttempt(Entity<PersonalBankTerminalComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is not PersonalBankUiKey.Key || args.Message is not OpenBoundInterfaceMessage)
            return;

        if (!CanOpenPersonal(ent, args.Actor))
            args.Cancel();
    }

    private void OnOpenPdaBank(Entity<PersonalBankTerminalComponent> ent, ref OpenPersonalBankMessage args)
    {
        if (ent.Comp.Mode != PersonalBankMode.Pda || args.UiKey is not PdaUiKey.Key)
            return;

        if (!_ui.IsUiOpen(ent.Owner, PdaUiKey.Key, args.Actor))
            return;

        if (CanOpenPersonal(ent, args.Actor))
            _ui.TryOpenUi(ent.Owner, PersonalBankUiKey.Key, args.Actor);
    }

    private void OnPersonalOpened(Entity<PersonalBankTerminalComponent> terminal, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not PersonalBankUiKey.Key)
            return;

        if (!CanOpenPersonal(terminal, args.Actor) || !TryComp<ActorComponent>(args.Actor, out var actor))
        {
            _ui.CloseUi(terminal.Owner, PersonalBankUiKey.Key, args.Actor);
            return;
        }

        if (terminal.Comp.Mode == PersonalBankMode.Payment)
        {
            // EFTPOS opens only for a valid previously presented card. Never replace that session with an empty one.
            if (!TryComp<PersonalBankSessionComponent>(terminal, out var presented) || presented.User != actor.PlayerSession.UserId)
            {
                _ui.CloseUi(terminal.Owner, PersonalBankUiKey.Key, args.Actor);
                return;
            }

            if (presented.PaymentInvoiceSerial != null && !PaymentInvoiceValid(terminal, presented))
            {
                ClosePersonalSession(terminal, presented);
                return;
            }

            _bankPowerCell.SetDrawEnabled(terminal.Owner, true);
            UpdatePersonalStation(terminal, presented);
            SendPersonalView(terminal, presented);
            return;
        }

        if (TryComp<PersonalBankSessionComponent>(terminal, out var existing))
        {
            if (existing.Actor == args.Actor && SessionValid(terminal, existing))
            {
                UpdatePersonalStation(terminal, existing);
                SendPersonalView(terminal, existing);
                return;
            }

            if (existing.Actor == args.Actor)
                RemComp<PersonalBankSessionComponent>(terminal);
            else
                ClosePersonalSession(terminal, existing);
        }

        var session = EnsureComp<PersonalBankSessionComponent>(terminal);
        session.Actor = args.Actor;
        session.User = actor.PlayerSession.UserId;
        session.Station = ResolveTerminalStation(terminal, args.Actor);
        session.Token = NewToken();
        session.IdleUntil = _timing.CurTime + SessionIdle;
        SendPersonalView(terminal, session);
    }

    private void OnPersonalClosed(Entity<PersonalBankTerminalComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is PersonalBankUiKey.Key && ent.Comp.Mode == PersonalBankMode.Payment)
        {
            if (!_ui.IsUiOpen(ent.Owner, PersonalBankUiKey.Key))
                _bankPowerCell.SetDrawEnabled(ent.Owner, false);
        }

        if (!TryComp<PersonalBankSessionComponent>(ent, out var session) || session.Actor != args.Actor)
            return;

        if (args.UiKey is PersonalBankUiKey.Key)
            RemComp<PersonalBankSessionComponent>(ent);
        else if (ent.Comp.Mode == PersonalBankMode.Pda && args.UiKey is PdaUiKey.Key)
            ClosePersonalSession(ent, session);
    }

    private bool SessionValid(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session)
    {
        if (session.LastOnline && _timing.CurTime >= session.IdleUntil)
            return false;

        if (!TryComp<ActorComponent>(session.Actor, out var actor) || actor.PlayerSession.UserId != session.User)
            return false;

        if (!_ui.IsUiOpen(terminal.Owner, PersonalBankUiKey.Key, session.Actor) || !CanUseTerminal(terminal, session.Actor))
            return false;

        if (terminal.Comp.Mode == PersonalBankMode.Payment)
        {
            if (GetPresentedPaymentCard(session) == null)
                return false;

            return session.PaymentInvoiceSerial == null || PaymentInvoiceValid(terminal, session);
        }

        return terminal.Comp.Mode != PersonalBankMode.Pda || _ui.IsUiOpen(terminal.Owner, PdaUiKey.Key, session.Actor);
    }

    private bool PaymentInvoiceValid(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session)
    {
        if (session.PaymentInvoiceSerial != terminal.Comp.InvoiceSerial || session.Station is not { } station)
            return false;

        return InvoiceActive(terminal.Comp, station);
    }

    private void ClosePersonalSession(EntityUid terminal, PersonalBankSessionComponent session)
    {
        if (TerminatingOrDeleted(terminal))
            return;

        RemComp<PersonalBankSessionComponent>(terminal);
        _ui.CloseUi(terminal, PersonalBankUiKey.Key, session.Actor);
    }

    private EntityUid? GetSessionCard(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session)
    {
        return terminal.Comp.Mode switch
        {
            PersonalBankMode.Payment => GetPresentedPaymentCard(session),
            PersonalBankMode.Pda => _bankSlots.GetItemOrNull(terminal, PdaComponent.PdaIdSlotId),
            _ => _bankSlots.GetItemOrNull(terminal, BankCardSlot)
        };
    }

    private static bool IsCardSlot(PersonalBankTerminalComponent component, string slot)
    {
        return component.Mode switch
        {
            PersonalBankMode.Atm => slot == BankCardSlot,
            PersonalBankMode.Pda => slot == PdaComponent.PdaIdSlotId,
            _ => false
        };
    }

    private void OnBankCardInserted(Entity<PersonalBankTerminalComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (IsCardSlot(ent.Comp, args.Container.ID))
            OnCardChanged(ent);
    }

    private void OnBankCardRemoved(Entity<PersonalBankTerminalComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (IsCardSlot(ent.Comp, args.Container.ID) && TryComp<PersonalBankSessionComponent>(ent, out var session))
            ClosePersonalSession(ent, session);
    }

    private void OnCardChanged(Entity<PersonalBankTerminalComponent> terminal)
    {
        if (!TryComp<PersonalBankSessionComponent>(terminal, out var session))
            return;

        EndAuthentication(session);
        UpdatePersonalStation(terminal, session);
        session.Token = NewToken();
        SendPersonalView(terminal, session);
    }

    private static void EndAuthentication(PersonalBankSessionComponent session)
    {
        session.AccountId = null;
        session.Card = null;
        session.AuthUntil = TimeSpan.Zero;
        session.Offset = 0;
        session.PrintOffset = 0;
        session.PrintTotal = 0;
    }

    private BankAccount? ResolveAuthentication(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session, bool online)
    {
        if (session.AccountId == null)
            return null;

        var account = GetAuthenticatedAccount(terminal, session, online);
        if (account != null)
            return account;

        EndAuthentication(session);
        session.Token = NewToken();
        return null;
    }

    private BankAccount? GetAuthenticatedAccount(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session, bool online)
    {
        if (!online || session.Station is not { } station)
            return null;

        if (_timing.CurTime >= session.AuthUntil || session.Card is not { } card)
            return null;

        if (GetSessionCard(terminal, session) != card || !TryResolveBankCard(station, card, out var account))
            return null;

        return account.Id == session.AccountId ? account : null;
    }

    private bool CanReplaceCard(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session,
        EntityUid card, out Entity<StationBankLedgerComponent> ledger, out BankAccount account)
    {
        ledger = default;
        account = default!;
        if (terminal.Comp.Mode != PersonalBankMode.Atm || !IsPhysicalIdCard(card))
            return false;

        if (!TryResolveOwnAccount(session.Actor, session.User, out ledger, out _, out account) || ledger.Owner != session.Station)
            return false;

        // A lost card cannot be re-associated with a different account while it is still the active credential.
        if (TryComp<BankCardComponent>(card, out var credential) && TryResolveBankCard(credential.Station, card, out var existing))
            return existing == account;

        return !account.Frozen;
    }

    private bool CanClaimCard(Entity<PersonalBankTerminalComponent> terminal, EntityUid card)
    {
        if (terminal.Comp.Mode != PersonalBankMode.Atm || !IsPhysicalIdCard(card))
            return false;

        return !TryComp<BankCardComponent>(card, out var credential) || !TryResolveBankCard(credential.Station, card, out _);
    }

    private bool IsPhysicalIdCard(EntityUid card)
    {
        if (!IsBankEntityAvailable(card))
            return false;

        return _idCards.TryGetIdCard(card, out var id) && id.Owner == card;
    }

    private void OnPersonalRequest(Entity<PersonalBankTerminalComponent> terminal, ref PersonalBankRequest args)
    {
        if (args.UiKey is not PersonalBankUiKey.Key)
            return;

        if (!TryComp<PersonalBankSessionComponent>(terminal, out var session) || session.Actor != args.Actor)
            return;

        var now = _timing.CurTime;
        if (now < session.NextRequest)
            return;

        var initialRefresh = args.Token == 0 && args.Action == PersonalBankAction.Refresh;
        if (!initialRefresh && args.Token != session.Token)
            return;

        session.NextRequest = now + TimeSpan.FromSeconds(0.35);
        if (!SessionValid(terminal, session))
        {
            ClosePersonalSession(terminal, session);
            return;
        }

        if (UpdatePersonalStation(terminal, session))
        {
            SendPersonalView(terminal, session);
            return;
        }

        session.IdleUntil = now + SessionIdle;
        session.Token = NewToken();
        if (!ValidPersonalRequest(args))
        {
            SendPersonalView(terminal, session, "bank-invalid-operation");
            return;
        }

        var status = ProcessPersonalRequest(terminal, session, args);
        if (terminal.Comp.Mode == PersonalBankMode.Payment && ShouldClosePaymentSession(args.Action, status))
        {
            if (!string.IsNullOrEmpty(status))
                _popup.PopupEntity(Loc.GetString(status), terminal, session.Actor);

            var sessionStation = session.Station;
            ClosePersonalSession(terminal, session);
            if (args.Action == PersonalBankAction.Pay && sessionStation is { } paymentStation)
                QueueStationRefresh(paymentStation);

            return;
        }

        SendPersonalView(terminal, session, status);
        if (IsRejectedStatus(status) && _timing.CurTime >= session.NextRejectedAudit)
        {
            session.NextRejectedAudit = _timing.CurTime + TimeSpan.FromSeconds(1);
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Bank request {args.Action} rejected ({status}) for {ToPrettyString(session.Actor):actor} at {ToPrettyString(terminal):terminal}");
        }

        if (session.Station is not { } station)
            return;

        if (ChangesBankState(args.Action, status))
            QueueStationRefresh(station);
    }

    private static bool ValidPersonalRequest(PersonalBankRequest request)
    {
        if (request.Offset < 0 || request.Pin is not { Length: <= BankingCredentials.PinDigits })
            return false;

        return request.Target is { Length: <= 16 };
    }

    private static bool ShouldClosePaymentSession(PersonalBankAction action, string status)
    {
        if (action == PersonalBankAction.Logout || status == "bank-invoice-created")
            return true;

        return action == PersonalBankAction.Pay && status == "bank-operation-success";
    }

    private static bool ChangesBankState(PersonalBankAction action, string status)
    {
        if (status is "bank-report-printed" or "bank-print-more")
            return true;

        if (status != "bank-operation-success")
            return false;

        return action is PersonalBankAction.Withdraw or PersonalBankAction.Transfer or PersonalBankAction.Pay or
            PersonalBankAction.ReplaceCard or PersonalBankAction.ClaimAccount;
    }

    private static bool IsRejectedStatus(string status)
    {
        return !string.IsNullOrEmpty(status) && status is not ("bank-operation-success" or "bank-report-printed" or
            "bank-print-more" or "bank-invoice-created" or "bank-invoice-cleared" or "bank-operation-wait");
    }

    private string ProcessPersonalRequest(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session, PersonalBankRequest args)
    {
        switch (args.Action)
        {
            case PersonalBankAction.Refresh:
                return "";
            case PersonalBankAction.Logout:
                EndAuthentication(session);
                return "";
            case PersonalBankAction.Eject when terminal.Comp.Mode == PersonalBankMode.Atm:
                EndAuthentication(session);
                if (!_bankSlots.TryEject(terminal, BankCardSlot, session.Actor, out var item))
                    return "bank-card-required";

                _hands.PickupOrDrop(session.Actor, item.Value, suppressPickupSound: true);
                return "";
        }

        if (!TryGetOnlineLedger(session.Station, out var ledger))
        {
            EndAuthentication(session);
            return "bank-offline";
        }

        if (args.Action is PersonalBankAction.Login or PersonalBankAction.ReplaceCard or PersonalBankAction.ClaimAccount)
            return Authenticate(terminal, session, args, ledger);

        var account = ResolveAuthentication(terminal, session, true);
        if (account == null)
            return "bank-login-required";

        if (args.Action == PersonalBankAction.History)
        {
            session.Offset = Math.Min(args.Offset, Math.Max(0, account.History.Count - 1));
            return "";
        }

        if (args.Action == PersonalBankAction.Print && terminal.Comp.Mode == PersonalBankMode.Atm)
            return PrintPersonalHistory(ledger, terminal, session, account);

        if (account.Frozen)
            return "bank-account-frozen";

        return args.Action switch
        {
            PersonalBankAction.Transfer when terminal.Comp.Mode != PersonalBankMode.Payment =>
                Transfer(ledger, terminal, session.Actor, account.Id, args.Target, args.Amount),
            PersonalBankAction.Withdraw when terminal.Comp.Mode == PersonalBankMode.Atm => Withdraw(ledger, terminal, session.Actor, account, args.Amount),
            PersonalBankAction.SetInvoice when terminal.Comp.Mode == PersonalBankMode.Payment && session.PaymentInvoiceSerial == null => SetInvoice(ledger, terminal, session, account, args.Target, args.Amount),
            PersonalBankAction.ClearInvoice when CanClearInvoice(terminal, session, account) => ClearInvoice(terminal.Comp),
            PersonalBankAction.Pay when terminal.Comp.Mode == PersonalBankMode.Payment && PaymentInvoiceValid(terminal, session) => PayInvoice(ledger, terminal, session.Actor, account),
            _ => "bank-invalid-operation"
        };
    }

    private static bool CanClearInvoice(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session, BankAccount account)
    {
        if (terminal.Comp.Mode != PersonalBankMode.Payment || session.PaymentInvoiceSerial != null)
            return false;

        return terminal.Comp.InvoiceCreator == account.Id;
    }

    private string Authenticate(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session,
        PersonalBankRequest args, Entity<StationBankLedgerComponent> ledger)
    {
        EndAuthentication(session);
        if (GetSessionCard(terminal, session) is not { } card)
            return terminal.Comp.Mode == PersonalBankMode.Payment ? "bank-card-tap-required" : "bank-card-required";

        var now = _timing.CurTime;
        if (now < session.AuthLockedUntil)
            return "bank-session-pin-locked";

        if (now < terminal.Comp.NextAuthenticationAttempt)
            return "bank-operation-wait";

        // The physical endpoint has one user at a time; the short cooldown must survive reopening.
        terminal.Comp.NextAuthenticationAttempt = now + TimeSpan.FromSeconds(1);
        BankAccount account;
        switch (args.Action)
        {
            case PersonalBankAction.ReplaceCard:
                if (!CanReplaceCard(terminal, session, card, out _, out account))
                    return FailAuthentication(session, "bank-card-replacement-denied");
                break;
            case PersonalBankAction.ClaimAccount:
                if (!CanClaimCard(terminal, card) || !ledger.Comp.Accounts.TryGetValue(args.Target, out account!))
                    return FailAuthentication(session, "bank-claim-denied");

                if (account.Kind != BankAccountKind.Personal || account.Automatic)
                    return FailAuthentication(session, "bank-claim-denied");

                if (account.ActiveCard != null || account.Frozen)
                    return FailAuthentication(session, "bank-claim-denied");
                break;
            default:
                if (!TryResolveBankCard(ledger.Owner, card, out account))
                    return FailAuthentication(session, "bank-card-invalid");
                break;
        }

        var result = VerifyPin(account, args.Pin);
        if (result is "bank-pin-invalid" or "bank-pin-locked")
            return FailAuthentication(session, result);

        if (result != "bank-operation-success")
            return result;

        if (args.Action is PersonalBankAction.ReplaceCard or PersonalBankAction.ClaimAccount)
        {
            BindCard(ledger, account, card);
            Audit(ledger, terminal, session.Actor, BankOperation.CardReplacement, account);
        }

        session.FailedAuthAttempts = 0;
        session.Card = card;
        session.AccountId = account.Id;
        session.AuthUntil = now + SessionAuthentication;
        return result;
    }

    private string FailAuthentication(PersonalBankSessionComponent session, string reason)
    {
        if (++session.FailedAuthAttempts < 5)
            return reason;

        session.FailedAuthAttempts = 0;
        session.AuthLockedUntil = _timing.CurTime + TimeSpan.FromSeconds(30);
        return reason == "bank-pin-locked" ? reason : "bank-session-pin-locked";
    }

    private void SendPersonalView(Entity<PersonalBankTerminalComponent> terminal, PersonalBankSessionComponent session, string status = "", bool? bankOnline = null)
    {
        if (TerminatingOrDeleted(terminal) || !_ui.IsUiOpen(terminal.Owner, PersonalBankUiKey.Key, session.Actor))
            return;

        var online = bankOnline ?? (session.Station is { } station && IsOnline(station));
        if (online && !session.LastOnline)
            session.IdleUntil = _timing.CurTime + SessionIdle;

        session.LastOnline = online;
        var account = ResolveAuthentication(terminal, session, online);
        BankAccountView? view = account == null ? null : new BankAccountView(account.Id, account.Name, account.Kind, account.Balance, account.Frozen);
        var history = new List<BankAuditView>(PageSize);
        var invoiceName = "";
        var invoiceId = "";
        var invoiceAmount = 0;
        if (online && TryComp<StationBankLedgerComponent>(session.Station, out var ledger))
        {
            if (account != null && terminal.Comp.Mode != PersonalBankMode.Payment)
            {
                var total = account.History.Count;
                for (var i = session.Offset; i < total && history.Count < PageSize; i++)
                    history.Add(ledger.Audit[account.History[total - i - 1]]);
            }

            if (terminal.Comp.Mode == PersonalBankMode.Payment && session.Station is { } origin)
            {
                if (InvoiceActive(terminal.Comp, origin) && ledger.Accounts.TryGetValue(terminal.Comp.InvoiceTarget, out var recipient))
                {
                    invoiceName = recipient.Name;
                    invoiceId = recipient.Id;
                    invoiceAmount = terminal.Comp.InvoiceAmount;
                }
            }
        }

        var card = GetSessionCard(terminal, session);
        var (recognized, replace, claim) = GetCardAvailability(terminal, session, card, online, account != null);
        session.LastBalance = account?.Balance ?? 0;
        session.LastHistoryCount = account?.History.Count ?? 0;
        session.LastFrozen = account?.Frozen ?? false;
        session.LastInvoiceAmount = invoiceAmount;
        session.LastCardRecognized = recognized;
        session.LastReplacementAllowed = replace;
        session.LastClaimAllowed = claim;
        var canCancelInvoice = account != null && CanClearInvoice(terminal, session, account);
        _ui.ServerSendUiMessage(terminal.Owner, PersonalBankUiKey.Key,
            new PersonalBankView(terminal.Comp.Mode, online, session.Token, card != null, recognized, replace,
                claim, view, history.ToArray(),
                session.Offset, account?.History.Count ?? 0, invoiceId, invoiceName, invoiceAmount,
                invoiceAmount > 0 && canCancelInvoice,
                session.PaymentInvoiceSerial != null, session.PrintOffset < session.PrintTotal, online ? status : "bank-offline"), session.Actor);
    }

    private (bool Recognized, bool Replace, bool Claim) GetCardAvailability(Entity<PersonalBankTerminalComponent> terminal,
        PersonalBankSessionComponent session, EntityUid? card, bool online, bool loggedIn)
    {
        if (!online || card is not { } inserted)
            return (false, false, false);

        if (session.Station is not { } station)
            return (false, false, false);

        var recognized = TryResolveBankCard(station, inserted, out _);
        return (recognized, !loggedIn && CanReplaceCard(terminal, session, inserted, out _, out _),
            !loggedIn && CanClaimCard(terminal, inserted));
    }

    private void MaintainPersonalSessions()
    {
        EntityUid? lastStation = null;
        var online = false;
        var sessions = EntityQueryEnumerator<PersonalBankSessionComponent, PersonalBankTerminalComponent>();
        while (sessions.MoveNext(out var uid, out var session, out var terminal))
        {
            if (!SessionValid((uid, terminal), session))
            {
                ClosePersonalSession(uid, session);
                continue;
            }

            var changedStation = UpdatePersonalStation((uid, terminal), session);
            if (session.Station != lastStation)
            {
                lastStation = session.Station;
                online = lastStation is { } station && IsOnline(station);
            }

            if (changedStation || online != session.LastOnline)
                SendPersonalView((uid, terminal), session, bankOnline: online);
            else if (online)
            {
                if (session.AccountId != null && _timing.CurTime >= session.AuthUntil)
                    SendPersonalView((uid, terminal), session, "bank-session-expired", true);
                else if (session.LastInvoiceAmount > 0 && lastStation is { } invoiceStation)
                {
                    if (!InvoiceActive(terminal, invoiceStation))
                        SendPersonalView((uid, terminal), session, bankOnline: true);
                }
            }
        }
    }

    private void RefreshPersonalTerminals(EntityUid station, EntityUid? exceptConsole = null, EntityUid? exceptActor = null)
    {
        bool? online = null;
        var sessions = EntityQueryEnumerator<PersonalBankSessionComponent, PersonalBankTerminalComponent>();
        while (sessions.MoveNext(out var uid, out var session, out var terminal))
        {
            if (session.Station != station)
                continue;

            if (uid == exceptConsole && session.Actor == exceptActor)
                continue;

            if (!SessionValid((uid, terminal), session))
            {
                ClosePersonalSession(uid, session);
                continue;
            }

            online ??= IsOnline(station);
            if (UpdatePersonalStation((uid, terminal), session))
            {
                SendPersonalView((uid, terminal), session);
                continue;
            }

            if (online.Value != session.LastOnline)
            {
                SendPersonalView((uid, terminal), session, bankOnline: online.Value);
                continue;
            }

            if (!online.Value)
                continue;

            // No private history reconstruction or network traffic for an unrelated account change.
            if (session.AccountId == null)
            {
                var (recognized, replace, claim) = GetCardAvailability((uid, terminal), session, GetSessionCard((uid, terminal), session), true, false);
                var availability = (recognized, replace, claim);
                var previous = (session.LastCardRecognized, session.LastReplacementAllowed, session.LastClaimAllowed);
                if (availability != previous)
                    SendPersonalView((uid, terminal), session, bankOnline: true);
                continue;
            }

            var account = ResolveAuthentication((uid, terminal), session, true);
            if (account == null || HasAccountViewChanged(session, account))
                SendPersonalView((uid, terminal), session, bankOnline: true);
        }
    }

    private static bool HasAccountViewChanged(PersonalBankSessionComponent session, BankAccount account)
    {
        if (account.Balance != session.LastBalance || account.History.Count != session.LastHistoryCount)
            return true;

        return account.Frozen != session.LastFrozen;
    }
}
