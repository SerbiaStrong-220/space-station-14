// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Vampire.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Medical;
using Content.Shared.Nutrition;
using Content.Shared.SS220.Medical.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    [Dependency] private VomitSystem _vomit = default!;
    [Dependency] private SharedPuddleSystem _puddles = default!;
    [Dependency] private SharedChatSystem _icChat = default!;

    private static readonly ProtoId<ReagentPrototype> SpilledBlood = "Blood";
    private static readonly TimeSpan VomitInterval = TimeSpan.FromSeconds(5);
    private const float HolyWaterBloodMultiplier = 10f;

    private void InitializeTraits()
    {
        SubscribeLocalEvent<VampireComponent, MedicalStatusOverrideEvent>(OnVitals);
        SubscribeLocalEvent<VampireComponent, IngestingEvent>(OnIngest);
    }

    private static void OnVitals(Entity<VampireComponent> ent, ref MedicalStatusOverrideEvent args)
    {
        args.ReportsDead = true;
    }

    private void OnIngest(Entity<VampireComponent> ent, ref IngestingEvent args)
    {
        var drawn = FixedPoint2.Zero;

        foreach (var reagent in EdibleBlood)
        {
            drawn += args.Split.GetTotalPrototypeQuantity(reagent);
        }

        if (drawn <= 0)
            return;

        ent.Comp.Blood += (float) drawn * StoredBloodEfficiency;
        RefreshBlood(ent);
    }

    /// <summary>
    /// Called for actual bloodstream metabolism, whether the drink was swallowed or injected.
    /// </summary>
    public void MetabolizeHolyWater(Entity<VampireComponent> ent, FixedPoint2 holy)
    {
        var lost = Math.Min(ent.Comp.Blood, (float) holy * HolyWaterBloodMultiplier);
        ent.Comp.Blood -= lost;

        if (ent.Comp.NextVomit <= _timing.CurTime)
        {
            _vomit.Vomit(ent.Owner, force: true);
            _popup.PopupEntity(Loc.GetString("vampire-holywater"), ent.Owner, ent.Owner);
            ent.Comp.NextVomit = _timing.CurTime + VomitInterval;
        }

        if (lost > 0)
        {
            var spill = new Solution();
            spill.AddReagent(SpilledBlood, lost);
            _puddles.TrySpillAt(ent.Owner, spill, out _, false);
        }

        RefreshBlood(ent);
    }
}
