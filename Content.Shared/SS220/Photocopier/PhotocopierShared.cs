// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Fax.Components;
using Content.Shared.SS220.Photocopier.Forms.FormManagerShared;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Photocopier;

[Serializable, NetSerializable]
public enum PhotocopierUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public enum PhotocopierState : byte
{
    Idle,
    Copying,
    Printing
}

/// <summary>
/// Availability of a linked photocopier for printing reports.
/// </summary>
[Serializable, NetSerializable]
public enum PhotocopierReportStatus : byte
{
    Disconnected,
    NoPower,
    Ready,
    Busy,
    OutOfToner,
}

[Serializable, NetSerializable]
public sealed class PhotocopierUiState : BoundUserInterfaceState
{
    public bool IsPaperInserted { get; }
    public int PrintQueueLength { get; }
    public bool IsSlotLocked { get; }
    public HashSet<string> AvailableFormCollections { get; }
    public int TonerAvailable { get; }
    public int TonerCapacity { get; }
    public bool ButtIsOnScanner { get; }
    public int MaxQueueLength { get; }

    public PhotocopierUiState(
        bool isSlotLocked,
        bool isPaperInserted,
        int printQueueLength ,
        HashSet<string> availableFormCollections,
        int tonerAvailable,
        int tonerCapacity,
        bool buttIsOnScanner,
        int maxQueueLength)
    {
        IsSlotLocked = isSlotLocked;
        IsPaperInserted = isPaperInserted;
        PrintQueueLength = printQueueLength;
        AvailableFormCollections = availableFormCollections;
        TonerAvailable = tonerAvailable;
        TonerCapacity = tonerCapacity;
        ButtIsOnScanner = buttIsOnScanner;
        MaxQueueLength = maxQueueLength;
    }
}

[Serializable, NetSerializable]
public sealed class PhotocopierPrintMessage : BoundUserInterfaceMessage
{
    public int Amount { get; }
    public FormDescriptor Descriptor { get; }

    public PhotocopierPrintMessage(int amount, FormDescriptor descriptor)
    {
        Amount = amount;
        Descriptor = descriptor;
    }
}

[Serializable, NetSerializable]
public sealed class PhotocopierCopyMessage : BoundUserInterfaceMessage
{
    public int Amount { get; }

    public PhotocopierCopyMessage(int amount)
    {
        Amount = amount;
    }
}

[Serializable, NetSerializable]
public sealed class PhotocopierStopMessage : BoundUserInterfaceMessage
{
}

public interface IPhotocopiedComponentData
{
    public void RestoreFromData(EntityUid uid, Component someComponent);

    public bool NeedToEnsure => false;
}

public interface IPhotocopyableComponent
{
    public IPhotocopiedComponentData GetPhotocopiedData();
}

[Serializable, NetSerializable]
public sealed class PhotocopyableMetaData
{
    public string? EntityName;
    public string? EntityDescription;
    public string? PrototypeId;
}

[Serializable, NetSerializable]
public enum BurnButtWireKey : byte
{
    StatusKey,
}

[Serializable, NetSerializable]
public enum SusFormsWireKey : byte
{
    StatusKey,
}

[DataDefinition]
public sealed partial class PhotocopyableFaxPrintout : FaxPrintout
{
    [DataField("dataToCopy")]
    public Dictionary<Type, IPhotocopiedComponentData>? DataToCopy { get; private set; }

    [DataField("metaData")]
    public PhotocopyableMetaData? MetaData { get; private set; }

    public PhotocopyableFaxPrintout(Dictionary<Type, IPhotocopiedComponentData>? dataToCopy, PhotocopyableMetaData? metaData) : base(string.Empty, string.Empty)
    {
        DataToCopy = dataToCopy;
        MetaData = metaData;
    }
}
