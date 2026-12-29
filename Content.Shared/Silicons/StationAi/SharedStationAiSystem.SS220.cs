// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>
    /// Tries to get the AI's active remote eye, excluding holograms and deleted entities.
    /// </summary>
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
