// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.GameTicking.Events;
using Content.Server.SS220.Atmos;
using Content.Server.SS220.SpiderQueen.Components;
using Content.Shared.Gibbing;
using Content.Shared.Mobs;
using Content.Shared.SS220.SpiderQueen.Components;

namespace Content.Server.SS220.SpiderQueen.Systems;

/// <summary>
/// Tracks blue crystals spawned by spiders and disables gas spawning after the queen dies or is removed.
/// </summary>
public sealed partial class SpiderCrystalSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<SpiderCrystalComponent, ComponentStartup>(OnCrystalStartup);
        SubscribeLocalEvent<SpiderCrystalComponent, ComponentShutdown>(OnCrystalShutdown);
        SubscribeLocalEvent<SpiderQueenComponent, MobStateChangedEvent>(OnQueenMobStateChanged);
        SubscribeLocalEvent<SpiderQueenComponent, GibbedBeforeDeletionEvent>(OnQueenGibbed);
        SubscribeLocalEvent<SpiderQueenComponent, EntityTerminatingEvent>(OnQueenTerminating);
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        var manager = Spawn();
        AddComp<SpiderCrystalManagerComponent>(manager);
    }

    private void OnCrystalStartup(Entity<SpiderCrystalComponent> ent, ref ComponentStartup args)
    {
        if (!TryGetManager(out var manager))
            return;

        manager.Comp.Crystals.Add(ent);

        if (manager.Comp.QueenLost)
            DisableGasSpawning(ent);
    }

    private void OnCrystalShutdown(Entity<SpiderCrystalComponent> ent, ref ComponentShutdown args)
    {
        if (TryGetManager(out var manager))
            manager.Comp.Crystals.Remove(ent);

        if (ent.Comp.Spawner is not { } spawner ||
            !TryComp<SpiderCrystalProducerComponent>(spawner, out var producer))
        {
            return;
        }

        producer.Crystals.Remove(ent);
    }

    public void RegisterCrystal(EntityUid crystalUid, EntityUid spawner, SpiderCrystalComponent crystal)
    {
        if (crystal.Spawner is { } previousSpawner &&
            previousSpawner != spawner &&
            TryComp<SpiderCrystalProducerComponent>(previousSpawner, out var previousProducer))
        {
            previousProducer.Crystals.Remove(crystalUid);
        }

        crystal.Spawner = spawner;

        var producer = EnsureComp<SpiderCrystalProducerComponent>(spawner);
        producer.Crystals.Remove(crystalUid);
        producer.Crystals.Add(crystalUid);

        while (producer.Crystals.Count > producer.MaxCrystals)
        {
            var oldest = producer.Crystals[0];
            producer.Crystals.RemoveAt(0);

            if (TerminatingOrDeleted(oldest))
                continue;

            if (TryComp<SpiderCrystalComponent>(oldest, out var oldestCrystal))
                oldestCrystal.Spawner = null;

            QueueDel(oldest);
        }
    }

    private void OnQueenMobStateChanged(Entity<SpiderQueenComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            DisableCrystalsAfterQueenLost();
    }

    private void OnQueenGibbed(Entity<SpiderQueenComponent> ent, ref GibbedBeforeDeletionEvent args)
    {
        DisableCrystalsAfterQueenLost();
    }

    private void OnQueenTerminating(Entity<SpiderQueenComponent> ent, ref EntityTerminatingEvent args)
    {
        DisableCrystalsAfterQueenLost();
    }

    private void DisableCrystalsAfterQueenLost()
    {
        if (!TryGetManager(out var manager) || manager.Comp.QueenLost)
            return;

        manager.Comp.QueenLost = true;
        foreach (var crystal in manager.Comp.Crystals)
        {
            if (!TerminatingOrDeleted(crystal))
                DisableGasSpawning(crystal);
        }
    }

    private bool TryGetManager(out Entity<SpiderCrystalManagerComponent> manager)
    {
        var query = EntityQueryEnumerator<SpiderCrystalManagerComponent>();
        if (query.MoveNext(out var uid, out var comp))
        {
            manager = (uid, comp);
            return true;
        }

        manager = default;
        return false;
    }

    private void DisableGasSpawning(EntityUid uid)
    {
        RemCompDeferred<ItemGasSpawnerComponent>(uid);
    }
}
