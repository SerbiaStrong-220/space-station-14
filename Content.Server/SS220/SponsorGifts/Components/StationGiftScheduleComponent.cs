// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Prototypes;

namespace Content.Server.SS220.SponsorGifts.Components;

[RegisterComponent]
public sealed partial class StationGiftScheduleComponent : Component
{
    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(20);

    [DataField]
    public int Count = 4;

    [DataField]
    public EntProtoId Prototype = "SponsorStationGift";

    [DataField]
    public TimeSpan NextSpawn;
}
