// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Server.GameStates;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server.SS220.Pvs;

/// <summary>
/// Coordinates the two navigation-related session override sources. The engine tracks one
/// override per entity/session, so removal by either source must preserve the other source.
/// </summary>
public sealed partial class NavigationPvsOverrideSystem : EntitySystem
{
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly HashSet<SessionPvsEntry> _radar = [];
    private readonly HashSet<SessionPvsEntry> _forcefields = [];
    private readonly List<SessionPvsEntry> _removed = [];

    public override void Initialize()
    {
        base.Initialize();
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        // The engine clears the actual session overrides on disconnect. Forget local ownership
        // immediately too, so reconnecting cannot leave an obsolete session entry in our union.
        _radar.RemoveWhere(entry => entry.Session == args.Session);
        _forcefields.RemoveWhere(entry => entry.Session == args.Session);
    }

    /// <summary>Reconciles the overrides needed for the currently open navigation interfaces.</summary>
    internal void UpdateRadarOverrides(HashSet<SessionPvsEntry> desired)
    {
        Reconcile(_radar, _forcefields, desired);
    }

    /// <summary>Reconciles the overrides needed for proximity to a forcefield.</summary>
    internal void UpdateForcefieldOverrides(HashSet<SessionPvsEntry> desired)
    {
        Reconcile(_forcefields, _radar, desired);
    }

    internal bool HasRadarOverride(SessionPvsEntry entry) => _radar.Contains(entry);
    internal bool HasForcefieldOverride(SessionPvsEntry entry) => _forcefields.Contains(entry);

    private void Reconcile(HashSet<SessionPvsEntry> current, HashSet<SessionPvsEntry> other,
        HashSet<SessionPvsEntry> desired)
    {
        // The engine itself clears overrides when an entity is deleted or a player disconnects.
        // Both producers rebuild their desired set each tick, including the empty/idle case.
        foreach (var entry in current)
        {
            if (!desired.Contains(entry))
                _removed.Add(entry);
        }

        foreach (var entry in _removed)
        {
            current.Remove(entry);
            if (!other.Contains(entry))
                _pvs.RemoveSessionOverride(entry.Entity, entry.Session);
        }
        _removed.Clear();

        foreach (var entry in desired)
        {
            if (current.Add(entry) && !other.Contains(entry))
                _pvs.AddSessionOverride(entry.Entity, entry.Session);
        }
    }

    public override void Shutdown()
    {
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
        UpdateRadarOverrides([]);
        UpdateForcefieldOverrides([]);
        base.Shutdown();
    }
}

/// <summary>A single entity/session pair for the navigation PVS override union.</summary>
internal readonly record struct SessionPvsEntry(EntityUid Entity, ICommonSession Session);
