// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Storage.Events;

namespace Content.Shared.Storage.EntitySystems;

public abstract partial class SharedStorageSystem
{
    /// <summary>
    /// Shares the insertion veto between CanInsert and Insert so direct stack merging cannot bypass
    /// restrictions implemented by extract-only storage. Raising it does not reserve space or move the item.
    /// </summary>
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
    /// <param name="ent">Empty ordinary storage; resolves its component if omitted.</param>
    /// <param name="grid">Allowed cells represented by inclusive boxes. Copied, not retained by reference.</param>
    /// <returns>False if storage is missing or contains items; true after grid, masks, appearance and UI update.</returns>
    /// <remarks>Does not raise insertion events or change any single-use lifetime flags.</remarks>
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
