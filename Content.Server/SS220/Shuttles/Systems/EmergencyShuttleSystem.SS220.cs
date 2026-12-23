// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Screens.Components;
using Content.Server.Shuttles.Components;
using Content.Shared.Database;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Server.Shuttles.Systems;

public sealed partial class EmergencyShuttleSystem
{
    private const string AdminDepartureHoldSource = "ss220:administration";
    private readonly HashSet<string> _departureHolds = [];

    /// <summary>
    /// Whether one or more independent sources prevent departure.
    /// </summary>
    public bool IsEmergencyDeparturePaused => _departureHolds.Count > 0;

    /// <summary>
    /// Remaining emergency shuttle departure time, rounded up to whole seconds.
    /// </summary>
    public int EmergencyDepartureSecondsRemaining =>
        Math.Max(0, (int)Math.Ceiling(_consoleAccumulator));

    /// <summary>
    /// Adds an independent departure hold before FTL startup.
    /// </summary>
    public bool TryAddEmergencyDepartureHold(string sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId) ||
            !EmergencyShuttleArrived ||
            _launchedShuttles ||
            ShuttlesLeft ||
            _consoleAccumulator <= _shuttle.DefaultStartupTime)
            return false;

        if (!_departureHolds.Add(sourceId))
            return false;

        _logger.Add(LogType.EmergencyShuttle, LogImpact.High,
            $"Emergency shuttle departure hold added: {sourceId}.");

        if (_departureHolds.Count == 1)
        {
            UpdateEmergencyDepartureTimers();
            AnnounceDepartureControl(true);
            UpdateAllEmergencyConsoles();
        }

        return true;
    }

    /// <summary>
    /// Removes only the hold belonging to the specified source.
    /// </summary>
    public bool TryRemoveEmergencyDepartureHold(string sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId) || !_departureHolds.Remove(sourceId))
            return false;

        _logger.Add(LogType.EmergencyShuttle, LogImpact.High,
            $"Emergency shuttle departure hold removed: {sourceId}.");

        if (!IsEmergencyDeparturePaused)
        {
            UpdateEmergencyDepartureTimers();
            AnnounceDepartureControl(false);
            UpdateAllEmergencyConsoles();
        }

        return true;
    }

    /// <summary>
    /// Applies an administrator-owned departure hold.
    /// </summary>
    public bool PauseEmergencyDeparture()
    {
        return TryAddEmergencyDepartureHold(AdminDepartureHoldSource);
    }

    /// <summary>
    /// Removes the administrator-owned departure hold only.
    /// </summary>
    public bool ResumeEmergencyDeparture()
    {
        return TryRemoveEmergencyDepartureHold(AdminDepartureHoldSource);
    }

    private void AnnounceDepartureControl(bool paused)
    {
        _chatSystem.DispatchGlobalAnnouncement(
            paused
                ? Loc.GetString("emergency-shuttle-departure-paused")
                : Loc.GetString("emergency-shuttle-departure-resumed",
                    ("seconds", EmergencyDepartureSecondsRemaining)),
            sender: Loc.GetString("emergency-shuttle-departure-sender"),
            playSound: false,
            colorOverride: Color.Yellow,
            playTTS: false);

        var recipients = Filter.Broadcast();
        var playback = _audio.PlayGlobal(
            new SoundPathSpecifier("/Audio/Announcements/attention.ogg"),
            recipients,
            recordReplay: true);
    }

    private void UpdateEmergencyDepartureTimers()
    {
        var query = AllEntityQuery<StationEmergencyShuttleComponent>();
        while (query.MoveNext(out var station, out var component))
        {
            if (component.EmergencyShuttle is { } shuttle)
                UpdateEmergencyDepartureTimer(station, shuttle);
        }
    }

    private void UpdateEmergencyDepartureTimer(EntityUid station, EntityUid shuttle)
    {
        if (!TryComp<DeviceNetworkComponent>(shuttle, out var network))
        {
            return;
        }
        var grid = _station.GetLargestGrid(station);
        var stationMap = grid == null ? null : Transform(grid.Value).MapUid;
        var time = TimeSpan.FromSeconds(_consoleAccumulator);

        var payload = new NetworkPayload
        {
            [ShuttleTimerMasks.ShuttleMap] = shuttle,
            [ShuttleTimerMasks.SourceMap] = stationMap,
            [ShuttleTimerMasks.DestMap] = _roundEnd.GetCentcomm(),
            [ShuttleTimerMasks.ShuttleTime] = time,
            [ShuttleTimerMasks.SourceTime] = time,
            [ShuttleTimerMasks.DestTime] = time + TimeSpan.FromSeconds(TransitTime),
            [ShuttleTimerMasks.Docked] = true,
            [ShuttleTimerMasks.Paused] = IsEmergencyDeparturePaused,
        };

        _deviceNetworkSystem.QueuePacket(shuttle, null, payload, network.TransmitFrequency);

    }
}
