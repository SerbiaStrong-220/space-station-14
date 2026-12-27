using Content.Shared.Access.Systems;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Overlays;
using Content.Shared.Security.Components;
using Content.Shared.SS220.CriminalRecords;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.Prototypes;

namespace Content.Client.Overlays;

public sealed partial class ShowCriminalRecordIconsSystem : EquipmentHudSystem<ShowCriminalRecordIconsComponent> //SS220-floppa-ss13-items
{
    //SS220-floppa-ss13-items begin
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedIdCardSystem _idCards = default!;
    //SS220-floppa-ss13-items end

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<IdentityComponent, GetStatusIconsEvent>(OnGetStatusIconsEvent); // 220 secincons fix
    }

    private void OnGetStatusIconsEvent(EntityUid uid, IdentityComponent _, ref GetStatusIconsEvent ev) // 220 secincons fix
    {
        if (!IsActive)
            return;

        //SS220 Criminal-Records begin

        // WizDen code, no longer needed
        // if (_prototype.TryIndex<StatusIconPrototype>(component.StatusIcon.Id, out var iconPrototype))
        //     ev.StatusIcons.Add(iconPrototype);

        //SS220-floppa-ss13-items begin
        var securityRecordType = _idCards.TryFindIdCard(uid, out var card)
            ? card.Comp.CurrentSecurityRecord?.RecordType
            : null;
        //SS220-floppa-ss13-items end

        if (securityRecordType != null)
        {
            if (_prototype.TryIndex<CriminalStatusPrototype>(securityRecordType, out var criminalStatus))
            {
                if (criminalStatus.StatusIcon.HasValue)
                {
                    if (_prototype.TryIndex(criminalStatus.StatusIcon, out var secIcon))
                        ev.StatusIcons.Add(secIcon);
                    else
                        Log.Error($"Invalid security status icon prototype: {secIcon}");
                }
            }
            else
            {
                Log.Error($"Invalid security status prototype: {criminalStatus}");
            }
        }
        //SS220 Criminal-Records end
    }
}
