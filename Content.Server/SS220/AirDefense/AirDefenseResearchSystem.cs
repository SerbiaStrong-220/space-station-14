// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Research.Systems;
using Content.Shared.Research.Components;
using Content.Shared.SS220.AirDefense;

namespace Content.Server.SS220.AirDefense;

public sealed partial class AirDefenseResearchSystem : EntitySystem
{
    [Dependency] private ResearchSystem _research = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<AirDefenseComponent, TechnologyDatabaseModifiedEvent>(OnDatabaseModified);
        SubscribeLocalEvent<AirDefenseComponent, ResearchRegistrationChangedEvent>(OnRegistrationChanged);
    }

    private void OnDatabaseModified(Entity<AirDefenseComponent> ent, ref TechnologyDatabaseModifiedEvent args)
    {
        UpdateMissProbability(ent);
    }

    private void OnRegistrationChanged(Entity<AirDefenseComponent> ent, ref ResearchRegistrationChangedEvent args)
    {
        UpdateMissProbability(ent);
    }

    private void UpdateMissProbability(Entity<AirDefenseComponent> ent)
    {
        ent.Comp.CurrentMissProbability = ent.Comp.DefaultMissProbability;

        if (!_research.TryGetClientServer(ent, out var server, out _) ||
            !TryComp<TechnologyDatabaseComponent>(server, out var database))
            return;

        foreach (var (technology, probability) in ent.Comp.MissProbabilityByTechnology)
        {
            if (_research.IsTechnologyUnlocked(server.Value, technology.Id, database))
                ent.Comp.CurrentMissProbability = Math.Min(ent.Comp.CurrentMissProbability, probability);
        }
    }
}
