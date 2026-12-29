// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.PDA;
using Content.Shared.SS220.Banking;
using Content.Shared.Verbs;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Player;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    private const int ContactlessLimit = 500;
    private static readonly ProtoId<StackPrototype> FakeCredits = "FakeCredit";
    private static readonly SoundSpecifier PaymentSuccessSound = new SoundPathSpecifier("/Audio/SS220/Machines/Banking/cashregister.ogg");
    private static readonly SoundSpecifier DepositSuccessSound = new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg");
    private static readonly SoundSpecifier BankDeclineSound = new SoundPathSpecifier("/Audio/Effects/Cargo/buzz_two.ogg");

    private void InitializeBankInteractions()
    {
        SubscribeLocalEvent<PersonalBankTerminalComponent, InteractUsingEvent>(OnBankInteractUsing, before: [typeof(ItemSlotsSystem)]);
        SubscribeLocalEvent<PersonalBankTerminalComponent, ExaminedEvent>(OnBankTerminalExamined);
        SubscribeLocalEvent<PersonalBankTerminalComponent, GetVerbsEvent<InteractionVerb>>(OnPaymentManagementVerb);
    }

    private void OnBankInteractUsing(Entity<PersonalBankTerminalComponent> terminal, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var usingCash = terminal.Comp.Mode == PersonalBankMode.Atm &&
            (HasComp<CashComponent>(args.Used) || HasComp<BankCertificateComponent>(args.Used) ||
             TryComp<StackComponent>(args.Used, out var stack) && stack.StackTypeId == FakeCredits);
        var usingCard = terminal.Comp.Mode == PersonalBankMode.Payment && _idCards.TryGetIdCard(args.Used, out _);
        if (!usingCash && !usingCard)
            return;

        args.Handled = true;
        if (!CanUseTerminal(terminal, args.User) || _hands.GetActiveItem(args.User) != args.Used ||
            TerminatingOrDeleted(args.Used) || EntityManager.IsQueuedForDeletion(args.Used) ||
            !_actionBlocker.CanUseHeldEntity(args.User, args.Used))
            return;

        var now = _timing.CurTime;
        if (now < terminal.Comp.NextPhysicalInteraction)
            return;

        terminal.Comp.NextPhysicalInteraction = now + TimeSpan.FromSeconds(0.5);
        if (usingCash)
            DepositFromInteraction(terminal, args.User, args.Used);
        else
            TapPaymentCard(terminal, args.User, args.Used);
    }

    private void DepositFromInteraction(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor, EntityUid item)
    {
        if (ResolveTerminalStation(terminal, actor) is not { } station || !IsOnline(station) ||
            !TryComp<StationBankLedgerComponent>(station, out var component))
        {
            ShowBankInteractionResult(terminal, actor, "bank-offline-short");
            return;
        }

        if (!TryComp<PersonalBankSessionComponent>(terminal, out var session) || session.Actor != actor ||
            !SessionValid(terminal, session) || UpdatePersonalStation(terminal, session))
        {
            ShowBankInteractionResult(terminal, actor, "bank-login-required");
            return;
        }

        var account = ResolveAuthentication(terminal, session, true);
        if (account == null || account.Frozen)
        {
            ShowBankInteractionResult(terminal, actor, account == null ? "bank-login-required" : "bank-account-frozen");
            SendPersonalView(terminal, session);
            return;
        }

        var status = Deposit((station, component), terminal, actor, account, item);
        session.Token = NewToken();
        session.IdleUntil = _timing.CurTime + SessionIdle;
        SendPersonalView(terminal, session, status);
        if (status == "bank-operation-success")
        {
            _bankAudio.PlayPvs(DepositSuccessSound, terminal);
            _popup.PopupEntity(Loc.GetString("bank-deposit-complete"), terminal, actor);
            RefreshStationConsoles(station, exceptConsole: terminal.Owner, exceptActor: actor);
        }
        else
            ShowBankInteractionResult(terminal, actor, status);
    }

    private bool TryGetHeldPaymentCard(EntityUid actor, EntityUid item, out EntityUid card)
    {
        card = default;
        if (_hands.GetActiveItem(actor) != item || TerminatingOrDeleted(item) || EntityManager.IsQueuedForDeletion(item) ||
            !_actionBlocker.CanUseHeldEntity(actor, item) || !_idCards.TryGetIdCard(item, out var identity))
            return false;

        card = identity.Owner;
        if (card != item && _bankSlots.GetItemOrNull(item, PdaComponent.PdaIdSlotId) != card)
            return false;

        return !TerminatingOrDeleted(card) && !EntityManager.IsQueuedForDeletion(card);
    }

    private EntityUid? GetPresentedPaymentCard(PersonalBankSessionComponent session)
    {
        if (session.PresentedItem is not { } item || !TryGetHeldPaymentCard(session.Actor, item, out var card) ||
            card != session.PresentedCard)
            return null;

        return card;
    }

    private bool TryResolvePaymentContext(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor, EntityUid item,
        out Entity<StationBankLedgerComponent> ledger, out BankAccount account, out EntityUid card)
    {
        ledger = default;
        account = default!;
        card = default;
        if (!CanUseTerminal(terminal, actor) || !TryGetHeldPaymentCard(actor, item, out card))
            return false;

        if (TryComp<PersonalBankSessionComponent>(terminal, out var session) && session.Actor != actor && SessionValid(terminal, session))
        {
            ShowBankInteractionResult(terminal, actor, "bank-terminal-busy");
            return false;
        }

        if (ResolveTerminalStation(terminal, actor) is not { } station || !IsOnline(station) ||
            !TryComp<StationBankLedgerComponent>(station, out var component))
        {
            ShowBankInteractionResult(terminal, actor, "bank-offline-short");
            return false;
        }

        if (!TryResolveBankCard(station, card, out account))
        {
            ShowBankInteractionResult(terminal, actor, "bank-card-invalid");
            return false;
        }

        ledger = (station, component);
        return true;
    }

    private void TapPaymentCard(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor, EntityUid item)
    {
        if (!TryResolvePaymentContext(terminal, actor, item, out var ledger, out var payer, out var card))
            return;

        if (!InvoiceActive(terminal.Comp, ledger.Owner))
        {
            OpenPresentedPayment(terminal, actor, item, card, ledger.Owner, null);
            return;
        }

        // The invoice creator may also be a customer of a department: compare the actual recipient,
        // never the creator, and use the explicitly requested merchant verb for invoice management.
        if (payer.Id == terminal.Comp.InvoiceTarget)
        {
            ShowBankInteractionResult(terminal, actor, "bank-same-account");
            return;
        }

        if (terminal.Comp.InvoiceAmount >= ContactlessLimit)
        {
            OpenPresentedPayment(terminal, actor, item, card, ledger.Owner, terminal.Comp.InvoiceSerial);
            return;
        }

        // The exact held card is checked above. A low-value tap authorizes this invoice only and never logs in.
        var status = PayInvoice(ledger, terminal, actor, payer);
        if (status == "bank-operation-success")
        {
            if (TryComp<PersonalBankSessionComponent>(terminal, out var open) && open.Actor == actor)
                ClosePersonalSession(terminal, open);

            _popup.PopupEntity(Loc.GetString("bank-tap-paid"), terminal, actor);
            RefreshStationConsoles(ledger.Owner);
        }
        else
            ShowBankInteractionResult(terminal, actor, status);
    }

    private void OnPaymentManagementVerb(Entity<PersonalBankTerminalComponent> terminal, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (terminal.Comp.Mode != PersonalBankMode.Payment || !args.CanAccess || !args.CanInteract ||
            args.Using is not { } item || !TryGetHeldPaymentCard(args.User, item, out _))
            return;

        var actor = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("bank-pos-manage-verb"),
            Act = () =>
            {
                if (TryResolvePaymentContext(terminal, actor, item, out var ledger, out _, out var card))
                    OpenPresentedPayment(terminal, actor, item, card, ledger.Owner, null);
            }
        });
    }

    private void OpenPresentedPayment(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor, EntityUid item,
        EntityUid card, EntityUid station, long? invoiceSerial)
    {
        if (!TryComp<ActorComponent>(actor, out var actorComponent))
            return;

        if (TryComp<PersonalBankSessionComponent>(terminal, out var old))
        {
            if (old.Actor != actor && SessionValid(terminal, old))
                return;

            ClosePersonalSession(terminal, old);
        }

        var session = EnsureComp<PersonalBankSessionComponent>(terminal);
        session.Actor = actor;
        session.User = actorComponent.PlayerSession.UserId;
        session.Station = station;
        session.PresentedItem = item;
        session.PresentedCard = card;
        session.PaymentInvoiceSerial = invoiceSerial;
        session.Token = NewToken();
        session.IdleUntil = _timing.CurTime + SessionIdle;

        if (!_ui.TryOpenUi(terminal.Owner, PersonalBankUiKey.Key, actor) && !_ui.IsUiOpen(terminal.Owner, PersonalBankUiKey.Key, actor))
            RemComp<PersonalBankSessionComponent>(terminal);
    }

    private void ShowBankInteractionResult(EntityUid terminal, EntityUid actor, string status)
    {
        _popup.PopupEntity(Loc.GetString(status), terminal, actor);
        _bankAudio.PlayPvs(BankDeclineSound, terminal);
    }

    private void OnBankTerminalExamined(Entity<PersonalBankTerminalComponent> terminal, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (terminal.Comp.Mode == PersonalBankMode.Atm)
        {
            args.PushText(Loc.GetString("bank-atm-examine-deposit"));
            return;
        }

        if (terminal.Comp.Mode != PersonalBankMode.Payment || ResolveTerminalStation(terminal, args.Examiner) is not { } station ||
            !InvoiceActive(terminal.Comp, station) || !_bankPowerCell.HasCharge(terminal.Owner, 1) || !IsOnline(station) ||
            !TryComp<StationBankLedgerComponent>(station, out var ledger) ||
            !ledger.Accounts.TryGetValue(terminal.Comp.InvoiceTarget, out var recipient))
            return;

        args.PushText(Loc.GetString("bank-pos-examine-invoice", ("name", recipient.Name), ("amount", terminal.Comp.InvoiceAmount)));
        args.PushText(Loc.GetString(terminal.Comp.InvoiceAmount < ContactlessLimit ? "bank-pos-examine-tap" : "bank-pos-examine-pin"));
    }
}
