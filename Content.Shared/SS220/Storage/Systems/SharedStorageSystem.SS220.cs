// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Storage.Events;

namespace Content.Shared.Storage.EntitySystems;

public abstract partial class SharedStorageSystem
{
    private bool TryInsertAttempt(EntityUid storage, EntityUid item)
    {
        var attempt = new StorageInsertAttemptEvent(item);
        RaiseLocalEvent(storage, ref attempt);
        return !attempt.Cancelled;
    }

    /// <summary>
    /// Replaces the grid of empty storage and rebuilds its occupied-cell mask and UI.
    /// Refuses occupied containers so existing items cannot end up outside the new grid.
    /// </summary>
    public bool TrySetGrid(Entity<StorageComponent?> ent, List<Box2i> grid)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false) || ent.Comp.Container.ContainedEntities.Count != 0)
            return false;

        ent.Comp.Grid = new List<Box2i>(grid);
        UpdateOccupied((ent.Owner, ent.Comp));
        UpdateAppearance((ent.Owner, ent.Comp, null));
        UpdateUI((ent.Owner, ent.Comp));
        return true;
    }
}
