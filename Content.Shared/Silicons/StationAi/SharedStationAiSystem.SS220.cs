// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using Content.Shared.SS220.Silicons.StationAi;
using Content.Shared.UserInterface;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    private void InitializeEyeSpeed()
    {
        SubscribeLocalEvent<StationAiHeldComponent, IntrinsicUIOpenAttemptEvent>(OnEyeSpeedUiAttempt);
    }

    private void OnEyeSpeedUiAttempt(Entity<StationAiHeldComponent> ent, ref IntrinsicUIOpenAttemptEvent args)
    {
        if (args.Key is StationAiEyeSpeedUiKey.Key && (!ValidateAi((ent.Owner, ent.Comp)) || !TryGetRemoteEye(ent, out _)))
            args.Cancel();
    }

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
