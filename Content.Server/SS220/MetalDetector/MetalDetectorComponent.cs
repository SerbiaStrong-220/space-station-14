// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.MetalDetector;

public enum MetalDetectorMode : byte
{
    /// <summary>Standard mode: reacts to contraband.</summary>
    Standard,

    /// <summary>Secret mode after an EMAG: lets contraband through and electrocutes clean visitors.</summary>
    Secret,
}

/// <summary>
/// Metal detector gate: if a creature with contraband in any container is inside the frame,
/// it beeps and shows a red alarm sprite.
/// </summary>
[RegisterComponent]
public sealed partial class MetalDetectorComponent : Component
{
    /// <summary>Delay between scans, in seconds.</summary>
    [DataField] public TimeSpan ScanInterval = TimeSpan.FromSeconds(0.25);

    /// <summary>Radius used to look for creatures around the gate.</summary>
    [DataField] public float ScanRange = 1.5f;

    /// <summary>Maximum distance from the gate center for a target to be considered inside.</summary>
    [DataField] public float DetectionRadius = 0.75f;

    /// <summary>Maximum recursion depth when scanning containers.</summary>
    [DataField] public int MaxContainerDepth = 8;

    /// <summary>Delay between alarm and electrocution activations, in seconds.</summary>
    [DataField] public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    /// <summary>How long the alarm sprite stays, in seconds.</summary>
    [DataField] public TimeSpan AlarmDuration = TimeSpan.FromSeconds(4);

    /// <summary>Electrocution damage in secret mode.</summary>
    [DataField] public int ShockDamage = 25;

    /// <summary>Stun duration of the electrocution, in seconds.</summary>
    [DataField] public TimeSpan ShockDuration = TimeSpan.FromSeconds(2);

    /// <summary>Current coefficient for the electrocution; insulation does not protect the target.</summary>
    [DataField] public float ShockSiemens = 1f;

    /// <summary>Electrocution sound.</summary>
    [DataField] public SoundSpecifier ShockSound = new SoundCollectionSpecifier("sparks");

    /// <summary>Popup shown on electrocution.</summary>
    [DataField] public LocId ShockPopup = "metaldetector-popup-shock";

    /// <summary>Alarm sprite prototype.</summary>
    [DataField] public EntProtoId AlarmProto = "KumaroMetalDetectorAlarm";

    /// <summary>Secret mode alarm sprite prototype.</summary>
    [DataField] public EntProtoId SecretAlarmProto = "KumaroMetalDetectorSecretAlarm";

    /// <summary>Siren sound played when contraband is detected.</summary>
    [DataField] public SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");

    /// <summary>Default contraband messages; one is picked at random.</summary>
    [DataField]
    public string[] ContrabandMessages =
    {
        "metaldetector-contraband-1",
        "metaldetector-contraband-2",
        "metaldetector-contraband-3",
        "metaldetector-contraband-4",
    };

    /// <summary>Message when no contraband is found.</summary>
    [DataField] public LocId ClearMessage = "metaldetector-announce-clear";

    /// <summary>Message when contraband is thrown through the gate.</summary>
    [DataField] public LocId ThrownMessage = "metaldetector-thrown";

    /// <summary>Message for a clown with a clean inventory.</summary>
    [DataField] public LocId ClownGoodMessage = "metaldetector-clown-good";

    /// <summary>Message for a clown carrying contraband.</summary>
    [DataField] public LocId ClownBadMessage = "metaldetector-clown-bad";

    /// <summary>Popup shown when contraband is detected.</summary>
    [DataField] public LocId ContrabandPopup = "metaldetector-popup-contraband";

    /// <summary>Secret mode messages played before the electrocution; one is picked at random.</summary>
    [DataField]
    public LocId[] SecretMessages =
    {
        "metaldetector-announce-goodboy-1",
        "metaldetector-announce-goodboy-2",
        "metaldetector-announce-goodboy-3",
        "metaldetector-announce-goodboy-4",
    };

    /// <summary>Current operating mode.</summary>
    [DataField] public MetalDetectorMode Mode = MetalDetectorMode.Standard;

    /// <summary>Inventory slots checked for contraband.</summary>
    [DataField]
    public string[] Slots =
    {
        "head", "mask", "neck", "ears", "eyes", "id", "belt", "suitstorage",
        "back", "outerClothing", "jumpsuit", "gloves", "shoes", "pocket1", "pocket2",
    };

    /// <summary>Time of the next scan.</summary>
    [ViewVariables] public TimeSpan NextScan;

    /// <summary>Time until which the alarm and electrocution do not trigger again.</summary>
    [ViewVariables] public TimeSpan NextAlarm;

    /// <summary>Visitors from the previous scan; announcements only play when they enter.</summary>
    [ViewVariables] public HashSet<EntityUid> Visitors = new();

    /// <summary>Temporary visitor set reused between scans to avoid allocations.</summary>
    [ViewVariables] public HashSet<EntityUid> VisitorsScratch = new();
}
