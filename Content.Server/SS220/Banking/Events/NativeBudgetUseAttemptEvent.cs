// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Cargo.Prototypes;
using Content.Shared.SS220.Banking;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Events;

/// <summary>
/// Checks player-driven use of native station procurement accounts without coupling automatic revenue to bank power.
/// </summary>
public sealed class NativeBudgetUseAttemptEvent(ProtoId<CargoAccountPrototype>? source, ProtoId<CargoAccountPrototype>? target = null,
    int creditAmount = 0) : EntityEventArgs
{
    public readonly ProtoId<CargoAccountPrototype>? Source = source;
    public readonly ProtoId<CargoAccountPrototype>? Target = target;
    public readonly int CreditAmount = creditAmount;
    public string? Rejection;
}

/// <summary>
/// A successfully committed player interaction with the native budget service; never raised for passive income.
/// </summary>
public sealed class NativeBudgetOperationCompletedEvent(
    EntityUid actor, EntityUid terminal, BankOperation operation, int amount,
    ProtoId<CargoAccountPrototype>? source, ProtoId<CargoAccountPrototype>? target,
    string? sourceLabel, string? targetLabel) : EntityEventArgs
{
    public readonly EntityUid Actor = actor;
    public readonly EntityUid Terminal = terminal;
    public readonly BankOperation Operation = operation;
    public readonly int Amount = amount;
    public readonly ProtoId<CargoAccountPrototype>? Source = source;
    public readonly ProtoId<CargoAccountPrototype>? Target = target;
    public readonly string? SourceLabel = sourceLabel;
    public readonly string? TargetLabel = targetLabel;
}
