// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;
using Robust.Shared.Localization;

namespace Content.Server.SS220.MetalDetector;

[RegisterComponent]
public sealed partial class MetalDetectorComponent : Component
{
    public const string SensorFixtureId = "metaldetector-sensor";

    [DataField]
    public int MaxContainerDepth = 8;

    [DataField]
    public float MaxVisitorDistance = 1.5f;

    [DataField]
    public TimeSpan FeedbackCooldown = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan ReactionDuration = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan EmergencyGlowDuration = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan NoAccessPopupCooldown = TimeSpan.FromSeconds(2);

    [DataField]
    public SoundSpecifier Beep = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");

    [DataField]
    public SoundSpecifier SwitchSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    [DataField]
    public LocId NoAccessPopup = "metaldetector-popup-no-access";

    [DataField]
    public LocId SwitchedOnPopup = "metaldetector-popup-switched-on";

    [DataField]
    public LocId SwitchedOffPopup = "metaldetector-popup-switched-off";

    [DataField]
    public LocId ExamineOff = "metaldetector-examine-off";

    [DataField]
    public LocId ExamineNoPower = "metaldetector-examine-nopower";

    [DataField]
    public TimeSpan EmagDuration = TimeSpan.FromMinutes(1);

    [ViewVariables]
    public bool SwitchedOn = true;

    [ViewVariables]
    public float PoweredLoad;

    [ViewVariables]
    public TimeSpan? DisabledUntil;

    [ViewVariables]
    public TimeSpan? PowerLostAt;

    [ViewVariables]
    public TimeSpan NextFeedback;

    [ViewVariables]
    public TimeSpan NextNoAccessPopup;

    [ViewVariables]
    public TimeSpan ReactionEndsAt;

    [ViewVariables]
    public HashSet<EntityUid> Visitors = [];

    [ViewVariables]
    public HashSet<EntityUid> ThrownItems = [];
}
