// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access.Systems;
using Content.Shared.Implants.Components;
using Content.Shared.Medical.SuitSensor;
using Content.Shared.Mind;
using Content.Shared.Roles.Jobs;
using Content.Shared.SS220.Medical;
using Content.Shared.StatusIcon;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Medical;

public sealed class BlueShieldMonitorSystem : EntitySystem
{
    private static readonly ProtoId<JobIconPrototype> NoIdJobIcon = "JobIconNoId";

    [Dependency] private SharedIdCardSystem _idCards = default!;
    [Dependency] private EntityWhitelistSystem _whitelists = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<BlueShieldMonitorComponent, ComponentInit>(OnInit);
    }

    private void OnInit(Entity<BlueShieldMonitorComponent> ent, ref ComponentInit args)
    {
        foreach (var jobId in ent.Comp.HighClearanceProtos)
        {
            if (!_prototypeManager.Resolve(jobId, out var job))
                continue;

            ent.Comp.HighClearanceIcons.Add(job.Icon);
        }
    }

    /// <summary>
    ///     Prepares suit sensor statuses for a crew monitoring console.
    ///     Blue Shield monitors receive a filtered list: high clearance personnel,
    ///     agents disguised as heads (chameleon) and unidentified crew without ID cards.
    ///     All consoles receive copies with server-only filtering fields stripped,
    ///     so modified clients cannot use them to reveal disguised agents.
    /// </summary>
    public Dictionary<string, SuitSensorStatus> ProcessSensorStatus(
        EntityUid uid,
        Dictionary<string, SuitSensorStatus> sensors)
    {
        if (TryComp<BlueShieldMonitorComponent>(uid, out var monitor))
            sensors = FilterBlueShieldSensors(monitor, sensors);

        return StripSensitiveSensorData(sensors);
    }

    private Dictionary<string, SuitSensorStatus> FilterBlueShieldSensors(
        BlueShieldMonitorComponent comp,
        Dictionary<string, SuitSensorStatus> sensors)
    {
        var filtered = new Dictionary<string, SuitSensorStatus>();

        foreach (var (address, sensor) in sensors)
        {
            if (ShouldShowIdentity(sensor, comp))
            {
                filtered.Add(address, sensor);
                continue;
            }

            if (!IsUnidentified(comp, sensor))
                continue;

            filtered.Add(address, MaskIdentity(sensor));
        }

        return filtered;
    }

    private bool ShouldShowIdentity(SuitSensorStatus sensor, BlueShieldMonitorComponent comp)
    {
        if (IsHighClearanceMind(sensor.OwnerUid, comp))
            return true;

        if (IsTrustedHighClearanceCard(sensor, comp))
            return true;

        if (!sensor.IsAgentIdCard)
            return false;

        return comp.HighClearanceIcons.Contains(new ProtoId<JobIconPrototype>(sensor.JobIcon));
    }

    private bool IsHighClearanceMind(NetEntity ownerUid, BlueShieldMonitorComponent comp)
    {
        if (!TryGetEntity(ownerUid, out var owner))
            return false;

        if (!_minds.TryGetMind(owner.Value, out var mindId, out _))
            return false;

        if (!_jobs.MindTryGetJobId(mindId, out var jobId))
            return false;

        if (jobId == null)
            return false;

        return comp.HighClearanceProtos.Contains(jobId.Value);
    }

    /// <summary>
    ///     Returns true if the sensor reports a high clearance job prototype on a trustworthy ID card.
    ///     Agent ID cards are never trustworthy: their owner can rewrite the card's job prototype at will.
    ///     <see cref="SuitSensorStatus.IsAgentIdCard"/> is computed server-side from the presence of
    ///     AgentIDCardComponent, so it cannot be spoofed by a modified client.
    /// </summary>
    private static bool IsTrustedHighClearanceCard(SuitSensorStatus sensor, BlueShieldMonitorComponent comp)
    {
        if (sensor.IsAgentIdCard)
            return false;

        if (sensor.JobPrototypeId == null)
            return false;

        return comp.HighClearanceProtos.Contains(sensor.JobPrototypeId.Value);
    }

    /// <summary>
    ///     Returns a copy of the status with the identity fields replaced by the same
    ///     "unknown" values the suit sensors use when no ID card was found.
    /// </summary>
    private SuitSensorStatus MaskIdentity(SuitSensorStatus sensor)
    {
        var masked = CopyPublicStatus(sensor);
        masked.Name = Loc.GetString("suit-sensor-component-unknown-name");
        masked.Job = Loc.GetString("suit-sensor-component-unknown-job");
        masked.JobIcon = NoIdJobIcon;
        masked.JobDepartments = [];
        return masked;
    }

    /// <summary>
    ///     An unidentified person is someone who is currently implanted with a tracking implant
    ///     and does not have any ID card on them at the moment of the check.
    ///     Both conditions are verified live, so a person appears in the list only while
    ///     they are implanted and ID-less, and leaves it as soon as they get an ID card
    ///     or the implant is removed.
    /// </summary>
    private bool IsUnidentified(BlueShieldMonitorComponent comp, SuitSensorStatus status)
    {
        if (!TryGetEntity(status.OwnerUid, out var owner))
            return false;

        if (!IsTrackedByImplant(comp, status, owner.Value))
            return false;

        return !_idCards.TryFindIdCard(owner.Value, out _);
    }

    /// <summary>
    ///     Checks that the status was reported by a tracking implant which is still inside the person
    ///     the status is reported for.
    /// </summary>
    private bool IsTrackedByImplant(BlueShieldMonitorComponent comp, SuitSensorStatus status, EntityUid owner)
    {
        if (!TryGetEntity(status.SuitSensorUid, out var sensor))
            return false;

        if (!_whitelists.IsWhitelistPass(comp.TrackingImplantWhitelist, sensor.Value))
            return false;

        if (!TryComp<SubdermalImplantComponent>(sensor.Value, out var implant) || implant.ImplantedEntity == null)
            return false;

        return implant.ImplantedEntity.Value == owner;
    }

    private static Dictionary<string, SuitSensorStatus> StripSensitiveSensorData(
        Dictionary<string, SuitSensorStatus> sensors)
    {
        var stripped = new Dictionary<string, SuitSensorStatus>(sensors.Count);

        foreach (var (address, sensor) in sensors)
            stripped[address] = CopyPublicStatus(sensor);

        return stripped;
    }

    private static SuitSensorStatus CopyPublicStatus(SuitSensorStatus sensor)
    {
        return new SuitSensorStatus(
            sensor.OwnerUid,
            sensor.SuitSensorUid,
            sensor.Name,
            sensor.Job,
            sensor.JobIcon,
            sensor.JobDepartments,
            jobPrototypeId: null,
            isAgentIdCard: false)
        {
            Timestamp = sensor.Timestamp,
            IsAlive = sensor.IsAlive,
            TotalDamage = sensor.TotalDamage,
            TotalDamageThreshold = sensor.TotalDamageThreshold,
            Coordinates = sensor.Coordinates,
        };
    }
}
