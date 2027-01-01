// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.FixedPoint;
using Content.Shared.Tools;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server.SS220.Shower;

/// <summary>
///     Sprays its tank onto everything standing on its tile while running, as a touch reaction.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(ShowerSystem))]
public sealed partial class ShowerComponent : Component
{
    [DataField]
    public string Solution = "shower";

    /// <summary>
    ///     Taken from the tank by one spray. Everyone under the shower gets all of it.
    /// </summary>
    [DataField]
    public FixedPoint2 SprayAmount = 5;

    [DataField]
    public TimeSpan SprayInterval = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextSpray;

    [DataField]
    public bool Spraying;

    [DataField]
    public ShowerTemperature Temperature = ShowerTemperature.Normal;

    /// <summary>
    ///     Temperature of the sprayed liquid for each valve position, in kelvins.
    /// </summary>
    [DataField]
    public Dictionary<ShowerTemperature, float> Temperatures = new()
    {
        [ShowerTemperature.Normal] = 310.15f,
        [ShowerTemperature.Freezing] = 100f,
        [ShowerTemperature.Boiling] = 400f,
    };

    /// <summary>
    ///     Share of the temperature difference between the spray and a body the body takes per spray.
    /// </summary>
    [DataField]
    public float HeatTransfer = 0.1f;

    [DataField]
    public ProtoId<ToolQualityPrototype> TemperatureTool = "Screwing";

    [DataField]
    public TimeSpan TemperatureToolDelay = TimeSpan.FromSeconds(5);

    [DataField]
    public SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/SS220/Machines/Shower/shower_start.ogg");

    [DataField]
    public SoundSpecifier StopSound = new SoundPathSpecifier("/Audio/SS220/Machines/Shower/shower_end.ogg");
}

public enum ShowerTemperature : byte
{
    Normal,
    Freezing,
    Boiling,
}
