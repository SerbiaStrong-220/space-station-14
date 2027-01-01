// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.LiquidSplatters;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class LiquidSplattersComponent : Component
{
    /// <summary>
    ///     Share of <see cref="MaxVolume"/> filled with splatters, 0-1. Zero means the item is clean.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Intensity = .0f;

    [DataField, AutoNetworkedField]
    public Color Color = new(.65f, 0f, 0f);

    [DataField, AutoNetworkedField]
    public float ColorDarkness = .3f;

    [DataField]
    public string ContainerName = "splatters";

    [DataField]
    public FixedPoint2 MaxVolume = 20;
}
