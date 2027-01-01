// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Weapons.FreezeGun;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Weapons.FreezeGun.UI;

[UsedImplicitly]
public sealed partial class FreezeGunBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private FreezeGunWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<FreezeGunWindow>();
        _window.OnSave += OnSave;
        Reload();
    }

    public void Reload()
    {
        if (EntMan.TryGetComponent(Owner, out FreezeGunComponent? gun))
            _window?.SetDuration((int) gun.FreezeDuration.TotalSeconds);
    }

    private void OnSave(int seconds)
    {
        SendMessage(new FreezeGunSetDurationMessage(seconds));
    }
}
