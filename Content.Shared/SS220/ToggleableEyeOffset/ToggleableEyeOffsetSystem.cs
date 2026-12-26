// © SS220, MIT full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/MIT_LICENSE.TXT

using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.SS220.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared.SS220.ToggleableEyeOffset;

public sealed partial class ToggleableEyeOffsetSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _eye = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        CommandBinds.Builder
            .Bind(KeyFunctions220.ToggleOffset, InputCmdHandler.FromDelegate(OnOffsetToggle, handle: false, outsidePrediction: false))
            .Register<ToggleableEyeOffsetSystem>();
    }

    public override void Shutdown()
    {
        CommandBinds.Unregister<ToggleableEyeOffsetSystem>();
        base.Shutdown();
    }

    private void OnOffsetToggle(ICommonSession? session)
    {
        if (session is not { } playerSession)
            return;

        if (playerSession.AttachedEntity is not { Valid: true } user)
            return;

        if (!TryComp<ToggleableEyeOffsetComponent>(user, out var offsetComp))
            return;

        offsetComp.Online = !offsetComp.Online;

        Dirty<ToggleableEyeOffsetComponent>((user, offsetComp));

        if (!_net.IsServer)
            return;

        if (!TryComp<ContentEyeComponent>(user, out var contentEye))
            return;

        if (TryComp<EyeComponent>(user, out var eye))
            _eye.UpdatePvsScale(user, contentEye, eye);
    }
}
