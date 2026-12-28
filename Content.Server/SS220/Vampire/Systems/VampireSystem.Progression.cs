// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Vampire.Components;
using Content.Shared.Body;
using Content.Shared.FixedPoint;
using Content.Shared.Forensics.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.NameModifier.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Vampire.Systems;

public sealed partial class VampireSystem
{
    [Dependency] private SharedVisualBodySystem _dnaVisualBody = default!;
    [Dependency] private NameModifierSystem _dnaNames = default!;

    private const int NeophyteExperienceRequired = 6;
    private const int MaxKnowledge = 9;
    private const int BloodPerExperience = 50;
    private const int DnaBloodRequired = 150;

    /// <summary>
    /// Converts the actual volume drawn from a connected humanoid player into experience.
    /// A neophyte earns one Knowledge per six experience; excess is discarded at the cap.
    /// </summary>
    private static void AwardFeedingExperience(Entity<VampireComponent> ent, FixedPoint2 drawn)
    {
        if (drawn <= 0 || ent.Comp.Knowledge >= MaxKnowledge)
            return;

        ent.Comp.ExperienceBloodRemainder += drawn;
        while (ent.Comp.ExperienceBloodRemainder >= BloodPerExperience)
        {
            ent.Comp.ExperienceBloodRemainder -= BloodPerExperience;
            ent.Comp.Experience++;
            if (ent.Comp.Experience < NeophyteExperienceRequired)
                continue;

            ent.Comp.Experience -= NeophyteExperienceRequired;
            ent.Comp.Knowledge++;
            if (ent.Comp.Knowledge < MaxKnowledge)
                continue;

            ent.Comp.Experience = 0;
            ent.Comp.ExperienceBloodRemainder = FixedPoint2.Zero;
            break;
        }
    }

    /// <summary>
    /// Records appearance and forensic identity after 150 useful units from the same player.
    /// Do not use the cloning API: cloning events change active roles on the source body.
    /// </summary>
    private void RecordDnaSample(Entity<VampireComponent> ent, EntityUid prey, FixedPoint2 credited)
    {
        ent.Comp.ContinuousFeedBlood += credited;
        if (ent.Comp.ContinuousFeedBlood < DnaBloodRequired || ent.Comp.StoredDna.ContainsKey(prey))
            return;

        if (TerminatingOrDeleted(prey) || EntityManager.IsQueuedForDeletion(prey) ||
            !TryComp<HumanoidProfileComponent>(prey, out var profile))
            return;

        // Native visual-body sampling returns new profile structs, but the marking lists belong
        // to the living organs. Copy every list and its color data before storing the sample.
        _dnaVisualBody.TryGatherMarkingsData(prey, null, out var profiles, out _, out var applied);
        TryComp<DnaComponent>(prey, out var dna);
        TryComp<FingerprintComponent>(prey, out var fingerprint);

        ent.Comp.StoredDna.Add(prey, new VampireDnaSample(
            _dnaNames.GetBaseName(prey), profile.Species, profile.Sex, profile.Gender, profile.Age,
            dna?.DNA, fingerprint?.Fingerprint, profiles ?? [], CopyDnaMarkings(applied)));
    }

    private static Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>
        CopyDnaMarkings(Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>? source)
    {
        if (source == null)
            return [];

        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>(source.Count);
        foreach (var (organ, layers) in source)
        {
            var copy = new Dictionary<HumanoidVisualLayers, List<Marking>>(layers.Count);
            foreach (var (layer, markings) in layers)
            {
                var list = new List<Marking>(markings.Count);
                foreach (var marking in markings)
                    list.Add(new Marking(marking.MarkingId, marking.MarkingColors) { Forced = marking.Forced });

                copy.Add(layer, list);
            }

            result.Add(organ, copy);
        }

        return result;
    }

}
