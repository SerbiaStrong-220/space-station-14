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
    /// <summary>
    /// Identifier of the non-hard sensor fixture that covers the passage.
    /// </summary>
    public const string SensorFixtureId = "metaldetector-sensor";

    /// <summary>
    /// Container that holds body implants; the gate does not look inside it.
    /// </summary>
    public const string ImplantContainerId = "implant";

    /// <summary>Maximum recursion depth when scanning containers.</summary>
    [DataField] public int MaxContainerDepth = 8;

    /// <summary>Radius of the non-hard sensor fixture that covers the passage.</summary>
    [DataField] public float SensorRadius = 0.3f;

    /// <summary>Delay between alarm and electrocution activations, in seconds.</summary>
    [DataField] public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    /// <summary>How long the alarm sprite stays, in seconds.</summary>
    [DataField] public TimeSpan AlarmDuration = TimeSpan.FromSeconds(4);

    /// <summary>How long the amber emergency lights burn before the gate goes dark.</summary>
    [DataField] public TimeSpan EmergencyGlowDuration = TimeSpan.FromSeconds(5);

    /// <summary>Whether the gate is switched on with the security button.</summary>
    [ViewVariables] public bool SwitchedOn = true;

    /// <summary>Time the APC power was lost at; null while the gate is powered.</summary>
    [ViewVariables] public TimeSpan? PowerLostAt;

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

    /// <summary>Siren sound played when contraband is detected.</summary>
    [DataField] public SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");

    /// <summary>Click of the security on/off switch.</summary>
    [DataField] public SoundSpecifier SwitchSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    /// <summary>Default contraband messages; one is picked at random.</summary>
    [DataField]
    public LocId[] ContrabandMessages =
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

    /// <summary>The named visitor gets personal remarks instead of the usual greeting.</summary>
    [DataField] public string? TauntName;

    /// <summary>Chance of any rare line: heads of staff, the clown and the named visitor.</summary>
    [DataField] public float SpecialPhraseChance = 0.05f;

    /// <summary>Personal remarks for the named visitor; one is picked at random.</summary>
    [DataField] public LocId[] TauntMessages = [];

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

    /// <summary>
    /// Prototypes reported as contraband even though they have no contraband component.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> Contraband = [];

    /// <summary>How often the "no access" popup may repeat, in seconds.</summary>
    [DataField] public TimeSpan NoAccessPopupCooldown = TimeSpan.FromSeconds(2);

    /// <summary>Time until which the alarm and electrocution do not trigger again.</summary>
    [ViewVariables] public TimeSpan NextAlarm;

    /// <summary>Time until which the "no access" popup is not repeated.</summary>
    [ViewVariables] public TimeSpan NextNoAccessPopup;

    /// <summary>Visitors currently inside the gate; announcements only play on entry.</summary>
    [ViewVariables] public HashSet<EntityUid> Visitors = [];
}
