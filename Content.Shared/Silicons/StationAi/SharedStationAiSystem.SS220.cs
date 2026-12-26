// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Shared.SS220.Silicons.StationAi;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    public static bool IsValidEyeSpeed(float speed) =>
        speed is >= StationAiEyeSpeedComponent.MinSpeed and <= StationAiEyeSpeedComponent.MaxSpeed;

    public bool TryGetRemoteEye(EntityUid ai, [NotNullWhen(true)] out EntityUid? eye)
    {
        eye = null;
        if (!TryGetCore(ai, out var core) ||
            core.Comp is not { Remote: true, RemoteEntity: { } remoteEye } ||
            TerminatingOrDeleted(remoteEye))
        {
            return false;
        }

        eye = remoteEye;
        return true;
    }
}
