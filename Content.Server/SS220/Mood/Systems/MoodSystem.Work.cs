// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Materials;
using Content.Shared.Construction;
using Content.Shared.Popups;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.SS220.Mood.Events;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Random;

namespace Content.Server.SS220.Mood.Systems;

public sealed partial class MoodSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MaterialStorageSystem _materials = default!;

    private void InitializeWork()
    {
        SubscribeLocalEvent<MoodComponent, MoodWorkAttemptEvent>(OnWorkDoAfter);
        SubscribeLocalEvent<MoodComponent, MoodLatheQueueEvent>(OnLatheQueue);
        SubscribeLocalEvent<MoodLatheBonusComponent, MoodLatheCompletedEvent>(OnLatheCompleted);
    }

    private void OnWorkDoAfter(Entity<MoodComponent> ent, ref MoodWorkAttemptEvent args)
    {
        // Deliberate allowlist: never refuse medical treatment, eating, escape or generic tool wrappers.
        var action = args.Args.Event is SharedToolSystem.ToolDoAfterEvent tool ? tool.WrappedEvent : args.Args.Event;
        if (args.Cancelled || action is not (ConstructionInteractDoAfterEvent or
            WelderRefineDoAfterEvent or SimpleToolDoAfterEvent or TileToolDoAfterEvent or
            CableCuttingFinishedEvent or WeldFinishedEvent))
            return;

        args.Cancelled = TryRefuseWork(ent);
    }

    /// <summary>
    /// Starts the cooldown only after an actual refusal, not after every attempt.
    /// </summary>
    private bool TryRefuseWork(Entity<MoodComponent> ent)
    {
        if (!ent.Comp.Active || ent.Comp.MentalState != SanityLevel.Insane ||
            _timing.CurTime < ent.Comp.NextRefusal || !_random.Prob(ent.Comp.RefusalChance))
            return false;

        ent.Comp.NextRefusal = _timing.CurTime + ent.Comp.RefusalCooldown;
        _popup.PopupEntity(Loc.GetString("mood-too-tired"), ent, ent);
        return true;
    }

    private void OnLatheQueue(Entity<MoodComponent> ent, ref MoodLatheQueueEvent args)
    {
        if (args.Cancelled || !ent.Comp.Active || !HasComp<MoodLatheBonusComponent>(args.Lathe))
            return;

        if (TryRefuseWork(ent))
        {
            args.Cancelled = true;
            return;
        }

        if (ent.Comp.MentalState != SanityLevel.Great)
            return;

        args.SavingChance = Math.Clamp(ent.Comp.MaterialSavingChance, 0f, 1f);
        args.SavingFraction = Math.Clamp(ent.Comp.MaterialSavingFraction, 0f, 0.05f);
    }

    private void OnLatheCompleted(Entity<MoodLatheBonusComponent> ent, ref MoodLatheCompletedEvent args)
    {
        // Roll only after a real item is made. Cancelling/reordering never rolls or refunds a bonus.
        if (args.SavingChance <= 0f || args.SavingFraction <= 0f || !_random.Prob(args.SavingChance))
            return;

        var saved = false;
        foreach (var (material, paid) in args.PaidMaterials)
        {
            var amount = (int)Math.Floor(paid * args.SavingFraction);
            if (amount > 0 && _materials.TryChangeMaterialAmount(ent, material, amount))
                saved = true;
        }

        if (saved && args.Initiator is { } initiator && !TerminatingOrDeleted(initiator))
            _popup.PopupEntity(Loc.GetString("mood-material-saved"), ent, initiator);
    }
}
