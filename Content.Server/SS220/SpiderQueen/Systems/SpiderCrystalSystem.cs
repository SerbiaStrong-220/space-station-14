// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Atmos;
using Content.Server.SS220.SpiderQueen.Components;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.SS220.SpiderQueen.Components;

namespace Content.Server.SS220.SpiderQueen.Systems;

/// <summary>
/// Tracks blue crystals spawned by spiders: limits their number and disables gas spawning after the queen dies.
/// </summary>
public sealed partial class SpiderCrystalSystem : EntitySystem
{
    private const int MaxSpiderCrystals = 100;

    private readonly List<EntityUid> _crystals = new();
    private bool _queenDead;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpiderCrystalComponent, ComponentStartup>(OnCrystalStartup);
        SubscribeLocalEvent<SpiderCrystalComponent, ComponentShutdown>(OnCrystalShutdown);
        SubscribeLocalEvent<SpiderQueenComponent, MobStateChangedEvent>(OnQueenMobStateChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnCrystalStartup(Entity<SpiderCrystalComponent> ent, ref ComponentStartup args)
    {
        _crystals.Add(ent);

        if (_queenDead)
            DisableGasSpawning(ent);

        while (_crystals.Count > MaxSpiderCrystals)
        {
            var oldest = _crystals[0];
            _crystals.RemoveAt(0);
            if (!TerminatingOrDeleted(oldest))
                QueueDel(oldest);
        }
    }

    private void OnCrystalShutdown(Entity<SpiderCrystalComponent> ent, ref ComponentShutdown args)
    {
        _crystals.Remove(ent);
    }

    private void OnQueenMobStateChanged(Entity<SpiderQueenComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || _queenDead)
            return;

        _queenDead = true;
        foreach (var crystal in _crystals)
        {
            if (!TerminatingOrDeleted(crystal))
                DisableGasSpawning(crystal);
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _crystals.Clear();
        _queenDead = false;
    }

    private void DisableGasSpawning(EntityUid uid)
    {
        RemCompDeferred<ItemGasSpawnerComponent>(uid);
    }
}
