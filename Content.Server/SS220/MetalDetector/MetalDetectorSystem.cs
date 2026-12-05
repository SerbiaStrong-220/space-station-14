// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Server.Electrocution;
using Content.Server.Chat.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Contraband;
using Content.Shared.Emag.Systems;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Roles;
using Content.Shared.SS220.MetalDetector;
using Content.Shared.Throwing;
using Content.Shared.Wires;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Localization;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.SS220.MetalDetector;

/// <summary>
/// Metal detector gate: scans every creature that walks through the frame and reports contraband,
/// or electrocutes clean visitors in secret mode after an EMAG.
/// </summary>
public sealed partial class MetalDetectorSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private FixtureSystem _fixture = default!;

    private static readonly EntProtoId ClownIdCardProto = "ClownIDCard";

    private static readonly EntProtoId StorageImplantProto = "StorageImplant";

    private static readonly LocId[] CentcomGreetings =
    {
        "metaldetector-job-centcom-1",
        "metaldetector-job-centcom-2",
        "metaldetector-job-centcom-3",
        "metaldetector-job-centcom-4",
        "metaldetector-job-centcom-5",
    };

    private static readonly LocId[] CentcomContraband =
    {
        "metaldetector-contraband-centcom-1",
        "metaldetector-contraband-centcom-2",
        "metaldetector-contraband-centcom-3",
        "metaldetector-contraband-centcom-4",
        "metaldetector-contraband-centcom-5",
    };

    private static readonly Dictionary<ProtoId<JobPrototype>, LocId[]> JobGreetings = new()
    {
        ["Captain"] = new LocId[] { "metaldetector-job-captain" },
        ["HeadOfPersonnel"] = new LocId[] { "metaldetector-job-hop" },
        ["ChiefEngineer"] = new LocId[] { "metaldetector-job-ce" },
        ["ChiefMedicalOfficer"] = new LocId[] { "metaldetector-job-cmo" },
        ["ResearchDirector"] = new LocId[] { "metaldetector-job-rd" },
        ["HeadOfSecurity"] = new LocId[] { "metaldetector-job-hos" },
        ["Quartermaster"] = new LocId[] { "metaldetector-job-qm" },
        ["NanoTrasenRepresentative"] = new LocId[] { "metaldetector-job-ntrep" },
        ["CentralCommandOfficial"] = CentcomGreetings,
        ["CentcomFieldOfficer"] = CentcomGreetings,
    };

    private static readonly Dictionary<ProtoId<JobPrototype>, LocId[]> JobContraband = new()
    {
        ["Captain"] = new LocId[]
        {
            "metaldetector-contraband-captain-1",
            "metaldetector-contraband-captain-2",
            "metaldetector-contraband-captain-3",
        },
        ["NanoTrasenRepresentative"] = new LocId[]
        {
            "metaldetector-contraband-ntrep-1",
            "metaldetector-contraband-ntrep-2",
            "metaldetector-contraband-ntrep-3",
        },
        ["CentralCommandOfficial"] = CentcomContraband,
        ["CentcomFieldOfficer"] = CentcomContraband,
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MetalDetectorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<MetalDetectorComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<MetalDetectorComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<MetalDetectorComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<MetalDetectorComponent, StartCollideEvent>(OnStartCollide);
        SubscribeLocalEvent<MetalDetectorComponent, EndCollideEvent>(OnEndCollide);
        SubscribeLocalEvent<MetalDetectorComponent, GotEmaggedEvent>(OnGotEmagged);
    }

    private void OnMapInit(Entity<MetalDetectorComponent> ent, ref MapInitEvent args)
    {
        UpdateVisualState(ent.Owner);

        // The gate is a sensor: a non-hard fixture covering the passage reports everyone who walks through it.
        if (!TryComp<PhysicsComponent>(ent, out var body))
            return;

        // The sensor only covers the middle of the passage, so walking past the frame does not trigger it.
        var shape = new PhysShapeCircle(ent.Comp.SensorRadius);

        _fixture.TryCreateFixture(ent.Owner,
            shape,
            MetalDetectorComponent.SensorFixtureId,
            hard: false,
            body: body,
            collisionLayer: (int) (CollisionGroup.MidImpassable | CollisionGroup.HighImpassable | CollisionGroup.LowImpassable));
    }

    private void OnAnchorChanged(Entity<MetalDetectorComponent> ent, ref AnchorStateChangedEvent args)
    {
        // Visitors tracked by contacts are only valid while the gate stays in place.
        ent.Comp.Visitors.Clear();

        if (args.Anchored && TryComp<PhysicsComponent>(ent, out var body))
            _physics.RegenerateContacts((ent.Owner, body));
    }

    private void OnStartCollide(Entity<MetalDetectorComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != MetalDetectorComponent.SensorFixtureId)
            return;

        var target = args.OtherEntity;

        if (TerminatingOrDeleted(target) || !_power.IsPowered(ent.Owner) || !ent.Comp.SwitchedOn)
            return;

        // Contraband thrown through the gate is caught too, but it does not count as a visitor.
        if (!HasComp<MobStateComponent>(target)
            && TryComp<ThrownItemComponent>(target, out var thrown)
            && !thrown.Landed
            && ScanEntity(target, 0, ent.Comp))
        {
            Alarm(ent, _timing.CurTime, Loc.GetString(ent.Comp.ThrownMessage, ("name", Identity.Name(target, EntityManager))));
            return;
        }

        // Only creatures and entities with containers are of interest; crates at the entrance are ignored.
        if (!HasComp<InventoryComponent>(target) && !HasComp<ContainerManagerComponent>(target))
            return;

        // Ghosts are not scanned.
        if (HasComp<GhostComponent>(target))
            return;

        ent.Comp.Visitors.RemoveWhere(uid => TerminatingOrDeleted(uid));

        // Announcements and shocks only happen on entry so the gate does not repeat them.
        if (!ent.Comp.Visitors.Add(target))
            return;

        var now = _timing.CurTime;
        var contraband = HasContraband(target, ent.Comp);

        // Secret mode: contraband gets the clear message, otherwise the visitor is electrocuted.
        if (ent.Comp.Mode == MetalDetectorMode.Secret)
        {
            if (contraband)
                Say(ent, Loc.GetString(ent.Comp.ClearMessage));
            else
                Punish(ent, now, target);

            return;
        }

        if (!contraband)
        {
            Say(ent, GetTaunt(target, ent.Comp) ?? GetGreeting(target, ent.Comp));
            return;
        }

        Alarm(ent, now, GetContrabandMessage(target, ent.Comp));
    }

    private void OnEndCollide(Entity<MetalDetectorComponent> ent, ref EndCollideEvent args)
    {
        if (args.OurFixtureId != MetalDetectorComponent.SensorFixtureId)
            return;

        ent.Comp.Visitors.Remove(args.OtherEntity);
    }

    private void OnGotEmagged(Entity<MetalDetectorComponent> ent, ref GotEmaggedEvent args)
    {
        if (ent.Comp.Mode == MetalDetectorMode.Secret)
            return;

        ent.Comp.Mode = MetalDetectorMode.Secret;
        args.Handled = true;
    }

    /// <summary>
    /// Starts the reaction cooldown; returns false while the previous one is still running.
    /// </summary>
    private bool TryStartCooldown(Entity<MetalDetectorComponent> ent, TimeSpan now)
    {
        if (now < ent.Comp.NextAlarm)
            return false;

        ent.Comp.NextAlarm = now + ent.Comp.Cooldown;
        return true;
    }

    private void Say(Entity<MetalDetectorComponent> ent, string message)
    {
        _chat.TrySendInGameICMessage(ent.Owner, message, InGameICChatType.Speak, true);
    }

    private void Alarm(Entity<MetalDetectorComponent> ent, TimeSpan now, string message)
    {
        if (!TryStartCooldown(ent, now))
            return;

        Say(ent, Loc.GetString(message));
        _audio.PlayPvs(ent.Comp.Beep, ent.Owner);
        _popup.PopupEntity(Loc.GetString(ent.Comp.ContrabandPopup), ent.Owner, PopupType.MediumCaution);

        SetVisualState(ent.Owner, MetalDetectorVisualState.Alarm);
        Timer.Spawn(ent.Comp.AlarmDuration, () => ResetVisualState(ent.Owner));
    }

    /// <summary>
    /// Secret mode: electrocutes a visitor who looks too clean.
    /// </summary>
    private void Punish(Entity<MetalDetectorComponent> ent, TimeSpan now, EntityUid target)
    {
        if (!TryStartCooldown(ent, now))
            return;

        // Insulation does not help: the gate shocks regardless of gloves or hardsuit.
        // If the electrocution failed, show no message, flash or sound.
        if (!_electrocution.TryDoElectrocution(target, ent.Owner, ent.Comp.ShockDamage,
                ent.Comp.ShockDuration, true, ent.Comp.ShockSiemens, ignoreInsulation: true))
            return;

        var message = ent.Comp.SecretMessages.Length > 0
            ? ent.Comp.SecretMessages[_random.Next(ent.Comp.SecretMessages.Length)]
            : ent.Comp.ClearMessage;

        Say(ent, Loc.GetString(message));
        _audio.PlayPvs(ent.Comp.ShockSound, target);
        _popup.PopupEntity(Loc.GetString(ent.Comp.ShockPopup), target, PopupType.MediumCaution);

        SetVisualState(ent.Owner, MetalDetectorVisualState.Secret);
        Timer.Spawn(ent.Comp.AlarmDuration, () => ResetVisualState(ent.Owner));
    }

    private void SetVisualState(EntityUid uid, MetalDetectorVisualState state)
    {
        _appearance.SetData(uid, MetalDetectorVisuals.State, state);
    }

    private void OnPowerChanged(Entity<MetalDetectorComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered)
        {
            ent.Comp.PowerLostAt = null;
        }
        else
        {
            // The amber emergency lights burn for a few seconds after the APC is gone, then the gate goes dark.
            ent.Comp.PowerLostAt = _timing.CurTime;
            Timer.Spawn(ent.Comp.EmergencyGlowDuration, () => OnEmergencyTimeout(ent.Owner));
        }

        UpdateVisualState(ent.Owner);
    }

    private void OnEmergencyTimeout(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid))
            UpdateVisualState(uid);
    }

    /// <summary>
    /// Security button: switches the gate on and off. The panel must be closed, otherwise the click opens the wires.
    /// </summary>
    private void OnActivate(Entity<MetalDetectorComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        if (TryComp<WiresPanelComponent>(ent.Owner, out var panel) && panel.Open)
            return;

        if (!_accessReader.IsAllowed(args.User, ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("metaldetector-popup-no-access"), ent.Owner, args.User, PopupType.MediumCaution);
            args.Handled = true;
            return;
        }

        ent.Comp.SwitchedOn = !ent.Comp.SwitchedOn;
        _popup.PopupEntity(Loc.GetString(ent.Comp.SwitchedOn
            ? "metaldetector-popup-switched-on"
            : "metaldetector-popup-switched-off"), ent.Owner, args.User, PopupType.Medium);

        UpdateVisualState(ent.Owner);
        args.Handled = true;
    }

    /// <summary>
    /// Idle sprite depends on the switch, the APC and the light wires.
    /// </summary>
    private void UpdateVisualState(EntityUid uid)
    {
        if (!TryComp<MetalDetectorComponent>(uid, out var comp))
            return;

        SetVisualState(uid, GetIdleVisual(uid, comp));
    }

    private MetalDetectorVisualState GetIdleVisual(EntityUid uid, MetalDetectorComponent comp)
    {
        if (!comp.SwitchedOn)
            return MetalDetectorVisualState.Off;

        if (!_power.IsPowered(uid))
        {
            return InEmergency(comp.PowerLostAt, comp)
                ? MetalDetectorVisualState.NoPower
                : MetalDetectorVisualState.Off;
        }

        return MetalDetectorVisualState.Normal;
    }

    private bool InEmergency(TimeSpan? since, MetalDetectorComponent comp)
    {
        return since is { } start && _timing.CurTime - start < comp.EmergencyGlowDuration;
    }

    private void ResetVisualState(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || !HasComp<MetalDetectorComponent>(uid))
            return;

        // Both the alarm and the secret discharge are temporary; the gate idles with its normal sprite.
        UpdateVisualState(uid);
    }

    private bool HasClownId(EntityUid uid)
    {
        return _idCard.TryFindIdCard(uid, out var card)
               && MetaData(card.Owner).EntityPrototype?.ID == ClownIdCardProto.Id;
    }

    /// <summary>
    /// Job-based greeting from the ID card; unimportant jobs get the default clear message.
    /// </summary>
    private string GetGreeting(EntityUid uid, MetalDetectorComponent comp)
    {
        if (TryGetJob(uid, out var job) && JobGreetings.TryGetValue(job, out var keys))
            return RandomPhrase(keys, GetIdName(uid));

        if (HasClownId(uid))
            return Loc.GetString(comp.ClownGoodMessage);

        return Loc.GetString(comp.ClearMessage);
    }

    /// <summary>
    /// Personal remark for the named visitor; returns null when it is someone else or the roll fails.
    /// </summary>
    private string? GetTaunt(EntityUid uid, MetalDetectorComponent comp)
    {
        if (string.IsNullOrEmpty(comp.TauntName) || comp.TauntMessages.Length == 0)
            return null;

        if (!string.Equals(Identity.Name(uid, EntityManager), comp.TauntName, StringComparison.OrdinalIgnoreCase))
            return null;

        if (!_random.Prob(comp.TauntChance))
            return null;

        return RandomPhrase(comp.TauntMessages);
    }

    /// <summary>
    /// Contraband message: captain, NT representative and CentCom have their own sets;
    /// the clown has one; otherwise the default set is used.
    /// </summary>
    private string GetContrabandMessage(EntityUid uid, MetalDetectorComponent comp)
    {
        var name = GetIdName(uid);

        if (TryGetJob(uid, out var job) && JobContraband.TryGetValue(job, out var keys))
            return RandomPhrase(keys, name);

        if (HasClownId(uid))
            return Loc.GetString(comp.ClownBadMessage);

        return RandomPhrase(comp.ContrabandMessages, name);
    }

    private string RandomPhrase(LocId[] keys, string? name = null)
    {
        var key = keys[_random.Next(keys.Length)];
        return name == null
            ? Loc.GetString(key)
            : Loc.GetString(key, ("name", name));
    }

    private bool TryGetJob(EntityUid uid, out string job)
    {
        job = string.Empty;

        if (!_idCard.TryFindIdCard(uid, out var card))
            return false;

        if (card.Comp.JobPrototype is { } prototype && !string.IsNullOrEmpty(prototype.Id))
        {
            job = prototype.Id;
            return true;
        }

        // Preset ID cards (captain, heads, CentCom) do not set JobPrototype, so match by job title.
        var title = card.Comp.LocalizedJobTitle;
        if (string.IsNullOrWhiteSpace(title))
            return false;

        foreach (var id in JobGreetings.Keys)
        {
            if (!_prototypes.TryIndex(id, out var jobProto))
                continue;

            if (!string.Equals(jobProto.LocalizedName, title, StringComparison.OrdinalIgnoreCase))
                continue;

            job = id;
            return true;
        }

        return false;
    }

    private string GetIdName(EntityUid uid)
    {
        if (_idCard.TryFindIdCard(uid, out var card) && !string.IsNullOrWhiteSpace(card.Comp.FullName))
            return card.Comp.FullName!;

        return Identity.Name(uid, EntityManager);
    }

    private bool HasContraband(EntityUid uid, MetalDetectorComponent comp)
    {
        foreach (var slot in comp.Slots)
        {
            if (!_inventory.TryGetSlotEntity(uid, slot, out var item) || item is not { } itemUid)
                continue;

            if (ScanEntity(itemUid, 0, comp))
                return true;
        }

        return ScanEntity(uid, 0, comp);
    }

    /// <summary>
    /// Recursively checks the entity and everything in its containers. Storage implants are skipped.
    /// </summary>
    private bool ScanEntity(EntityUid uid, int depth, MetalDetectorComponent comp)
    {
        if (depth > comp.MaxContainerDepth)
            return false;

        var prototypeId = MetaData(uid).EntityPrototype?.ID;
        if (prototypeId == StorageImplantProto.Id)
            return false;

        if (HasComp<ContrabandComponent>(uid))
            return true;

        if (prototypeId != null && comp.Contraband.Contains(prototypeId))
            return true;

        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in manager.Containers.Values)
        {
            // Skip storage implants and other implants.
            if (container.ID == MetalDetectorComponent.ImplantContainerId)
                continue;

            foreach (var contained in container.ContainedEntities)
            {
                if (ScanEntity(contained, depth + 1, comp))
                    return true;
            }
        }

        return false;
    }
}
