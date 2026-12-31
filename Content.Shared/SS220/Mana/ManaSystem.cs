// © 2017-2025 Space Wizards Federation; © 2026 SerbiaStrong-220. CrystallEdge (MIT).
// SPDX-License-Identifier: MIT; see NOTICE.CrystallEdge.md.

using Content.Shared.Alert;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rounding;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.SS220.Mana;

public sealed partial class ManaSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private AlertsSystem _alerts = default!;

    private static readonly ProtoId<AlertPrototype> ManaAlert = "SS220Mana";

    public override void Initialize()
    {
        base.Initialize();
        if (!_net.IsServer)
            return;

        SubscribeLocalEvent<ManaComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ManaComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<AlertSyncEvent>(OnAlertSync);
        SubscribeLocalEvent<ManaRegenerationComponent, ComponentStartup>(OnRegenerationStartup);
    }

    private void OnStartup(Entity<ManaComponent> ent, ref ComponentStartup args)
    {
        if (!_net.IsServer)
            return;

        ent.Comp.Maximum = FixedPoint2.Max(0, ent.Comp.Maximum);
        ent.Comp.Current = FixedPoint2.Clamp(ent.Comp.Current, 0, ent.Comp.Maximum);
        Dirty(ent);
        UpdateManaAlert(ent);
    }

    private void OnShutdown(Entity<ManaComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsServer)
            _alerts.ClearAlert(ent.Owner, ManaAlert);
    }

    private void OnAlertSync(AlertSyncEvent args)
    {
        if (!TerminatingOrDeleted(args.Euid) && TryComp<ManaComponent>(args.Euid, out var mana))
            UpdateManaAlert((args.Euid, mana));
    }

    private void UpdateManaAlert(Entity<ManaComponent> ent)
    {
        if (!_net.IsServer)
            return;

        var maxSeverity = _alerts.GetMaxSeverity(ManaAlert);
        var severity = ent.Comp.Maximum > 0
            ? ContentHelpers.RoundToLevels((double) ent.Comp.Current, (double) ent.Comp.Maximum, maxSeverity + 1)
            : 0;
        _alerts.ShowAlert(ent.Owner, ManaAlert, (short) severity);
    }

    private void OnRegenerationStartup(Entity<ManaRegenerationComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.Interval;
    }

    /// <summary>
    /// Spends the full amount from the given entity if it has enough mana.
    /// </summary>
    public bool TrySpendMana(Entity<ManaComponent?> ent, FixedPoint2 amount)
    {
        if (!_net.IsServer || TerminatingOrDeleted(ent.Owner))
            return false;

        if (amount < 0 || !Resolve(ent.Owner, ref ent.Comp, logMissing: false))
            return false;

        if (amount > ent.Comp.Current)
            return false;

        if (amount == 0)
            return true;

        ent.Comp.Current -= amount;
        Dirty(ent.Owner, ent.Comp);
        UpdateManaAlert((ent.Owner, ent.Comp));
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ManaRegenerationComponent, ManaComponent>();
        while (query.MoveNext(out var uid, out var regeneration, out var mana))
        {
            if (now < regeneration.NextUpdate)
                continue;

            if (regeneration.Interval <= TimeSpan.Zero || regeneration.Amount <= 0)
                continue;

            regeneration.NextUpdate = now + regeneration.Interval;
            if (mana.Current >= mana.Maximum)
                continue;

            if (TryComp<MobStateComponent>(uid, out var state) && !_mobState.IsAlive(uid, state))
                continue;

            mana.Current += FixedPoint2.Min(regeneration.Amount, mana.Maximum - mana.Current);
            Dirty(uid, mana);
            UpdateManaAlert((uid, mana));
        }
    }
}
