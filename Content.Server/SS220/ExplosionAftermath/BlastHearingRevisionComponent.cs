// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.ExplosionAftermath;

/// <summary>
/// Tracks hearing interruptions so pending TTS cannot outlive the listener's loss of hearing.
/// Retained after the status effect expires; only used on the server.
/// </summary>
[RegisterComponent]
public sealed partial class BlastHearingRevisionComponent : Component
{
    public uint Revision;
}
