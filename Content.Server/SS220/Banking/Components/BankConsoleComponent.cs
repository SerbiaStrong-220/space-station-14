// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Banking.Systems;
using Content.Shared.SS220.Banking;

namespace Content.Server.SS220.Banking.Components;

[RegisterComponent, Access(typeof(StationBankSystem))]
public sealed partial class BankConsoleComponent : Component
{
    public Dictionary<EntityUid, BankConsoleSession> Sessions = [];
    public TimeSpan NextPrint;
}

public sealed class BankConsoleSession
{
    public EntityUid? Station;
    public int Token;
    public long StationContextVersion = 1;
    public long AcceptedPageRequest;
    public BankPage Page;
    public int Offset;
    public string Filter = "";
    public TimeSpan NextOperation;
    public TimeSpan NextPageRequest;
}
