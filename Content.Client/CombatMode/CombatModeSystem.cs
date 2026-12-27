using Content.Client.Hands.Systems;
using Content.Client.Weapons.Ranged.Systems;
using Content.Shared.CCVar;
using Content.Shared.CombatMode;
using Content.Shared.SS220.CCVars;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Client.CombatMode;

public sealed class CombatModeSystem : SharedCombatModeSystem
{
    [Dependency] private readonly IOverlayManager _overlayManager = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IInputManager _inputManager = default!;
    [Dependency] private readonly IEyeManager _eye = default!;
    [Dependency] private GunSystem _gunSystem = default!;//SS220 weapon overhaul

    /// <summary>
    /// Raised whenever combat mode changes.
    /// </summary>
    public event Action<bool>? LocalPlayerCombatModeUpdated;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CombatModeComponent, AfterAutoHandleStateEvent>(OnHandleState);

        Subs.CVar(_cfg, CCVars.CombatModeIndicatorsPointShow, OnShowCombatIndicatorsChanged, true);
        //SS220 weapon overhaul begin
        Subs.CVar(_cfg, CCVars220.ControlVanillaAim, OnAimStyleChanged);
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnLocalPlayerAttached);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnLocalPlayerDetached);
        //SS220 weapon overhaul end
    }

    private void OnHandleState(EntityUid uid, CombatModeComponent component, ref AfterAutoHandleStateEvent args)
    {
        UpdateHud(uid);
    }

    public override void Shutdown()
    {
        _overlayManager.RemoveOverlay<CombatModeIndicatorsOverlay>();
        _gunSystem.SpreadOverlayIngame = false; //SS220 weapon overhaul

        base.Shutdown();
    }

    public bool IsInCombatMode()
    {
        var entity = _playerManager.LocalEntity;

        if (entity == null)
            return false;

        return IsInCombatMode(entity.Value);
    }

    public override void SetInCombatMode(EntityUid entity, bool value, CombatModeComponent? component = null)
    {
        base.SetInCombatMode(entity, value, component);
        UpdateHud(entity);
    }

    private void UpdateHud(EntityUid entity)
    {
        //SS220 weapon overhaul begin
        if (entity != _playerManager.LocalEntity)
            return;

        var inCombatMode = IsInCombatMode();
        _gunSystem.SpreadOverlayIngame = inCombatMode && !_cfg.GetCVar(CCVars220.ControlVanillaAim);
        if (!Timing.IsFirstTimePredicted)
            return;
        //SS220 weapon overhaul end

        LocalPlayerCombatModeUpdated?.Invoke(inCombatMode);
    }

    //SS220 weapon overhaul begin
    private void OnLocalPlayerAttached(LocalPlayerAttachedEvent args)
    {
        UpdateHud(args.Entity);
    }

    private void OnLocalPlayerDetached(LocalPlayerDetachedEvent args)
    {
        _gunSystem.SpreadOverlayIngame = false;
    }

    private void OnAimStyleChanged(bool vanillaAim)
    {
        _gunSystem.SpreadOverlayIngame = IsInCombatMode() && !vanillaAim;
        OnShowCombatIndicatorsChanged(_cfg.GetCVar(CCVars.CombatModeIndicatorsPointShow));
    }
    //SS220 weapon overhaul end

    private void OnShowCombatIndicatorsChanged(bool isShow)
    {
        _gunSystem.ShowTargetingCenter = isShow; //SS220 weapon overhaul
        _overlayManager.RemoveOverlay<CombatModeIndicatorsOverlay>(); //SS220 weapon overhaul

        if (isShow)
        {
            _overlayManager.AddOverlay(new CombatModeIndicatorsOverlay(
                _inputManager,
                EntityManager,
                _eye,
                this,
                EntityManager.System<HandsSystem>(),
                vanillaAim: _cfg.GetCVar(CCVars220.ControlVanillaAim))); //SS220 weapon overhaul
        }
    }
}
