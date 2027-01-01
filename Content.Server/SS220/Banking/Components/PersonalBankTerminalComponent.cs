// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Systems;
using Content.Shared.SS220.Banking;
using Robust.Shared.Network;

namespace Content.Server.SS220.Banking.Components;

/// <summary>
/// A physical access point. An invoice fixes its amount and destination until explicitly changed or paid.
/// </summary>
[RegisterComponent, Access(typeof(StationBankSystem))]
public sealed partial class PersonalBankTerminalComponent : Component
{
    [DataField] public PersonalBankMode Mode;
    public string InvoiceTarget = "";
    public EntityUid? InvoiceStation;
    public string InvoiceCreator = "";
    public int InvoiceAmount;
    public TimeSpan InvoiceExpiry;
    public long InvoiceSerial;
    public TimeSpan NextPrint;
    public TimeSpan NextPhysicalInteraction;
    /// <summary>
    /// Endpoint authentication cooldown survives closing a session or ejecting a card.
    /// </summary>
    public TimeSpan NextAuthenticationAttempt;
}

/// <summary>
/// An exclusive, short-lived, actor-bound banking session. Only active terminals have this component.
/// </summary>
[RegisterComponent, Access(typeof(StationBankSystem))]
public sealed partial class PersonalBankSessionComponent : Component
{
    public EntityUid Actor;
    public NetUserId User;
    public EntityUid? Station;
    public EntityUid? Card;
    // EFTPOS uses a held ID card or PDA, never a physical terminal card slot.
    public EntityUid? PresentedItem;
    public EntityUid? PresentedCard;
    public long? PaymentInvoiceSerial;
    public string? AccountId;
    public int Token;
    public TimeSpan IdleUntil;
    public TimeSpan AuthUntil;
    public TimeSpan NextRequest;
    public TimeSpan AuthLockedUntil;
    public int FailedAuthAttempts;
    public int Offset;
    public int PrintOffset;
    public int PrintTotal;
    public int LastBalance;
    public int LastHistoryCount;
    public bool LastFrozen;
    public bool LastOnline;
    public int LastInvoiceAmount;
    public bool LastCardRecognized;
    public bool LastReplacementAllowed;
    public bool LastClaimAllowed;
    public TimeSpan NextRejectedAudit;
}
