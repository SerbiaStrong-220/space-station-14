// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration.Logs;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class BankCertificateSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId CertificatePrototype = "BankCertificate";
    public const int PhysicalCashLimit = 10_000;
    public const int MaximumFaceValue = StationBankSystem.MaxBalance;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BankCertificateComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<BankCertificateComponent, MapInitEvent>(OnMapInit);
    }

    /// <summary>
    /// Issues non-stackable certificates for a positive value, splitting only at the ledger's maximum balance.
    /// </summary>
    public List<EntityUid> Issue(int amount, EntityCoordinates coordinates, bool splitForPirateMarket = false)
    {
        var certificates = new List<EntityUid>();
        if (amount <= 0 || !coordinates.IsValid(EntityManager) || _transform.ToMapCoordinates(coordinates).MapId == MapId.Nullspace)
            return certificates;

        // The legacy pirate store uses FixedPoint2 and cannot accept a certificate above its representable balance.
        var maximumFaceValue = splitForPirateMarket ? FixedPoint2.MaxValue.Int() : MaximumFaceValue;
        try
        {
            while (amount > 0)
            {
                var value = Math.Min(amount, maximumFaceValue);
                var uid = Spawn(CertificatePrototype, coordinates);
                certificates.Add(uid);
                Comp<BankCertificateComponent>(uid).Amount = value;
                amount -= value;
            }

            foreach (var uid in certificates)
                LogIssue(uid, Comp<BankCertificateComponent>(uid).Amount);
        }
        catch
        {
            // A partial issue may not survive if the original payout is still available for retry.
            foreach (var uid in certificates)
            {
                if (TryComp<BankCertificateComponent>(uid, out var certificate))
                    certificate.Redeemed = true;

                QueueDel(uid);
            }

            throw;
        }

        return certificates;
    }

    /// <summary>
    /// Redeems a certificate through an already authorized payment sink. The callback must return true only after credit.
    /// </summary>
    public bool TryRedeemCertificate(EntityUid certificate, Func<int, bool> credit)
    {
        if (TerminatingOrDeleted(certificate) || EntityManager.IsQueuedForDeletion(certificate))
            return false;

        if (!TryComp<BankCertificateComponent>(certificate, out var component))
            return false;

        if (component.Counterfeit || component.Redeemed)
            return false;

        if (component.Amount is <= 0 or > MaximumFaceValue)
            return false;

        // Lock before the credit callback, including reentrant attempts. An exception stays fail-closed.
        var amount = component.Amount;
        component.Redeemed = true;
        try
        {
            if (!credit(amount))
            {
                component.Redeemed = false;
                return false;
            }
        }
        catch (Exception exception)
        {
            Log.Error($"Certificate {ToPrettyString(certificate)} redemption of {amount} credits failed with an uncertain credit result. Manual reconciliation required: {exception}");
            throw;
        }

        _adminLog.Add(LogType.Action, LogImpact.Low, $"Bank certificate {ToPrettyString(certificate)} redeemed for {amount} credits");
        QueueDel(certificate);
        return true;
    }

    private void OnMapInit(Entity<BankCertificateComponent> certificate, ref MapInitEvent args)
    {
        // Static denominations already carry their face value in the prototype.
        if (certificate.Comp.Amount <= 0 || certificate.Comp.Redeemed)
            return;

        if (certificate.Comp.Counterfeit)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"Counterfeit bank certificate {ToPrettyString(certificate):certificate} created with face value {certificate.Comp.Amount}");
            return;
        }

        LogIssue(certificate.Owner, certificate.Comp.Amount);
    }

    private void LogIssue(EntityUid uid, int amount)
    {
        _adminLog.Add(LogType.Action, LogImpact.Low, $"Bank certificate {ToPrettyString(uid)} issued for {amount} credits");
    }

    private void OnExamine(Entity<BankCertificateComponent> certificate, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString(certificate.Comp.Redeemed ? "bank-certificate-redeemed" : "bank-certificate-value", ("amount", certificate.Comp.Amount)));
    }
}
