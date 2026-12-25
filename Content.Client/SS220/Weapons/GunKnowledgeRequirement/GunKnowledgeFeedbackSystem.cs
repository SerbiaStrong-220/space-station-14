// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Popups;
using Content.Shared.SS220.Weapons.GunKnowledgeRequirement;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Weapons.GunKnowledgeRequirement;

public sealed partial class GunKnowledgeFeedbackSystem : EntitySystem
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;

    // One warning per held input. The shared system still validates every shot.
    private readonly HashSet<BoundKeyFunction> _warnedInputs = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GunKnowledgeRequirementComponent, GunKnowledgeUseDeniedEvent>(OnUseDenied);
        _input.KeyBindStateChanged += OnKeyBindStateChanged;
    }

    public override void Shutdown()
    {
        _input.KeyBindStateChanged -= OnKeyBindStateChanged;
        _warnedInputs.Clear();
        base.Shutdown();
    }

    private void OnUseDenied(Entity<GunKnowledgeRequirementComponent> ent, ref GunKnowledgeUseDeniedEvent args)
    {
        if (!_timing.IsFirstTimePredicted || _player.LocalEntity != args.User)
            return;

        var key = args.UseKey ? EngineKeyFunctions.Use : EngineKeyFunctions.UseSecondary;
        if (!_warnedInputs.Add(key))
            return;

        _popup.PopupClient(Loc.GetString("gun-knowledge-requirement-denied"), ent, args.User);
    }

    private void OnKeyBindStateChanged(ViewportBoundKeyEventArgs args)
    {
        if (args.KeyEventArgs.State == BoundKeyState.Up)
            _warnedInputs.Remove(args.KeyEventArgs.Function);
    }
}
