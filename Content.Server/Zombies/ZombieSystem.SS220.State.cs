// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.CombatMode.Pacification;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Serialization.Manager;

namespace Content.Server.Zombies;

public sealed partial class ZombieSystem
{
    [Dependency] private ISerializationManager _stateSerialization = default!;
    [Dependency] private PullingSystem _statePulling = default!;
    [Dependency] private PacificationSystem _statePacification = default!;
}
