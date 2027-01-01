// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.Sponsors;

/// <summary>
/// Lazily spawns a client-only preview entity and deletes it when removed from the UI tree.
/// </summary>
public sealed class SponsorEntityPreview : SpriteView
{
    private EntProtoId? _prototype;
    private EntityUid? _item;

    public void SetPrototype(EntProtoId prototype)
    {
        if (_prototype == prototype)
            return;

        ClearPreview();
        _prototype = prototype;
        InvalidateMeasure();
    }

    public EntityUid? EnsureItem()
    {
        if (_item is { } item && EntMan.EntityExists(item))
            return item;

        if (_prototype is not { } prototype)
            return null;

        var uid = EntMan.SpawnEntity(prototype, MapCoordinates.Nullspace);
        _item = uid;
        SetEntity(uid);
        return uid;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        ClearPreview();
    }

    private void ClearPreview()
    {
        SetEntity(null);
        EntMan.TryQueueDeleteEntity(_item);
        _item = null;
    }
}
