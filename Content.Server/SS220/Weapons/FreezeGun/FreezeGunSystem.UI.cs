// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.Weapons.FreezeGun;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Weapons.FreezeGun;

public sealed partial class FreezeGunSystem
{
    private void InitializeUi()
    {
        SubscribeLocalEvent<FreezeGunComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs);
        SubscribeLocalEvent<FreezeGunComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<FreezeGunComponent, BoundUserInterfaceCheckRangeEvent>(OnUiCheck);
        SubscribeLocalEvent<FreezeGunComponent, FreezeGunSetDurationMessage>(OnSetDuration);
    }

    private bool CanConfigure(Entity<FreezeGunComponent> gun, EntityUid user)
    {
        return !TerminatingOrDeleted(user)
            && !TerminatingOrDeleted(gun)
            && _hands.GetActiveItem(user) == gun.Owner
            && _blocker.CanInteract(user, gun)
            && _knowledge.CanUse(gun.Owner, user);
    }

    private void OnUiCheck(Entity<FreezeGunComponent> gun, ref BoundUserInterfaceCheckRangeEvent args)
    {
        if (!args.UiKey.Equals(FreezeGunUiKey.Key))
            return;

        if (!CanConfigure(gun, args.Actor))
            args.Result = BoundUserInterfaceRangeResult.Fail;
    }

    private void OnGetVerbs(Entity<FreezeGunComponent> gun, ref GetVerbsEvent<ActivationVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanConfigure(gun, user))
            return;

        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("ui-verb-toggle-open"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/settings.svg.192dpi.png")),
            Act = () => ToggleUi(gun, user)
        });
    }

    private void ToggleUi(Entity<FreezeGunComponent> gun, EntityUid user)
    {
        if (!CanConfigure(gun, user))
            return;

        _ui.TryToggleUi(gun.Owner, FreezeGunUiKey.Key, user);
    }

    private void OnUiOpened(Entity<FreezeGunComponent> gun, ref BoundUIOpenedEvent args)
    {
        if (!args.UiKey.Equals(FreezeGunUiKey.Key))
            return;

        if (!CanConfigure(gun, args.Actor))
        {
            _ui.CloseUi(gun.Owner, FreezeGunUiKey.Key, args.Actor);
            return;
        }

        UpdateUi(gun);
    }

    private void OnSetDuration(Entity<FreezeGunComponent> gun, ref FreezeGunSetDurationMessage args)
    {
        if (!args.UiKey.Equals(FreezeGunUiKey.Key)
            || !CanConfigure(gun, args.Actor)
            || !_ui.IsUiOpen(gun.Owner, FreezeGunUiKey.Key, args.Actor))
        {
            return;
        }

        if (args.DurationSeconds < FreezeGunComponent.MinDurationSeconds
            || args.DurationSeconds > FreezeGunComponent.MaxDurationSeconds)
        {
            _popup.PopupEntity(Loc.GetString("freeze-gun-invalid-duration"), gun, args.Actor);
            UpdateUi(gun);
            return;
        }

        gun.Comp.FreezeDurationSeconds = args.DurationSeconds;
        Dirty(gun);
        UpdateUi(gun);
    }

    private void UpdateUi(Entity<FreezeGunComponent> gun)
    {
        _ui.SetUiState(gun.Owner, FreezeGunUiKey.Key,
            new FreezeGunBoundUserInterfaceState(gun.Comp.FreezeDurationSeconds));
    }
}
