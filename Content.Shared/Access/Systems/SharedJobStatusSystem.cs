using Content.Shared.Hands;
using Content.Shared.Inventory.Events;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.Access.Systems;

public abstract partial class SharedJobStatusSystem : EntitySystem //SS220-floppa-ss13-items
{
    //SS220-floppa-ss13-items begin
    [Dependency] private SharedIdCardSystem _idCards = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    //SS220-floppa-ss13-items end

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

        SubscribeLocalEvent<JobStatusComponent, DidSwitchHandEvent>((uid, comp, _) => UpdateStatus((uid, comp))); //SS220-floppa-ss13-items
    }

    /// <summary>
    /// Updates this mob's job and crew status depending on their currently equipped or held pda or Id card.
    /// </summary>
    public void UpdateStatus(Entity<JobStatusComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        var iconId = JobIconForNoId;

        //SS220-floppa-ss13-items begin
        // Match IdentitySystem and identity-related records: active hand first, then the ID slot.
        if (_idCards.TryFindIdCard(ent.Owner, out var card))
            iconId = card.Comp.JobIcon;
        //SS220-floppa-ss13-items end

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

        //SS220-floppa-ss13-items begin
        var isCrew = _prototype.Index(iconId).IsCrewJob;
        if (ent.Comp.JobStatusIcon == iconId && ent.Comp.IsCrew == isCrew)
            return;

        ent.Comp.JobStatusIcon = iconId;
        ent.Comp.IsCrew = isCrew;
        //SS220-floppa-ss13-items end
        Dirty(ent);
    }
}
