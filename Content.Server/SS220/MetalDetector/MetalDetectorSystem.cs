// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Server.Electrocution;
using Content.Server.Chat.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Chat;
using Content.Shared.Contraband;
using Content.Shared.Emag.Systems;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Roles;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.SS220.MetalDetector;

public sealed partial class MetalDetectorSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>Reusable buffer for creatures in range, so no collection is allocated per scan.</summary>
    private HashSet<Entity<MobStateComponent>> _mobsInRange = new();

    /// <summary>Reusable buffer for thrown items; contraband can be thrown through the gate.</summary>
    private HashSet<Entity<ThrownItemComponent>> _thrownInRange = new();

    private static readonly string[] CentcomGreetings =
    {
        "metaldetector-job-centcom-1",
        "metaldetector-job-centcom-2",
        "metaldetector-job-centcom-3",
        "metaldetector-job-centcom-4",
        "metaldetector-job-centcom-5",
    };

    private static readonly string[] CentcomContraband =
    {
        "metaldetector-contraband-centcom-1",
        "metaldetector-contraband-centcom-2",
        "metaldetector-contraband-centcom-3",
        "metaldetector-contraband-centcom-4",
        "metaldetector-contraband-centcom-5",
    };

    private static readonly Dictionary<string, string[]> JobGreetings = new()
    {
        ["Captain"] = new[] { "metaldetector-job-captain" },
        ["HeadOfPersonnel"] = new[] { "metaldetector-job-hop" },
        ["ChiefEngineer"] = new[] { "metaldetector-job-ce" },
        ["ChiefMedicalOfficer"] = new[] { "metaldetector-job-cmo" },
        ["ResearchDirector"] = new[] { "metaldetector-job-rd" },
        ["HeadOfSecurity"] = new[] { "metaldetector-job-hos" },
        ["Quartermaster"] = new[] { "metaldetector-job-qm" },
        ["NanoTrasenRepresentative"] = new[] { "metaldetector-job-ntrep" },
        ["CentralCommandOfficial"] = CentcomGreetings,
        ["CentcomFieldOfficer"] = CentcomGreetings,
    };

    private static readonly Dictionary<string, string[]> JobContraband = new()
    {
        ["Captain"] = new[]
        {
            "metaldetector-contraband-captain-1",
            "metaldetector-contraband-captain-2",
            "metaldetector-contraband-captain-3",
        },
        ["NanoTrasenRepresentative"] = new[]
        {
            "metaldetector-contraband-ntrep-1",
            "metaldetector-contraband-ntrep-2",
            "metaldetector-contraband-ntrep-3",
        },
        ["CentralCommandOfficial"] = CentcomContraband,
        ["CentcomFieldOfficer"] = CentcomContraband,
    };

    private static readonly HashSet<string> ContrabandIds = new(StringComparer.OrdinalIgnoreCase)
    {
        // Contraband
        "OrigamiBook", "ClothingEyesHudSyndicate", "ClothingEyesHudSyndicateAgent",
        "ClothingMaskGasVoiceChameleon", "ClothingHeadHelmetSyndicate",
        "ClothingOuterVestWeb", "ClothingOuterVestWebElite", "ClothingOuterArmorElectricity",
        "ClothingShoesBootsMagSyndie", "HypoDart", "ChemicalSynthesisKit", "Stimpack",
        "CyberPen", "EncryptionKeyBinarySyndicate", "NukeDiskFake", "StealthBox",
        "SyndieTrickyBomb", "PenSignaller", "CameraBug", "WhiteholeGrenade",
        "SlipocalypseClusterSoap", "RadioImplanter", "GatfruitSeeds", "FloraGatfruit",
        "TrashBananaPeelExplosiveUnarmed", "TrashBananaPeelExplosive", "HotPotato",
        "WetFloorSignMineExplosive", "MonkeyCubeBox", "SyndicateMicrowave",
        "ClothingOuterArmorCult", "ThiefBeacon", "Lockpick", "ClothingMaskGasSyndicate",
        "ThermalVisorChameleon", "ClothingShoesChameleonNoSlips", "ClothingSilentShoes",
        "WeaponTurretPeashooterSyndi",

        // Enemy equipment (S)
        "EnergyDagger", "EnergySword", "EnergySwordDouble", "WeaponMiniEnergyCrossbow",
        "WeaponTurretSyndicateDisposable", "ClothingHandsGlovesNorthStar",
        "PenExplodingBox", "MobGrenadePenguin", "ElectricalDisruptionKit",
        "ClothingOuterHardsuitSyndie", "ClothingOuterHardsuitSyndieElite",
        "ClothingOuterHardsuitJuggernaut", "StimpackDQ", "Hypopen", "AgentIDCard",
        "EncryptionKeySyndie", "ChameleonProjector", "RadioJammer",
        "BorgModuleMartyr", "BorgModuleEsword", "BorgModuleSyndicateWeapon",
        "PinpointerSyndicateNuclear", "AccessBreaker", "Emag", "PowerSink",
        "UplinkImplanter", "FreedomImplanter", "DnaScramblerImplanter",
        "FakeMindShieldImplanter", "MindSlaveImplanter", "EmpImplanter",
        "ThermalVisionImplant", "StorageImplanter", "AdrenalImplant", "DnaCopyImplant",
        "SuicideChemicalImplant", "DABChemicalImplant", "ChemicalImplanter",
        "Telecrystal", "ClockworkShield", "MirrorShield", "WizardTeleportScroll",
        "WizardsGrimoire", "PonderingOrbWizard", "ClothingBeltWand",
        "ClothingOuterWizard", "ClothingHeadHatWizard", "SatchelThief", "EnergyKatana",
        "WeaponSniperMosin", "WeaponPistolViper", "WeaponPistolCobra",
        "WeaponRevolverPython", "ClothingHandsKnuckleDustersSyndicate",
        "BriefcaseSyndieSniperBundleFilled", "BriefcaseWeaponC20Filled",
        "BriefcaseWeaponBulldogFilled", "MobCatSyndy", "HoloparasiteInjector",
        "BibleNecronomicon", "BoxHoloclown",
        "ClothingHeadHelmetSpaceNinja", "ClothingEyesVisorNinja", "ClothingUniformJumpsuitNinja",
        "ClothingOuterSuitSpaceNinja", "ClothingHandsGlovesSpaceNinja",
        "ClothingShoesSpaceNinja", "ClothingBackpackSpaceNinja",
        "EmpGrenade", "GrenadeFlashBang", "SmokeGrenade", "C4", "GrenadeIncendiary",
        "GrenadeShrapnel", "ExGrenade", "SyndieMiniBomb", "ClusterGrenade",
        "HolyHandGrenade", "CaneSheathFilled", "SawAdvanced",
        "Mjollnir", "SingularityHammer", "WeaponWandPolymorphCarp", "WeaponWandLocker",
        "WeaponStaffPolymorphDoor", "AnimationStaff", "TraitorCodePaper",
        "ThrowingKnivesKit", "CombatBakeryKit", "EmptyChemicalImplant",
        "WeaponSniperHristov",
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MetalDetectorComponent, GotEmaggedEvent>(OnGotEmagged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MetalDetectorComponent>();

        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextScan)
                continue;

            comp.NextScan = now + TimeSpan.FromSeconds(comp.ScanInterval);

            // The gate does nothing without power.
            if (!_power.IsPowered(uid))
                continue;

            var own = _transform.GetMapCoordinates(uid);
            var visitors = comp.VisitorsScratch;
            visitors.Clear();

            _mobsInRange.Clear();
            _lookup.GetEntitiesInRange(own, comp.ScanRange, _mobsInRange);

            foreach (var mob in _mobsInRange)
            {
                var other = mob.Owner;

                if (other == uid)
                    continue;

                // Only creatures are scanned; crates, backpacks and dropped EMAGs are ignored.
                if (!HasComp<InventoryComponent>(other) && !HasComp<ContainerManagerComponent>(other))
                    continue;

                // Ghosts are not scanned.
                if (HasComp<GhostComponent>(other))
                    continue;

                // Scan the threshold around the gate, not just the exact tile.
                var delta = _transform.GetWorldPosition(other) - own.Position;
                var radius = comp.DetectionRadius;
                if (delta.LengthSquared() > radius * radius)
                    continue;

                visitors.Add(other);

                // Announcements and shocks only happen on entry so the gate does not repeat them forever.
                if (comp.Visitors.Contains(other))
                    continue;

                var contraband = HasContraband(other, comp);

                // Secret mode: contraband gets the clear message, otherwise the visitor is electrocuted.
                if (comp.Mode == MetalDetectorMode.Secret)
                {
                    if (contraband)
                        Say(uid, Loc.GetString(comp.ClearMessage));
                    else
                        Punish(uid, comp, now, other);

                    continue;
                }

                if (!contraband)
                {
                    Say(uid, GetGreeting(other, comp));
                    continue;
                }

                Alarm(uid, comp, now, GetContrabandMessage(other, comp));
            }

            // Contraband can be thrown through the gate, so flying items are checked too.
            _thrownInRange.Clear();
            _lookup.GetEntitiesInRange(own, comp.ScanRange, _thrownInRange);

            foreach (var thrownEnt in _thrownInRange)
            {
                var item = thrownEnt.Owner;

                if (thrownEnt.Comp.Landed || HasComp<MobStateComponent>(item))
                    continue;

                var itemDelta = _transform.GetWorldPosition(item) - own.Position;
                var radius = comp.DetectionRadius;
                if (itemDelta.LengthSquared() > radius * radius)
                    continue;

                if (ScanEntity(item, 0, comp))
                    Alarm(uid, comp, now, Loc.GetString(comp.ThrownMessage, ("name", Name(item))));
            }

            (comp.Visitors, comp.VisitorsScratch) = (visitors, comp.Visitors);
        }
    }

    private void Say(EntityUid uid, string message)
    {
        _chat.TrySendInGameICMessage(uid, message, InGameICChatType.Speak, true);
    }

    private void Alarm(EntityUid uid, MetalDetectorComponent comp, TimeSpan now, string message)
    {
        if (now < comp.NextAlarm)
            return;

        comp.NextAlarm = now + TimeSpan.FromSeconds(comp.Cooldown);

        _chat.TrySendInGameICMessage(uid, Loc.GetString(message), InGameICChatType.Speak, true);
        _audio.PlayPvs(comp.Beep, uid);
        _popup.PopupEntity(Loc.GetString(comp.ContrabandPopup), uid, PopupType.MediumCaution);

        var alarm = Spawn(comp.AlarmProto.Id, Transform(uid).Coordinates);
        _transform.SetLocalRotation(alarm, Transform(uid).LocalRotation);
        Timer.Spawn(TimeSpan.FromSeconds(comp.AlarmDuration), () => QueueDel(alarm));
    }

    /// <summary>
    /// Secret mode: electrocutes a visitor who looks too clean.
    /// </summary>
    private void Punish(EntityUid uid, MetalDetectorComponent comp, TimeSpan now, EntityUid target)
    {
        if (now < comp.NextAlarm)
            return;

        comp.NextAlarm = now + TimeSpan.FromSeconds(comp.Cooldown);

        // Insulation does not help: the gate shocks regardless of gloves or hardsuit.
        // If the electrocution failed, show no message, flash or sound.
        if (!_electrocution.TryDoElectrocution(target, uid, comp.ShockDamage,
                TimeSpan.FromSeconds(comp.ShockDuration), true, comp.ShockSiemens, ignoreInsulation: true))
            return;

        var message = comp.SecretMessages.Length > 0
            ? comp.SecretMessages[_random.Next(comp.SecretMessages.Length)]
            : comp.ClearMessage;

        Say(uid, Loc.GetString(message));
        _audio.PlayPvs(comp.ShockSound, target);
        _popup.PopupEntity(Loc.GetString(comp.ShockPopup), target, PopupType.MediumCaution);

        var alarm = Spawn(comp.SecretAlarmProto.Id, Transform(uid).Coordinates);
        _transform.SetLocalRotation(alarm, Transform(uid).LocalRotation);
        Timer.Spawn(TimeSpan.FromSeconds(comp.AlarmDuration), () => QueueDel(alarm));
    }

    private void OnGotEmagged(EntityUid uid, MetalDetectorComponent comp, ref GotEmaggedEvent args)
    {
        if (comp.Mode == MetalDetectorMode.Secret)
            return;

        comp.Mode = MetalDetectorMode.Secret;
        args.Handled = true;
    }

    private bool HasClownId(EntityUid uid)
    {
        return _idCard.TryFindIdCard(uid, out var card)
               && MetaData(card.Owner).EntityPrototype?.ID == "ClownIDCard";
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

    private string RandomPhrase(string[] keys, string? name = null)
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
            if (!_prototypes.TryIndex<JobPrototype>(id, out var jobProto) || jobProto == null)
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

        return Name(uid);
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
        if (prototypeId != null && prototypeId.Contains("StorageImplant", StringComparison.OrdinalIgnoreCase))
            return false;

        if (HasComp<ContrabandComponent>(uid))
            return true;

        if (prototypeId != null && (ContrabandIds.Contains(prototypeId)))
            return true;

        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return false;

        foreach (var container in manager.Containers.Values)
        {
            // Skip storage implants and other implants.
            if (container.ID == "implant")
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
