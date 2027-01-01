// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.Damage;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Server.SS220.Actions;

/// <summary>Server-only gameplay channel state. Removed on completion or interruption.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(DragonBreathSystem)), AutoGenerateComponentPause]
public sealed partial class ActiveDragonBreathComponent : Component
{
    public EntityUid Action;
    public EntityCoordinates Target;
    public Vector2 Direction;
    public MapId Map;
    public EntityUid? AudioStream;
    public EntityUid? Glow;
    public DamageSpecifier Damage = new();

    [DataField, AutoPausedField]
    public TimeSpan EndsAt;

    [DataField, AutoPausedField]
    public TimeSpan NextPulse;

    /// <summary>Next permitted aim update from the controlling client.</summary>
    [DataField, AutoPausedField]
    public TimeSpan NextAimUpdate;

    public readonly HashSet<EntityUid> Targets = new();

    /// <summary>Tiles ignited by this cast. Prevents repeated spawns while aiming along the same path.</summary>
    public readonly HashSet<(EntityUid Grid, Vector2i Tile)> TrailTiles = new();
}
