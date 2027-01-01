// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Photocopier;

namespace Content.Server.SS220.Photocopier;

/// <summary>
/// Server-only runtime state of a photocopier with an active job, burn animation or print audio.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class ActivePhotocopierComponent : Component
{
    [ViewVariables(VVAccess.ReadOnly)]
    public readonly List<PrintableDocumentData> DocumentsToCopy = [];

    [ViewVariables(VVAccess.ReadOnly)]
    public EntityUid? PrintAudioStream;

    [ViewVariables(VVAccess.ReadOnly)]
    public PhotocopierState State = PhotocopierState.Idle;

    [ViewVariables(VVAccess.ReadOnly)]
    public float PrintingTimeRemaining;

    [ViewVariables(VVAccess.ReadOnly)]
    public int CopiesQueued;

    [ViewVariables(VVAccess.ReadOnly)]
    public int CurrentDocumentIndex;

    [ViewVariables(VVAccess.ReadOnly)]
    public int CurrentDocumentCopyIndex;

    [ViewVariables(VVAccess.ReadOnly)]
    public bool IsCopyingPhysicalButt;

    /// <summary>The species whose physical scan is currently being printed.</summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public string? ButtSpecies;

    [ViewVariables(VVAccess.ReadOnly)]
    public float? ManualButtBurnAnimationRemainingTime;
}
