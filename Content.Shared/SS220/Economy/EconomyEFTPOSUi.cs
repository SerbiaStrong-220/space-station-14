// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Economy;

[Serializable, NetSerializable]
public sealed class EconomyEFTPOSUiState : BoundUserInterfaceState
{
    public bool Locked;
    public int Amount;
    public int OwnerBankAccountId;
    public string OwnerName = string.Empty;
    public NetEntity? Payer;
    public uint Attempt;
    public bool PrintReceipt;
    public uint? CompletedAttempt;
}

[Serializable, NetSerializable]
public sealed class EconomyEFTPOSPaymentMessage : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class EconomyEFTPOSPrintReceiptMessage(bool enabled) : BoundUserInterfaceMessage
{
    public bool Enabled = enabled;
}

[Serializable, NetSerializable]
public sealed class EconomyEFTPOSCancelMessage(uint attempt) : BoundUserInterfaceMessage
{
    public uint Attempt = attempt;
}

[Serializable, NetSerializable]
public sealed class EconomyEFTPOSKeypadEnterMessage(int pin, uint attempt) : BoundUserInterfaceMessage
{
    public int Pin = pin;
    public uint Attempt = attempt;
}

[Serializable, NetSerializable]
public sealed class EconomyEFTPOSLockMessage(bool locked, int amount) : BoundUserInterfaceMessage
{
    public bool Locked = locked;
    public int Amount = amount;
}

[Serializable, NetSerializable]
public sealed class EconomyEFTPOSSetAmountMessage(int amount) : BoundUserInterfaceMessage
{
    public int Amount = amount;
}
