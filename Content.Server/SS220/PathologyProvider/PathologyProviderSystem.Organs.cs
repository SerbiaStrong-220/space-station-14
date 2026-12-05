// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.SS220.Pathology;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.PathologyProvider;

/// <summary>
/// Organ damage sources that are not reagents. Reagents add organ damage with the AddPathology entity effect.
/// </summary>
public sealed partial class PathologyProviderSystem
{
    private static readonly ProtoId<PathologyPrototype> RetinaDamage = "RetinaDamage";
    private const int RetinaFailureLevel = 1;

    /// <summary>
    /// Eye damage from which every injury of the eyes adds a stack of the retina damage.
    /// </summary>
    private const int RetinaDamageThreshold = 5;

    private void InitializeOrganSources()
    {
        SubscribeLocalEvent<PathologyHolderComponent, EyeDamageChangedEvent>(OnEyeDamageChanged);
    }

    private void OnEyeDamageChanged(Entity<PathologyHolderComponent> entity, ref EyeDamageChangedEvent args)
    {
        if (args.Delta <= 0 || args.Damage < RetinaDamageThreshold || !TryComp<BlindableComponent>(entity, out var blindable))
            return;

        // already blind eyes (the trait, missing or failed eyes) have no sight to lose,
        // poor vision has the same component with a partial blindness and still can be burnt out
        if (TryComp<PermanentBlindnessComponent>(entity, out var permanentBlindness) && permanentBlindness.Blindness == 0)
            return;

        // eyes burnt out by welding without protection lose the retina, only surgery brings the sight back
        if (args.Damage >= blindable.MaxDamage)
        {
            _pathology.TryAddPathology(entity.AsNullable(), RetinaDamage, level: RetinaFailureLevel);
            return;
        }

        // strongly damaged eyes hurt the retina on every further injury, e.g. welding without protection
        _pathology.TryAddOrStackPathology(entity.AsNullable(), RetinaDamage);
    }
}
