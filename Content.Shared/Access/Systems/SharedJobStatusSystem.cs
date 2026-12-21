using Content.Shared.Access.Components;
using Content.Shared.Hands;
using Content.Shared.Inventory.Events;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.SS220.Access;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared.Access.Systems;

public abstract class SharedJobStatusSystem : EntitySystem
{
    [Dependency] private readonly AccessReaderSystem _accessReader = default!;
    [Dependency] private readonly SharedIdCardSystem _idCards = default!; //SS220-floppa-ss13-items
    [Dependency] private readonly IPrototypeManager _prototype = default!;

    private static readonly ProtoId<JobIconPrototype> JobIconForNoId = "JobIconNoId";

    private static readonly ProtoId<JobIconPrototype> JobIconForBorg = "JobIconBorg"; // SS220 Add borg icon

    public override void Initialize()
    {
        base.Initialize();

        // if the mob picks up, drops or (un)equips a pda or Id card then update their crew status
        SubscribeLocalEvent<JobStatusComponent, DidEquipEvent>((uid, comp, _) => UpdateStatus((uid, comp)));
        SubscribeLocalEvent<JobStatusComponent, DidEquipHandEvent>((uid, comp, _) => UpdateStatus((uid, comp)));
        SubscribeLocalEvent<JobStatusComponent, DidUnequipEvent>((uid, comp, _) => UpdateStatus((uid, comp)));
        SubscribeLocalEvent<JobStatusComponent, DidUnequipHandEvent>((uid, comp, _) => UpdateStatus((uid, comp)));

        //SS220-floppa-ss13-items begin
        SubscribeLocalEvent<WalletIdComponent, EntInsertedIntoContainerMessage>(OnWalletCardInserted);
        SubscribeLocalEvent<WalletIdComponent, EntRemovedFromContainerMessage>(OnWalletCardRemoved);
        //SS220-floppa-ss13-items end
    }

    //SS220-floppa-ss13-items begin
    private void OnWalletCardInserted(Entity<WalletIdComponent> wallet, ref EntInsertedIntoContainerMessage args)
    {
        UpdateWalletHolder(wallet, args.Entity);
    }

    private void OnWalletCardRemoved(Entity<WalletIdComponent> wallet, ref EntRemovedFromContainerMessage args)
    {
        UpdateWalletHolder(wallet, args.Entity);
    }

    private void UpdateWalletHolder(EntityUid wallet, EntityUid card)
    {
        if (HasComp<IdCardComponent>(card))
            UpdateStatus(Transform(wallet).ParentUid);
    }
    //SS220-floppa-ss13-items end

    /// <summary>
    /// Updates this mob's job and crew status depending on their currently equipped or held pda or Id card.
    /// </summary>
    public void UpdateStatus(Entity<JobStatusComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        var iconId = JobIconForNoId;

        if (_accessReader.FindAccessItemsInventory(ent.Owner, out var items))
        {
            foreach (var item in items)
            {
                //SS220-floppa-ss13-items begin
                if (!_idCards.TryGetIdCard(item, out var card))
                    continue;

                iconId = card.Comp.JobIcon;
                break;
                //SS220-floppa-ss13-items end
            }
        }

        // SS220 Add borg icon for hud begin
        if (HasComp<BorgChassisComponent>(ent) && iconId == JobIconForNoId)
        {
            iconId = JobIconForBorg;

            if (TryComp<BorgSwitchableTypeComponent>(ent, out var switchable) &&
                switchable.SelectedBorgType is { } borgType &&
                _prototype.TryIndex(borgType, out BorgTypePrototype? borgTypeProto) &&
                borgTypeProto.Icon is { } borgIcon)
            {
                iconId = borgIcon;
            }
        }
        // SS220 Add borg icon for hud end

        ent.Comp.JobStatusIcon = iconId;
        ent.Comp.IsCrew = _prototype.Index(iconId).IsCrewJob;
        Dirty(ent);
    }
}
