// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.MetalDetector;

/// <summary>Operating mode of the gate.</summary>
public enum MetalDetectorMode : byte
{
    /// <summary>Standard mode: reacts to contraband.</summary>
    Standard,

    /// <summary>Secret mode after an EMAG: lets contraband through and electrocutes clean visitors.</summary>
    Secret,
}

/// <summary>
/// Metal detector gate. A non-hard sensor fixture covers the passage, so everyone who walks through is scanned;
/// contraband is reported with an alarm, clean visitors get a phrase, and secret mode electrocutes them instead.
/// The gate can be switched off with a security button and loses its lights when the APC stops supplying power.
/// </summary>
[RegisterComponent]
public sealed partial class MetalDetectorComponent : Component
{
    /// <summary>Identifier of the non-hard sensor fixture that covers the passage.</summary>
    public const string SensorFixtureId = "metaldetector-sensor";

    // Scanning.
    /// <summary>Maximum recursion depth when scanning containers.</summary>
    [DataField] public int MaxContainerDepth = 8;

    /// <summary>Radius of the non-hard sensor fixture that covers the passage.</summary>
    [DataField] public float SensorRadius = 0.3f;

    // Timings.
    /// <summary>Delay between alarm and electrocution activations, in seconds.</summary>
    [DataField] public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    /// <summary>How long the temporary reaction sprite (alarm or discharge) stays.</summary>
    [DataField] public TimeSpan ReactionDuration = TimeSpan.FromSeconds(4);

    /// <summary>How long the amber emergency lights burn before the gate goes dark.</summary>
    [DataField] public TimeSpan EmergencyGlowDuration = TimeSpan.FromSeconds(5);

    /// <summary>How often the "no access" popup may repeat, in seconds.</summary>
    [DataField] public TimeSpan NoAccessPopupCooldown = TimeSpan.FromSeconds(2);

    // Sounds.
    /// <summary>Siren sound played when contraband is detected.</summary>
    [DataField] public SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");

    /// <summary>Click of the security on/off switch.</summary>
    [DataField] public SoundSpecifier SwitchSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    /// <summary>Electrocution sound.</summary>
    [DataField] public SoundSpecifier ShockSound = new SoundCollectionSpecifier("sparks");

    // Messages.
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

    /// <summary>Popup shown when contraband is detected.</summary>
    [DataField] public LocId ContrabandPopup = "metaldetector-popup-contraband";

    /// <summary>Popup shown on electrocution.</summary>
    [DataField] public LocId ShockPopup = "metaldetector-popup-shock";

    /// <summary>Secret mode messages played before the electrocution; one is picked at random.</summary>
    [DataField]
    public LocId[] SecretMessages =
    {
        "metaldetector-announce-goodboy-1",
        "metaldetector-announce-goodboy-2",
        "metaldetector-announce-goodboy-3",
        "metaldetector-announce-goodboy-4",
    };

    /// <summary>The named visitor gets personal remarks instead of the usual greeting.</summary>
    [DataField] public string? TauntName;

    /// <summary>Personal remarks for the named visitor; one is picked at random.</summary>
    [DataField] public LocId[] TauntMessages = [];

    /// <summary>Chance of any rare line: heads of staff, the clown and the named visitor.</summary>
    [DataField] public float SpecialPhraseChance = 0.05f;

    /// <summary>Popup shown to someone without security access.</summary>
    [DataField] public LocId NoAccessPopup = "metaldetector-popup-no-access";

    /// <summary>Popup shown when the gate is switched on.</summary>
    [DataField] public LocId SwitchedOnPopup = "metaldetector-popup-switched-on";

    /// <summary>Popup shown when the gate is switched off.</summary>
    [DataField] public LocId SwitchedOffPopup = "metaldetector-popup-switched-off";

    /// <summary>Examine line while the gate is switched off.</summary>
    [DataField] public LocId ExamineOff = "metaldetector-examine-off";

    /// <summary>Examine line while the gate has no power.</summary>
    [DataField] public LocId ExamineNoPower = "metaldetector-examine-nopower";

    // Secret mode.
    /// <summary>Electrocution damage in secret mode.</summary>
    [DataField] public int ShockDamage = 25;

    /// <summary>Stun duration of the electrocution, in seconds.</summary>
    [DataField] public TimeSpan ShockDuration = TimeSpan.FromSeconds(2);

    /// <summary>Current coefficient for the electrocution; insulation does not protect the target.</summary>
    [DataField] public float ShockSiemens = 1f;

    /// <summary>Current operating mode.</summary>
    [DataField] public MetalDetectorMode Mode = MetalDetectorMode.Standard;

    /// <summary>Prototypes reported as contraband even though they have no contraband component.</summary>
    [DataField]
    public HashSet<EntProtoId> Contraband = [];

    // Runtime state.
    /// <summary>Whether the gate is switched on with the security button.</summary>
    [ViewVariables] public bool SwitchedOn = true;

    /// <summary>Time the APC power was lost at; null while the gate is powered.</summary>
    [ViewVariables] public TimeSpan? PowerLostAt;

    /// <summary>Time until which the alarm and electrocution do not trigger again.</summary>
    [ViewVariables] public TimeSpan NextReaction;

    /// <summary>Time until which the "no access" popup is not repeated.</summary>
    [ViewVariables] public TimeSpan NextNoAccessPopup;

    /// <summary>Time until which the current reaction sprite must stay; a newer reaction extends it.</summary>
    [ViewVariables] public TimeSpan ReactionEndsAt;

    /// <summary>Visitors currently inside the gate; announcements only play on entry.</summary>
    [ViewVariables] public HashSet<EntityUid> Visitors = [];
}
