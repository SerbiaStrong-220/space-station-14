// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.SS220.Weapons.FreezeGun.UI;
using Content.Shared.SS220.Weapons.FreezeGun;

namespace Content.Client.SS220.Weapons.FreezeGun;

public sealed partial class FreezeGunSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FreezeGunComponent, AfterAutoHandleStateEvent>(OnAfterState);
    }

    private void OnAfterState(Entity<FreezeGunComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_ui.TryGetOpenUi<FreezeGunBoundUserInterface>(ent.Owner, FreezeGunUiKey.Key, out var ui))
            ui.Reload();
    }
}
