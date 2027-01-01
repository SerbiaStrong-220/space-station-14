// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Events;
using Content.Server.SS220.Economy.CashStacks;
using Content.Shared.Cargo.Components;
using Content.Shared.Stacks;
using Robust.Shared.Map;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.SS220.Banking;
using Robust.Shared.Prototypes;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    [Dependency] private CashStackSystem _cashStacks = default!;

    private bool TryDispenseStationCash(Entity<CargoOrderConsoleComponent> terminal, int amount)
    {
        var coordinates = Transform(terminal).Coordinates;
        if (terminal.Comp.CashType == "Credit")
            return _cashStacks.TryPay(amount, coordinates);

        // Preserve the native configurable denomination without silently clamping a custom stack.
        if (!coordinates.IsValid(EntityManager) || Transform(terminal).MapID == MapId.Nullspace ||
            amount > _stack.GetMaxCount(terminal.Comp.CashType))
            return false;

        _stack.SpawnAtPosition(amount, terminal.Comp.CashType, coordinates);
        return true;
    }

    private bool CanUseStationBankFunds(EntityUid station, EntityUid actor, ProtoId<CargoAccountPrototype>? source,
        ProtoId<CargoAccountPrototype>? target = null, int creditAmount = 0)
    {
        var attempt = new NativeBudgetUseAttemptEvent(source, target, creditAmount);
        RaiseLocalEvent(station, ref attempt);
        if (attempt.Rejection is not { } reason)
            return true;

        ConsolePopup(actor, Loc.GetString(reason));
        return false;
    }

    private void RecordNativeBudgetOperation(EntityUid station, EntityUid terminal, EntityUid actor, BankOperation operation,
        int amount, ProtoId<CargoAccountPrototype>? source = null, ProtoId<CargoAccountPrototype>? target = null,
        string? sourceLabel = null, string? targetLabel = null)
    {
        var ev = new NativeBudgetOperationCompletedEvent(actor, terminal, operation, amount, source, target,
            sourceLabel, targetLabel);
        RaiseLocalEvent(station, ref ev);
    }
}
