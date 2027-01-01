// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Zombies;
using Content.Shared.Mobs;
using Content.Shared.SS220.Zombies;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server.Zombies;

public sealed partial class ZombieSystem
{
    private static readonly TimeSpan AdvancedInfectionDelay = TimeSpan.FromMinutes(1);

    private void InitializeDiagnosis()
    {
        SubscribeLocalEvent<PendingZombieComponent, MobStateChangedEvent>(OnInfectedMobStateChanged);
    }

    private void OnInfectedMobStateChanged(EntityUid uid, PendingZombieComponent infection, MobStateChangedEvent args)
    {
        if (infection.GracePeriod <= TimeSpan.Zero && args.NewMobState == MobState.Critical)
            infection.Advanced = true;
    }

    /// <summary>
    /// The medical result is computed from authoritative infection progression without revealing role or immune status.
    /// </summary>
    public ZombieInfectionStage GetInfectionStage(EntityUid patient)
    {
        if (HasComp<ZombieComponent>(patient))
            return ZombieInfectionStage.Transformed;

        if (!TryComp<PendingZombieComponent>(patient, out var infection))
            return HasComp<ZombifyOnDeathComponent>(patient) ? ZombieInfectionStage.Incubating : ZombieInfectionStage.None;

        return GetPendingInfectionStage(patient, infection);
    }

    private ZombieInfectionStage GetPendingInfectionStage(EntityUid patient, PendingZombieComponent infection)
    {
        if (infection.GracePeriod > TimeSpan.Zero)
            return ZombieInfectionStage.Incubating;

        return infection.Advanced || infection.GracePeriod <= -AdvancedInfectionDelay || _mobState.IsCritical(patient)
            ? ZombieInfectionStage.Advanced
            : ZombieInfectionStage.Symptomatic;
    }

    private void UpdateInfectionWarning(EntityUid patient, PendingZombieComponent infection)
    {
        if (HasComp<ZombieComponent>(patient))
            return;

        var stage = GetPendingInfectionStage(patient, infection);
        if (stage == ZombieInfectionStage.Advanced)
            infection.Advanced = true;

        if (stage == infection.LastWarningStage || !TryComp<ActorComponent>(patient, out _))
            return;

        infection.LastWarningStage = stage;
        var warning = stage switch
        {
            ZombieInfectionStage.Incubating => "zombie-stage-warning-incubating",
            ZombieInfectionStage.Symptomatic => "zombie-stage-warning-symptomatic",
            ZombieInfectionStage.Advanced => "zombie-stage-warning-advanced",
            _ => null,
        };

        if (warning != null)
            _popup.PopupEntity(Loc.GetString(warning), patient, patient, PopupType.MediumCaution);
    }
}
