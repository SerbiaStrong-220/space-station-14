// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Hands.Systems;
using Content.Shared.SS220.Economy;

namespace Content.Client.SS220.Economy;

public sealed class EconomyEFTPOSUi(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private readonly HandsSystem _hands = default!;

    private readonly EconomyEFTPOSWindow _window = new();

    protected override void Open()
    {
        base.Open();
        _window.OnClose += Close;

        _window.Send += SendMessage;
        _window.SettingsOpened += RefreshSettings;
        _hands.OnPlayerSetActiveHand += OnHandChanged;
        _hands.OnPlayerItemAdded += OnHeldItemChanged;
        _hands.OnPlayerItemRemoved += OnHeldItemChanged;

        if (State != null)
        {
            UpdateState(State);
        }

        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not EconomyEFTPOSUiState payment)
            return;

        var localPlayer = PlayerManager.LocalEntity;
        var isPayer = localPlayer != null && payment.Payer == EntMan.GetNetEntity(localPlayer);
        _window.UpdateState(payment, isPayer);
        RefreshSettings();
    }

    private void OnHandChanged(string? hand) => RefreshSettings();

    private void OnHeldItemChanged(string hand, EntityUid item) => RefreshSettings();

    private void RefreshSettings()
    {
        var actor = PlayerManager.LocalEntity;
        var account = actor is { } uid ? EntMan.System<EconomyEFTPOSSystem>().GetActorAccountId(uid) : 0;
        _window.UpdateSettings(account);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hands.OnPlayerSetActiveHand -= OnHandChanged;
            _hands.OnPlayerItemAdded -= OnHeldItemChanged;
            _hands.OnPlayerItemRemoved -= OnHeldItemChanged;
            _window.Close();
        }

        base.Dispose(disposing);
    }
}
