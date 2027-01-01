// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Revenant.Components;
using Content.Shared.SS220.Revenant;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.Revenant.EntitySystems;

public sealed partial class RevenantSystem
{
    [Dependency] private IGameTiming _horrorTiming = default!;

    private const int MaxManifestPopups = 12;

    private void InitializeHorrorAbilities()
    {
        SubscribeLocalEvent<RevenantHorrorComponent, RevenantManifestActionEvent>(OnManifest);
    }

    /// <summary>
    /// Returns passive regeneration plus the short, non-stacking reward for new witnesses.
    /// </summary>
    private FixedPoint2 GetEssenceRegen(EntityUid uid, RevenantComponent revenant)
    {
        var regen = revenant.EssencePerSecond;
        if (TryComp<RevenantHorrorComponent>(uid, out var horror) && horror.WitnessRegenUntil > _horrorTiming.CurTime)
            regen += horror.ActiveWitnessRegen;

        return regen;
    }

    private void OnManifest(EntityUid uid, RevenantHorrorComponent horror, RevenantManifestActionEvent args)
    {
        if (args.Handled || args.Performer != uid || !TryComp<RevenantComponent>(uid, out var revenant))
            return;

        var debuffs = new Vector2((float) horror.ManifestStun.TotalSeconds, (float) horror.ManifestReveal.TotalSeconds);
        if (!TryUseAbility(uid, revenant, 0, debuffs, activateAura: false))
            return;

        args.Handled = true;
        var witnesses = _lookup.GetEntitiesInRange<MindContainerComponent>(Transform(uid).Coordinates, horror.WitnessRadius);
        var newMinds = new List<EntityUid>();
        var popups = 0;
        foreach (var witness in witnesses)
        {
            if (popups >= MaxManifestPopups && newMinds.Count >= horror.MaxNewWitnesses)
                break;

            var target = witness.Owner;
            if (target == uid || witness.Comp.Mind is not { } mind || !TryComp<ActorComponent>(target, out var actor) ||
                actor.PlayerSession.Status != Robust.Shared.Enums.SessionStatus.InGame ||
                actor.PlayerSession.AttachedEntity != target ||
                !HasComp<HumanoidProfileComponent>(target) || !_mobState.IsAlive(target) ||
                _containerSystem.IsEntityInContainer(target) ||
                !_interact.InRangeUnobstructed(uid, target, horror.WitnessRadius))
                continue;

            if (popups < MaxManifestPopups)
            {
                _popup.PopupEntity(Loc.GetString("revenant-manifest-witness"), target, target, PopupType.LargeCaution);
                popups++;
            }

            if (newMinds.Count < horror.MaxNewWitnesses && !horror.RewardedWitnessMinds.Contains(mind) && !newMinds.Contains(mind))
                newMinds.Add(mind);
        }

        if (newMinds.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("revenant-manifest-no-new-witnesses"), uid, uid);
            return;
        }

        var reward = horror.WitnessReward * newMinds.Count;
        if (!_store.TryAddCurrency(new Dictionary<string, FixedPoint2>
            { { revenant.StolenEssenceCurrencyPrototype, reward } }, uid))
            return;

        horror.RewardedWitnessMinds.UnionWith(newMinds);
        horror.ActiveWitnessRegen = horror.WitnessRegenBonus * newMinds.Count;
        horror.WitnessRegenUntil = _horrorTiming.CurTime + horror.WitnessRegenDuration;
        _popup.PopupEntity(Loc.GetString("revenant-manifest-reward", ("count", newMinds.Count), ("amount", reward)), uid, uid);
    }
}
