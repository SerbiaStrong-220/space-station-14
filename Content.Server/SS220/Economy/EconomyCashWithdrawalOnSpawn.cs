// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Clothing;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Economy;

public sealed partial class EconomyBankCardSystem
{
    [Dependency] private InventorySystem _inventorySystem = default!;
    [Dependency] private SharedHandsSystem _handsSystem = default!;
    [Dependency] private SharedStorageSystem _storageSystem = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;

    private static readonly ProtoId<LoadoutGroupPrototype> EconomyGroup = "EconomyLoadout";
    private static readonly ProtoId<LoadoutPrototype> CashLoadout = "SpaceCashWithdrawalOnSpawn";
    private static readonly EntProtoId SpaceCashProto = "SpaceCash";
    private const string BackSlot = "back";
    private const string Pocket1Slot = "pocket1";
    private const string Pocket2Slot = "pocket2";

    private void TryWithdrawOnSpawn(PlayerSpawnCompleteEvent ev, int accountId)
    {
        if (!ev.Profile.Loadouts.TryGetValue(LoadoutSystem.GetJobPrototype(ev.JobId), out var loadout)
            || !loadout.SelectedLoadouts.TryGetValue(EconomyGroup, out var selected)
            || !selected.Exists(item => item.Prototype == CashLoadout)
            || !CashWithdrawal(accountId, out var withdrawnAmount))
        {
            return;
        }

        var user = ev.Mob;
        var itemToSpawn = Spawn(SpaceCashProto, Transform(user).Coordinates);
        _stackSystem.SetCount((itemToSpawn, null), withdrawnAmount);

        if (_inventorySystem.TryGetSlotEntity(user, BackSlot, out var backpack)
            && TryComp<StorageComponent>(backpack, out var storage)
            && _storageSystem.Insert(backpack.Value, itemToSpawn, out _, storageComp: storage, playSound: false))
        {
            return;
        }

        // Try insert into pockets
        if (_inventorySystem.TryGetSlotContainer(user, Pocket1Slot, out var pocket1, out _)
            && _containerSystem.Insert(itemToSpawn, pocket1))
        {
            return;
        }

        if (_inventorySystem.TryGetSlotContainer(user, Pocket2Slot, out var pocket2, out _)
            && _containerSystem.Insert(itemToSpawn, pocket2))
        {
            return;
        }

        // Try insert into hands or drop on the floor
        _handsSystem.PickupOrDrop(user, itemToSpawn, checkActionBlocker: false, animate: false, dropNear: true);
    }
}
