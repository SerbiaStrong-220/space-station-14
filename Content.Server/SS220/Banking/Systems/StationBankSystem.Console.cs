// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Security.Cryptography;
using Content.Server.Destructible;
using Content.Server.Power.Components;
using Content.Server.Popups;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Examine;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.Interaction;
using Content.Shared.SS220.Banking;
using Content.Shared.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    private static readonly ProtoId<AccessLevelPrototype> CaptainAccess = "Captain";
    private static readonly ProtoId<AccessLevelPrototype> PersonnelAccess = "HeadOfPersonnel";

    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private PopupSystem _popup = default!;

    private readonly HashSet<EntityUid> _stationRefreshes = [];

    private void InitializeConsole()
    {
        SubscribeLocalEvent<BankConsoleComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<BankConsoleComponent, ExaminedEvent>(OnBankConsoleExamined);
        SubscribeLocalEvent<BankConsoleComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
        SubscribeLocalEvent<BankConsoleComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<BankConsoleComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<BankConsoleComponent, BankPageRequest>(OnPage);
        SubscribeLocalEvent<BankConsoleComponent, BankOperationRequest>(OnOperation);
    }

    private bool CanUse(EntityUid console, EntityUid actor)
    {
        if (TerminatingOrDeleted(console) || TerminatingOrDeleted(actor))
            return false;

        if (EntityManager.IsQueuedForDeletion(console) || EntityManager.IsQueuedForDeletion(actor))
            return false;

        if (!TryComp<ApcPowerReceiverComponent>(console, out var power))
            return false;

        if (!power.Powered || power.PowerDisabled)
            return false;

        if (!TryComp(console, out TransformComponent? transform) || !transform.Anchored)
            return false;

        if (TryComp<DestructibleComponent>(console, out var damage) && damage.IsBroken)
            return false;

        var access = _access.FindAccessTags(actor);
        if (!access.Contains(CaptainAccess) && !access.Contains(PersonnelAccess))
            return false;

        return _actionBlocker.CanInteract(actor, console) && _interaction.InRangeUnobstructed(actor, console);
    }

    private void OnBankConsoleExamined(Entity<BankConsoleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (_station.GetOwningStation(ent.Owner) is not { } station)
        {
            args.PushText(Loc.GetString("bank-console-no-station"));
            return;
        }

        args.PushText(Loc.GetString("bank-console-station", ("station", MetaData(station).EntityName)));
        args.PushText(Loc.GetString(IsOnline(station) ? "bank-online" : "bank-offline-short"));
    }

    private void OnOpenAttempt(Entity<BankConsoleComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled || CanUse(ent, args.User))
            return;

        args.Cancel();
        if (!args.Silent)
            _popup.PopupEntity(Loc.GetString("bank-console-denied"), ent, args.User);
    }

    private void OnMessageAttempt(Entity<BankConsoleComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is not BankingUiKey.Key || args.Message is not OpenBoundInterfaceMessage)
            return;

        if (!CanUse(ent, args.Actor))
            args.Cancel();
    }

    private void OnOpened(Entity<BankConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is not BankingUiKey.Key)
            return;

        if (!CanUse(ent, args.Actor))
        {
            _ui.CloseUi(ent.Owner, BankingUiKey.Key, args.Actor);
            return;
        }

        var session = new BankConsoleSession
        {
            Station = _station.GetOwningStation(ent.Owner),
            Token = NewToken()
        };
        ent.Comp.Sessions[args.Actor] = session;
        SendPage(ent, args.Actor, session);
    }

    private void OnClosed(Entity<BankConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is BankingUiKey.Key)
            ent.Comp.Sessions.Remove(args.Actor);
    }

    private static int NewToken() => RandomNumberGenerator.GetInt32(1, int.MaxValue);

    private bool ValidateConsoleSession(Entity<BankConsoleComponent> ent, EntityUid actor, BankConsoleSession session)
    {
        if (_ui.IsUiOpen(ent.Owner, BankingUiKey.Key, actor) && CanUse(ent, actor))
        {
            if (!UpdateConsoleStation(session, _station.GetOwningStation(ent.Owner)))
                return true;

            SendPage(ent, actor, session);
            return false;
        }

        _ui.CloseUi(ent.Owner, BankingUiKey.Key, actor);
        ent.Comp.Sessions.Remove(actor);
        return false;
    }

    private static bool UpdateConsoleStation(BankConsoleSession session, EntityUid? station)
    {
        if (session.Station == station)
            return false;

        session.Station = station;
        session.Token = NewToken();
        session.StationContextVersion++;
        session.AcceptedPageRequest = 0;
        session.Page = BankPage.Accounts;
        session.Offset = 0;
        session.Filter = "";
        return true;
    }

    private void OnPage(Entity<BankConsoleComponent> ent, ref BankPageRequest args)
    {
        if (args.UiKey is not BankingUiKey.Key || !ent.Comp.Sessions.TryGetValue(args.Actor, out var session))
            return;

        if (_timing.CurTime < session.NextPageRequest)
            return;

        session.NextPageRequest = _timing.CurTime + TimeSpan.FromSeconds(0.15);
        if (!Enum.IsDefined(args.Page) || args.Offset < 0 || args.Filter is not { Length: <= 64 })
            return;

        if (args.RequestId < session.AcceptedPageRequest || args.RequestId < 0)
            return;

        if (!ValidateConsoleSession(ent, args.Actor, session))
            return;

        // The initial request may be sent before the client receives the session context.
        if (args.StationContextVersion != 0 && args.StationContextVersion != session.StationContextVersion)
        {
            SendPage(ent, args.Actor, session);
            return;
        }

        session.Page = args.Page;
        session.Offset = args.Offset;
        session.Filter = args.Filter;
        session.AcceptedPageRequest = args.RequestId;

        SendPage(ent, args.Actor, session);
    }

    private void OnOperation(Entity<BankConsoleComponent> ent, ref BankOperationRequest args)
    {
        if (args.UiKey is not BankingUiKey.Key || !ent.Comp.Sessions.TryGetValue(args.Actor, out var session))
            return;

        if (session.Token != args.Token || _timing.CurTime < session.NextOperation)
            return;

        session.NextOperation = _timing.CurTime + TimeSpan.FromSeconds(0.5);
        if (!ValidateConsoleSession(ent, args.Actor, session))
            return;

        session.Token = NewToken();

        if (session.Station is not { } station || !IsOnline(station))
        {
            SendPage(ent, args.Actor, session, resolvedLedger: null);
            return;
        }

        var ledger = EnsureLedger(station);
        var status = "bank-invalid-operation";

        // Limit all client-controlled strings before lookup or expensive cryptography.
        if (args.Source is { Length: <= 16 } && args.Target is { Length: <= 64 } && args.Pin is { Length: <= BankingCredentials.PinDigits })
        {
            status = args.Operation switch
            {
                BankOperation.Create => CreateAccount(ledger, ent, args.Actor, args.Source, args.Target, args.Pin),
                BankOperation.Transfer => Transfer(ledger, ent, args.Actor, args.Source, args.Target, args.Amount),
                BankOperation.Freeze => SetFrozen(ledger, ent, args.Actor, args.Source, true),
                BankOperation.Unfreeze => SetFrozen(ledger, ent, args.Actor, args.Source, false),
                BankOperation.Print => PrintAudit(ledger, ent, args.Actor, session),
                BankOperation.Redeem => RedeemCertificate(ledger, ent, args.Actor, args.Source, args.Certificate),
                BankOperation.RevokeCard => RevokeManualCard(ledger, ent, args.Actor, args.Source),
                _ => status
            };
        }

        SendPage(ent, args.Actor, session, ledger, status);
        if (IsRejectedStatus(status))
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Bank management request {args.Operation} rejected ({status}) for {ToPrettyString(args.Actor):actor} at {ToPrettyString(ent):terminal}");

        if (status is "bank-operation-success" or "bank-report-printed")
            QueueStationRefresh(station);
    }

    private void SendPage(EntityUid console, EntityUid actor, BankConsoleSession session, string status = "")
    {
        Entity<StationBankLedgerComponent>? ledger = null;
        if (session.Station is { } station && IsOnline(station))
            ledger = EnsureLedger(station);

        SendPage(console, actor, session, ledger, status);
    }

    private void SendPage(EntityUid console, EntityUid actor, BankConsoleSession session,
        Entity<StationBankLedgerComponent>? resolvedLedger, string status = "")
    {
        if (resolvedLedger is not { } ledger)
        {
            _ui.ServerSendUiMessage(console, BankingUiKey.Key,
                new BankPageMessage(false, session.Token, session.Page, 0, 0, [], [], "bank-offline",
                    session.StationContextVersion, session.AcceptedPageRequest), actor);
            return;
        }

        var accounts = new List<BankAccountView>(PageSize);
        var audit = new List<BankAuditView>(PageSize);
        var total = 0;

        switch (session.Page)
        {
            case BankPage.Accounts:
                foreach (var account in ledger.Comp.Accounts.Values)
                {
                    if (!account.Id.Contains(session.Filter, StringComparison.OrdinalIgnoreCase) &&
                        !account.Name.Contains(session.Filter, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (total >= session.Offset && accounts.Count < PageSize)
                        accounts.Add(CreateAccountView(ledger, account));

                    total++;
                }

                break;
            case BankPage.History:
                if (!ledger.Comp.Accounts.TryGetValue(session.Filter, out var accountHistory))
                    break;

                accounts.Add(CreateAccountView(ledger, accountHistory));
                total = accountHistory.History.Count;
                for (var i = session.Offset; i < total && audit.Count < PageSize; i++)
                    audit.Add(ledger.Comp.Audit[accountHistory.History[total - i - 1]]);

                break;
            case BankPage.Audit:
                total = ledger.Comp.Audit.Count;
                for (var i = session.Offset; i < total && audit.Count < PageSize; i++)
                    audit.Add(ledger.Comp.Audit[i]);

                break;
        }

        _ui.ServerSendUiMessage(console, BankingUiKey.Key,
            new BankPageMessage(true, session.Token, session.Page, session.Offset, total, accounts.ToArray(), audit.ToArray(), status,
                session.StationContextVersion, session.AcceptedPageRequest), actor);
    }

    private void QueueStationRefresh(EntityUid station)
    {
        _stationRefreshes.Add(station);
    }

    private void FlushStationRefreshes()
    {
        foreach (var station in _stationRefreshes)
        {
            if (!TerminatingOrDeleted(station))
                RefreshStationConsoles(station);
        }

        _stationRefreshes.Clear();
    }

    private void RefreshStationConsoles(EntityUid station, EntityUid? changedGrid = null,
        EntityUid? exceptConsole = null, EntityUid? exceptActor = null)
    {
        Entity<StationBankLedgerComponent>? ledger = null;
        var checkedAvailability = false;
        var query = EntityQueryEnumerator<BankConsoleComponent>();
        while (query.MoveNext(out var console, out var component))
        {
            if (component.Sessions.Count == 0 || !TryComp(console, out TransformComponent? transform))
                continue;

            var owningStation = _station.GetOwningStation(console, transform);
            if (owningStation != station && transform.GridUid != changedGrid)
                continue;

            foreach (var (actor, session) in component.Sessions)
            {
                if (console == exceptConsole && actor == exceptActor)
                    continue;

                if (!CanUse(console, actor) || !_ui.IsUiOpen(console, BankingUiKey.Key, actor))
                    continue;

                if (!checkedAvailability)
                {
                    if (IsOnline(station))
                        ledger = EnsureLedger(station);

                    checkedAvailability = true;
                }

                UpdateConsoleStation(session, owningStation);
                var visibleLedger = owningStation == station ? ledger : null;
                SendPage(console, actor, session, visibleLedger);
            }
        }

        RefreshPersonalTerminals(station, exceptConsole, exceptActor);
    }
}
