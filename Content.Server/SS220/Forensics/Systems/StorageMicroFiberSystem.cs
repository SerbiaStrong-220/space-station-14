// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Forensics;
using Content.Server.SS220.Forensics.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.SS220.Forensics;
using Robust.Shared.Containers;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Records individual material profiles transferred from clothing and storage onto contained items.
/// </summary>
public sealed partial class StorageMicroFiberSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MicroFiberCapsuleSystem _capsules = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StorageMicroFiberComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<StorageMicroFiberComponent, EntInsertedIntoContainerMessage>(OnEntInserted);
        SubscribeLocalEvent<InventoryComponent, DidEquipEvent>(OnInventoryEquipped);
    }

    private void OnMapInit(Entity<StorageMicroFiberComponent> ent, ref MapInitEvent args)
    {
        _capsules.EnsureSourceCode(ref ent.Comp.Code);
    }

    /// <summary>
    /// Obtains an item's permanent material identity and a snapshot of its appearance and display name.
    /// </summary>
    public bool TryGetTrace(Entity<StorageMicroFiberComponent?> ent, out StorageMicroFiberTrace trace)
    {
        trace = default;
        if (TerminatingOrDeleted(ent))
            return false;

        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (TryComp<GloveMicroFiberComponent>(ent, out var gloves) && !gloves.Enabled)
            return false;

        var (name, prototype) = _capsules.GetSourceAppearance(ent.Owner);
        var code = _capsules.EnsureSourceCode(ref ent.Comp.Code);
        trace = new StorageMicroFiberTrace(code, prototype, name);
        return true;
    }

    private void OnEntInserted(Entity<StorageMicroFiberComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        // Physical items can occupy dedicated slots too, such as a sabre in a sheath.
        if (!HasComp<ItemComponent>(args.Entity))
            return;

        if (!TryGetTrace((ent.Owner, ent.Comp), out var trace))
            return;

        DepositTrace(args.Entity, trace);
    }

    private void OnInventoryEquipped(Entity<InventoryComponent> ent, ref DidEquipEvent args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (TerminatingOrDeleted(args.Equipment))
            return;

        // Pocket containers belong to the wearer, but their material identity belongs to the worn uniform.
        if ((args.SlotFlags & SlotFlags.POCKET) != 0)
        {
            DepositWornUniformTraces(ent, args.Equipment);
            return;
        }

        if ((args.SlotFlags & SlotFlags.INNERCLOTHING) == 0)
            return;

        if (!TryGetTrace(args.Equipment, out var trace))
            return;

        // Equipping a different uniform also brings it into contact with existing pocket contents.
        var pockets = _inventory.GetSlotEnumerator((ent.Owner, ent.Comp), SlotFlags.POCKET);
        while (pockets.NextItem(out var item))
        {
            DepositTrace(item, trace);
        }
    }

    private void DepositWornUniformTraces(Entity<InventoryComponent> wearer, EntityUid item)
    {
        var uniforms = _inventory.GetSlotEnumerator((wearer.Owner, wearer.Comp), SlotFlags.INNERCLOTHING);
        while (uniforms.NextItem(out var uniform))
        {
            if (!TryGetTrace(uniform, out var trace))
                continue;

            DepositTrace(item, trace);
        }
    }

    private void DepositTrace(EntityUid target, StorageMicroFiberTrace trace)
    {
        if (TerminatingOrDeleted(target))
            return;

        var forensics = EnsureComp<ForensicsComponent>(target);
        AddTrace((target, forensics), trace);
    }

    /// <summary>
    /// Stores the latest deposited appearance for each source code without duplicating a renamed item.
    /// </summary>
    public void AddTrace(Entity<ForensicsComponent?> ent, StorageMicroFiberTrace trace)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        var traces = ent.Comp.StorageMicroFibers;
        // Keeping an identical snapshot also makes copying evidence onto itself safe to enumerate.
        if (traces.Contains(trace))
            return;

        foreach (var existing in traces)
        {
            if (StringComparer.Ordinal.Equals(existing.Code, trace.Code))
                traces.Remove(existing);
        }

        traces.Add(trace);
    }
}
