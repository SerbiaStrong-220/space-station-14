// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DoAfter;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tools.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Economy;

public abstract partial class SharedEconomyATMSystem : EntitySystem
{
    [Dependency] protected SharedToolSystem Tool = default!;
    [Dependency] protected SharedPopupSystem PopupSystem = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private INetManager _net = default!;

    protected readonly ProtoId<StackPrototype> CashProto = "Credit";
    protected readonly string IdCardSlotName = "idCardSlot";

    public override void Initialize()
    {
        SubscribeLocalEvent<EconomyATMComponent, EconomyATMKeypadMessage>(OnKeypadButtonPressed);
        SubscribeLocalEvent<EconomyATMComponent, EconomyATMKeypadClearMessage>(OnClearButtonPressed);
        SubscribeLocalEvent<EconomyATMComponent, EconomyATMKeypadEnterMessage>(OnEnterButtonPressed);

        SubscribeLocalEvent<EconomyATMComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<EconomyATMComponent, EconomyATMResetEvent>(OnATMReset);

        SubscribeLocalEvent<EconomyATMComponent, GotEmaggedEvent>(OnEmag);
        SubscribeLocalEvent<EconomyATMComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<EconomyATMComponent, BoundUIClosedEvent>(OnUiClosed);
    }

    private void OnUiOpened(Entity<EconomyATMComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateUiState(ent);
    }

    private void OnUiClosed(Entity<EconomyATMComponent> ent, ref BoundUIClosedEvent args)
    {
        if (ent.Comp.PinInputActor != args.Actor)
            return;

        ResetPinInput(ent);
        UpdateUiState(ent);
    }

    private void OnKeypadButtonPressed(Entity<EconomyATMComponent> ent, ref EconomyATMKeypadMessage args)
    {
        if (args.Value is < 0 or > 9
            || ent.Comp.CardState != CardStateEnum.Valid
            || ent.Comp.PinInput.Length >= SharedEconomyBankCardSystem.PinCodeLength
            || (ent.Comp.PinInputActor is { } actor && actor != args.Actor))
        {
            return;
        }

        ent.Comp.PinInputActor = args.Actor;
        ent.Comp.PinInput += args.Value.ToString();

        UpdateUiState(ent);
    }

    private void OnClearButtonPressed(Entity<EconomyATMComponent> ent, ref EconomyATMKeypadClearMessage args)
    {
        if (ent.Comp.PinInputActor != args.Actor)
            return;

        ResetPinInput(ent);
        UpdateUiState(ent);
    }

    protected static void ResetPinInput(Entity<EconomyATMComponent> ent)
    {
        ent.Comp.PinInputActor = null;
        ent.Comp.PinInput = string.Empty;
    }

    protected abstract void OnEnterButtonPressed(Entity<EconomyATMComponent> ent, ref EconomyATMKeypadEnterMessage args);

    protected abstract void OnInteractUsing(Entity<EconomyATMComponent> ent, ref InteractUsingEvent args);

    protected abstract void OnATMReset(Entity<EconomyATMComponent> ent, ref EconomyATMResetEvent args);

    private void OnEmag(Entity<EconomyATMComponent> ent, ref GotEmaggedEvent args)
    {
        args.Handled = true;
        UpdateUiState(ent, emagged: true);
    }

    protected void UpdateUiState(Entity<EconomyATMComponent> ent, bool? emagged = null)
    {
        if (_net.IsClient)
            return;

        var state = new EconomyATMUiState
        {
            CardState = ent.Comp.CardState,
            InfoMessage = ent.Comp.InfoMessage,
            AccountId = ent.Comp.BankAccount.AccountId,
            AccountOwnerName = ent.Comp.BankAccount.AccountOwnerName,
            Balance = ent.Comp.BankAccount.Balance,
            PinInputLength = ent.Comp.PinInput.Length,
            UnemployedAlert = ent.Comp.UnemployedAlert,
            Emagged = emagged ?? HasComp<EmaggedComponent>(ent)
        };

        _ui.SetUiState(ent.Owner, EconomyATMUiKey.Key, state);
    }

    protected void SoftResetATM(Entity<EconomyATMComponent> ent)
    {
        ent.Comp.CardState = CardStateEnum.Absent;
        ent.Comp.InfoMessage = Loc.GetString("economy-atm-ui-insert-card");
        ent.Comp.BankAccount = new();
        ResetPinInput(ent);
        ent.Comp.UnemployedAlert = false;
    }

    [Serializable, NetSerializable]
    public sealed partial class EconomyATMResetEvent : SimpleDoAfterEvent
    {
    }
}

