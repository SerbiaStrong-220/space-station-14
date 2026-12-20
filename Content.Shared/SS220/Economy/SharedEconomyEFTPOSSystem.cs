// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access.Systems;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Serialization;
using Robust.Shared.Network;

namespace Content.Shared.SS220.Economy;

public abstract partial class SharedEconomyEFTPOSSystem : EntitySystem
{
    [Dependency] private SharedIdCardSystem _idCards = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSPaymentMessage>(OnPaymentButtonPressed);
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSPrintReceiptMessage>(OnPrintReceiptButtonPressed);
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSKeypadMessage>(OnKeypadButtonPressed);
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSKeypadClearMessage>(OnClearButtonPressed);
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSKeypadEnterMessage>(OnEnterButtonPressed);
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSLockMessage>(OnCardLockButtonPressed);
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSSetAmountMessage>(OnSetAmount);

        SubscribeLocalEvent<EconomyEFTPOSComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<EconomyEFTPOSComponent, EconomyEFTPOSResetEvent>(OnEFTPOSReset);
        SubscribeLocalEvent<EconomyEFTPOSComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<EconomyEFTPOSComponent, BoundUIClosedEvent>(OnUiClosed);
    }

    private void OnPaymentButtonPressed(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSPaymentMessage args)
    {
        if (_net.IsClient)
            return;

        TryStartPayment(ent, args.Actor, GetActorAccountId(args.Actor));
    }

    private int GetActorAccountId(EntityUid actor)
    {
        return _idCards.TryFindIdCard(actor, out var card) ? GetCardAccountId(card.Owner) : 0;
    }

    private int GetCardAccountId(EntityUid item)
    {
        return _idCards.TryGetIdCard(item, out var card) && TryComp<EconomyBankCardComponent>(card, out var bankCard)
            ? bankCard.AccountId
            : 0;
    }

    private void TryStartPayment(Entity<EconomyEFTPOSComponent> ent, EntityUid payer, int accountId)
    {
        if (ent.Comp.Payer is { } currentPayer && currentPayer != payer)
        {
            _popupSystem.PopupEntity(Loc.GetString("economy-eftpos-payment-busy"), ent, payer);
            return;
        }

        if (ent.Comp.OwnerBankAccountId == 0 || ent.Comp.Amount <= 0)
        {
            _popupSystem.PopupEntity(Loc.GetString("economy-eftpos-payment-no-price"), ent, payer);
            return;
        }

        if (accountId == 0)
        {
            _popupSystem.PopupEntity(Loc.GetString("economy-eftpos-payment-invalid-card"), ent, payer);
            return;
        }

        if (ent.Comp.OwnerBankAccountId == accountId)
        {
            _popupSystem.PopupEntity(Loc.GetString("economy-eftpos-payment-same-account"), ent, payer);
            return;
        }

        if (!_ui.TryOpenUi(ent.Owner, EconomyEFTPOSKey.Key, payer))
            return;

        if (ent.Comp.Payer == payer && ent.Comp.PayerBankAccountId == accountId)
            return;

        ResetPayment(ent);
        ent.Comp.Payer = payer;
        ent.Comp.PayerBankAccountId = accountId;
        ent.Comp.PaymentCompleted = false;
        UpdateUiState(ent);
    }

    private void OnPrintReceiptButtonPressed(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSPrintReceiptMessage args)
    {
        if (ent.Comp.Payer is { } payer && payer != args.Actor)
            return;

        ent.Comp.PrintReceipt = !ent.Comp.PrintReceipt;
        UpdateUiState(ent);
    }

    private void OnKeypadButtonPressed(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSKeypadMessage args)
    {
        if (args.Value is < 0 or > 9
            || ent.Comp.Payer != args.Actor
            || ent.Comp.PayerPinInput.Length >= SharedEconomyBankCardSystem.PinCodeLength)
        {
            return;
        }

        if (ent.Comp.PayerBankAccountId == default)
            return;

        ent.Comp.PayerPinInput += args.Value.ToString();
        UpdateUiState(ent);
    }

    private void OnClearButtonPressed(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSKeypadClearMessage args)
    {
        if (ent.Comp.Payer != args.Actor)
            return;

        ResetPayment(ent);
        UpdateUiState(ent);
    }

    private void OnUiOpened(Entity<EconomyEFTPOSComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUiState(ent);
    }

    private void OnUiClosed(Entity<EconomyEFTPOSComponent> ent, ref BoundUIClosedEvent args)
    {
        if (ent.Comp.Payer != args.Actor)
            return;

        ResetPayment(ent);
        UpdateUiState(ent);
    }

    protected void ResetPayment(Entity<EconomyEFTPOSComponent> ent)
    {
        ent.Comp.Payer = null;
        ent.Comp.PayerBankAccountId = default;
        ent.Comp.PayerPinInput = string.Empty;
    }

    protected abstract void OnEnterButtonPressed(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSKeypadEnterMessage args);

    private void OnCardLockButtonPressed(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSLockMessage args)
    {
        if (_net.IsClient || ent.Comp.Payer != null || args.Amount < 0)
            return;

        var accountId = GetActorAccountId(args.Actor);
        if (accountId == 0)
        {
            _popupSystem.PopupEntity(Loc.GetString("economy-eftpos-payment-invalid-card"), ent, args.Actor);
            return;
        }

        if (ent.Comp.OwnerBankAccountId == default)
        {
            ent.Comp.OwnerBankAccountId = accountId;
            ent.Comp.Amount = args.Amount;
        }
        else if (ent.Comp.OwnerBankAccountId == accountId)
        {
            ent.Comp.OwnerBankAccountId = default;
            ent.Comp.Amount = 0;
        }
        else
            return;

        ent.Comp.PaymentCompleted = false;
        UpdateUiState(ent);
    }

    private void OnSetAmount(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSSetAmountMessage args)
    {
        if (_net.IsClient || args.Amount <= 0 || ent.Comp.Payer != null)
            return;

        if (ent.Comp.OwnerBankAccountId == 0 || ent.Comp.OwnerBankAccountId != GetActorAccountId(args.Actor))
        {
            _popupSystem.PopupEntity(Loc.GetString("economy-eftpos-price-owner-card"), ent, args.Actor);
            return;
        }

        ent.Comp.Amount = args.Amount;
        ent.Comp.PaymentCompleted = false;
        UpdateUiState(ent);
    }

    private void OnInteractUsing(Entity<EconomyEFTPOSComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<ToolComponent>(args.Used, out var tool) && _tool.HasQuality(args.Used, ent.Comp.EFTPOSResetMethod, tool))
        {
            args.Handled = true;
            _tool.UseTool(args.Used, args.User, ent, ent.Comp.EFTPOSResetDelay, ent.Comp.EFTPOSResetMethod, new EconomyEFTPOSResetEvent(), toolComponent: tool);
            return;
        }

        if (_net.IsClient || !HasComp<EconomyBankCardComponent>(args.Used) && !HasComp<PdaComponent>(args.Used))
            return;

        args.Handled = true;
        TryStartPayment(ent, args.User, GetCardAccountId(args.Used));
    }

    private void OnEFTPOSReset(Entity<EconomyEFTPOSComponent> ent, ref EconomyEFTPOSResetEvent args)
    {
        if (args.Cancelled)
            return;

        ent.Comp.OwnerBankAccountId = default;
        ent.Comp.Amount = default;

        ResetPayment(ent);
        ent.Comp.PrintReceipt = false;
        ent.Comp.PaymentCompleted = false;

        UpdateUiState(ent);

        var locSelf = Loc.GetString("economy-eftpos-reset-self");
        var locOthers = Loc.GetString("economy-eftpos-reset-others", ("user", Identity.Name(args.User, EntityManager)));

        _popupSystem.PopupPredicted(locSelf, locOthers, ent, args.User);
    }

    protected void UpdateUiState(Entity<EconomyEFTPOSComponent> ent)
    {
        if (_net.IsClient)
            return;

        var state = new EconomyEFTPOSUiState
        {
            Locked = ent.Comp.OwnerBankAccountId != default,
            Amount = ent.Comp.Amount,
            OwnerBankAccountId = ent.Comp.OwnerBankAccountId,
            OwnerName = GetOwner(ent.Comp.OwnerBankAccountId),
            Payer = GetNetEntity(ent.Comp.Payer),
            PayerPinInputLength = ent.Comp.PayerPinInput.Length,
            PrintReceipt = ent.Comp.PrintReceipt,
            PaymentCompleted = ent.Comp.PaymentCompleted
        };

        _ui.SetUiState(ent.Owner, EconomyEFTPOSKey.Key, state);
    }

    protected abstract string GetOwner(int ownerBankAccountId);

    [Serializable, NetSerializable]
    public sealed partial class EconomyEFTPOSResetEvent : SimpleDoAfterEvent
    {
    }
}

