using Content.Shared.DoAfter;
using Content.Shared.Popups;
using Content.Shared.SS220.ChangeSpeedDoAfters.Events;
using Robust.Shared.Network;
using Robust.Shared.Random;

namespace Content.Shared.SS220.ChangeSpeedDoAfters;

public sealed partial class ChangeSpeedDoAftersSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetManager _netManager = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ChangeSpeedDoAftersComponent, BeforeDoAfterStartEvent>(OnDoAfterProccess);
        SubscribeLocalEvent<ChangeSpeedDoAftersComponent, DoAfterTraitFailureEvent>(OnDoAfterTraitFailure);
        SubscribeLocalEvent<ChangeSpeedDoAftersComponent, ComponentShutdown>(OnTraitShutdown);
    }

    private void OnDoAfterProccess(Entity<ChangeSpeedDoAftersComponent> ent, ref BeforeDoAfterStartEvent args)
    {
        if (args.Args.ArgFlags.HasFlag(DoAfterArgFlags.IgnoreTraitsModification))
            return;

        args.Args.DelayModifier *= ent.Comp.Coefficient;

        // The client predicts the delay modifier, but not the server's random outcome.
        if (_netManager.IsClient)
            return;

        if (ent.Comp.ChanceToFail == null)
            return;

        if (!_random.Prob(ent.Comp.ChanceToFail.Value))
            return;

        args.TraitFailureDelay = TimeSpan.FromSeconds(_random.NextFloat(0, (float)args.Args.Delay.TotalSeconds));
    }

    private void OnTraitShutdown(Entity<ChangeSpeedDoAftersComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _doAfter.ClearTraitFailures(ent.Owner);
    }

    private void OnDoAfterTraitFailure(Entity<ChangeSpeedDoAftersComponent> ent, ref DoAfterTraitFailureEvent args)
    {
        args.Cancel = true;
        _popup.PopupEntity(Loc.GetString("trait-nervousness-popup"), ent.Owner, ent.Owner);
    }
}
