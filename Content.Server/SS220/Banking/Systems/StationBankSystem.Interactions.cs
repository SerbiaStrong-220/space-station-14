// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Components;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.SS220.Banking;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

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
    }

    private void OnBankInteractUsing(Entity<PersonalBankTerminalComponent> terminal, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var usingCash = terminal.Comp.Mode == PersonalBankMode.Atm &&
            (HasComp<CashComponent>(args.Used) || HasComp<BankCertificateComponent>(args.Used) ||
             TryComp<StackComponent>(args.Used, out var stack) && stack.StackTypeId == FakeCredits);
        var usingCard = terminal.Comp.Mode == PersonalBankMode.Payment && HasComp<IdCardComponent>(args.Used);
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

    private void TapPaymentCard(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor, EntityUid card)
    {
        if (GetInsertedCard(terminal) != null)
        {
            ShowBankInteractionResult(terminal, actor, "bank-terminal-card-occupied");
            return;
        }

        if (TryComp<PersonalBankSessionComponent>(terminal, out var session) && session.Actor != actor && SessionValid(terminal, session))
        {
            ShowBankInteractionResult(terminal, actor, "bank-terminal-busy");
            return;
        }

        if (ResolveTerminalStation(terminal, actor) is not { } station || !IsOnline(station) ||
            !TryComp<StationBankLedgerComponent>(station, out var component))
        {
            ShowBankInteractionResult(terminal, actor, "bank-offline-short");
            return;
        }

        // Without an active invoice the card opens the seller's normal authenticated interface.
        // Tapping the invoice creator's card also opens the management path, never a self-initiated debit.
        if (!InvoiceActive(terminal.Comp, station))
        {
            InsertPaymentCard(terminal, actor);
            return;
        }

        if (!TryResolveBankCard(station, card, out var payer))
        {
            ShowBankInteractionResult(terminal, actor, "bank-card-invalid");
            return;
        }

        if (payer.Id == terminal.Comp.InvoiceCreator || terminal.Comp.InvoiceAmount >= ContactlessLimit)
        {
            InsertPaymentCard(terminal, actor);
            return;
        }

        // Explicit physical use of the card is the payment intent. This path never logs the payer in.
        // Invoice fields are locked until paid or explicitly cancelled, and PayInvoice clears them once.
        var status = PayInvoice((station, component), terminal, actor, payer);
        if (status == "bank-operation-success")
        {
            _popup.PopupEntity(Loc.GetString("bank-tap-paid"), terminal, actor);
            RefreshStationConsoles(station);
            if (TryComp<PersonalBankSessionComponent>(terminal, out var open) && open.Actor == actor)
                SendPersonalView(terminal, open, status);
        }
        else
            ShowBankInteractionResult(terminal, actor, status);
    }

    private void InsertPaymentCard(Entity<PersonalBankTerminalComponent> terminal, EntityUid actor)
    {
        if (!_bankSlots.TryGetSlot(terminal, BankCardSlot, out var slot) ||
            !_bankSlots.TryInsertFromHand(terminal, slot, actor))
        {
            ShowBankInteractionResult(terminal, actor, "bank-card-invalid");
            return;
        }

        if (CanOpenPersonal(terminal, actor))
            _ui.TryOpenUi(terminal.Owner, PersonalBankUiKey.Key, actor);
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
