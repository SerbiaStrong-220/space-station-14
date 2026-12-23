// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Lathe;

namespace Content.Server.Lathe.Components;

public sealed partial class LatheProducingComponent
{
    /// <summary>
    /// Keeps the in-flight reservation alive after the last item removes its batch from the queue.
    /// </summary>
    public LatheRecipeBatch? CurrentBatch;

    public bool ProductionPaused;
}
