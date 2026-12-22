// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared.SS220.CCVars;
using Robust.Client;
using Robust.Client.State;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Sponsors;

public sealed partial class SponsorUIController : UIController
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private GuidebookUIController _guidebook = default!;
    [Dependency] private InfoUIController _info = default!;

    private SponsorWindow? _window;
    private bool _autoOpenPending;

    public override void Initialize()
    {
        base.Initialize();
        _client.PlayerJoinedServer += OnPlayerJoinedServer;
        _client.PlayerLeaveServer += OnPlayerLeaveServer;
    }

    private void OnPlayerJoinedServer(object? sender, PlayerEventArgs args)
    {
        _autoOpenPending = string.IsNullOrEmpty(_configuration.GetCVar(CCVars220.SponsorWindowLastShown));
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        if (!_autoOpenPending || _stateManager.CurrentState is not LobbyState ||
            !_info.CanShowLobbyPopup || _guidebook.IsOpen)
            return;

        OpenWindow();
    }

    public void OpenWindow()
    {
        if (_window is { IsOpen: true })
        {
            _window.MoveToFront();
            return;
        }

        _window = UIManager.CreateWindow<SponsorWindow>();
        _window.OnClose += () => _window = null;
        _window.OpenCentered();

        _autoOpenPending = false;
        if (!string.IsNullOrEmpty(_configuration.GetCVar(CCVars220.SponsorWindowLastShown)))
            return;

        _configuration.SetCVar(CCVars220.SponsorWindowLastShown, DateTimeOffset.UtcNow.ToString("O"));
        _configuration.SaveToFile();
    }

    private void OnPlayerLeaveServer(object? sender, PlayerEventArgs args)
    {
        _autoOpenPending = false;
        _window?.Close();
    }
}
