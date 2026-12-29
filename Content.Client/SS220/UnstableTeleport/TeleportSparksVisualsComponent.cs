// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;

namespace Content.Client.SS220.UnstableTeleport;

[RegisterComponent]
public sealed partial class TeleportSparksVisualsComponent : Component
{
    public TimeSpan StartTime;

    public float Duration;

    public readonly List<SparkSegment> Segments = new();
}

public readonly record struct SparkSegment(Vector2 From, Vector2 To, float Start, float End);
