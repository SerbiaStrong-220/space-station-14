using System.Linq;
using Content.Server.Cargo.Components;
using Content.Server.SS220.Banking.Components;
using Content.Shared.Cargo;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.CCVar;
using Content.Shared.HijackBeacon;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    /*
     * Handles automated trade station / trade mechanics.
     */

    private static readonly SoundPathSpecifier ApproveSound = new("/Audio/Effects/Cargo/ping.ogg");
    private bool _lockboxCutEnabled;

    private void InitializeShuttle()
    {
        SubscribeLocalEvent<TradeStationComponent, GridSplitEvent>(OnTradeSplit);

        SubscribeLocalEvent<CargoPalletConsoleComponent, CargoPalletSellMessage>(OnPalletSale);
        SubscribeLocalEvent<CargoPalletConsoleComponent, CargoPalletAppraiseMessage>(OnPalletAppraise);
        SubscribeLocalEvent<CargoPalletConsoleComponent, BoundUIOpenedEvent>(OnPalletUIOpen);

        _cfg.OnValueChanged(CCVars.LockboxCutEnabled, (enabled) => { _lockboxCutEnabled = enabled; }, true);
    }

    #region Console
    private void UpdatePalletConsoleInterface(EntityUid uid)
    {
        if (Transform(uid).GridUid is not { } gridUid)
        {
            _uiSystem.SetUiState(uid,
                CargoPalletConsoleUiKey.Sale,
                new CargoPalletConsoleInterfaceState(0, 0, false));
            return;
        }
        var excludeCash = _station.GetOwningStation(uid) is { } station && GetBankBalanceLimit(station) != int.MaxValue; //SS220-station-economy
        GetPalletGoods(gridUid, excludeCash, out var toSell, out var goods); //SS220-station-economy
        var totalAmount = goods.Sum(t => t.Item3);
        _uiSystem.SetUiState(uid,
            CargoPalletConsoleUiKey.Sale,
            new CargoPalletConsoleInterfaceState((int) Math.Clamp(totalAmount, 0, int.MaxValue), toSell.Count, true)); //SS220-station-economy
    }

    private void OnPalletUIOpen(EntityUid uid, CargoPalletConsoleComponent component, BoundUIOpenedEvent args)
    {
        UpdatePalletConsoleInterface(uid);
    }

    /// <summary>
    /// Ok so this is just the same thing as opening the UI, its a refresh button.
    /// I know this would probably feel better if it were like predicted and dynamic as pallet contents change
    /// However.
    /// I dont want it to explode if cargo uses a conveyor to move 8000 pineapple slices or whatever, they are
    /// known for their entity spam i wouldnt put it past them
    /// </summary>

    private void OnPalletAppraise(EntityUid uid, CargoPalletConsoleComponent component, CargoPalletAppraiseMessage args)
    {
        UpdatePalletConsoleInterface(uid);
    }

    #endregion

    private void OnTradeSplit(EntityUid uid, TradeStationComponent component, ref GridSplitEvent args)
    {
        // If the trade station gets bombed it's still a trade station.
        foreach (var gridUid in args.NewGrids)
        {
            EnsureComp<TradeStationComponent>(gridUid);
        }
    }

    #region Shuttle
    /// GetCargoPallets(gridUid, BuySellType.Sell) to return only Sell pads
    /// GetCargoPallets(gridUid, BuySellType.Buy) to return only Buy pads
    private List<(EntityUid Entity, CargoPalletComponent Component, TransformComponent PalletXform)> GetCargoPallets(EntityUid gridUid, BuySellType requestType = BuySellType.All)
    {
        _pads.Clear();

        var query = AllEntityQuery<CargoPalletComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var comp, out var compXform))
        {
            if (compXform.ParentUid != gridUid ||
                !compXform.Anchored)
            {
                continue;
            }

            if ((requestType & comp.PalletType) == 0)
            {
                continue;
            }

            _pads.Add((uid, comp, compXform));

        }

        return _pads;
    }

    private List<(EntityUid Entity, CargoPalletComponent Component, TransformComponent Transform)>
        GetFreeCargoPallets(EntityUid gridUid,
            List<(EntityUid Entity, CargoPalletComponent Component, TransformComponent Transform)> pallets)
    {
        _setEnts.Clear();

        List<(EntityUid Entity, CargoPalletComponent Component, TransformComponent Transform)> outList = new();

        foreach (var pallet in pallets)
        {
            var aabb = _lookup.GetAABBNoContainer(pallet.Entity, pallet.Transform.LocalPosition, pallet.Transform.LocalRotation);

            if (_lookup.AnyLocalEntitiesIntersecting(gridUid, aabb, LookupFlags.Dynamic))
                continue;

            outList.Add(pallet);
        }

        return outList;
    }

    #endregion

    #region Station

    //SS220-station-economy begin
    private bool TryGetPalletSaleDeltas(Entity<StationBankAccountComponent> bank,
        HashSet<(EntityUid, OverrideSellComponent?, double)> goods,
        out Dictionary<ProtoId<CargoAccountPrototype>, long> deltas)
    {
        deltas = [];
        var baseDistribution = CreateAccountDistribution(bank);
        foreach (var (_, sellComponent, value) in goods)
        {
            var rounded = Math.Round(value);
            if (!double.IsFinite(rounded) || rounded < 0 || rounded > int.MaxValue)
                return false;

            var distribution = baseDistribution;
            if (sellComponent != null)
            {
                var cut = _lockboxCutEnabled ? bank.Comp.LockboxCut : bank.Comp.PrimaryCut;
                distribution = new Dictionary<ProtoId<CargoAccountPrototype>, double>
                {
                    [sellComponent.OverrideAccount] = cut
                };
                distribution[bank.Comp.PrimaryAccount] = distribution.GetValueOrDefault(bank.Comp.PrimaryAccount) + 1.0 - cut;
            }

            if (!TryAccumulateBankDeltas(deltas, (int) rounded, distribution))
                return false;
        }

        return true;
    }
    //SS220-station-economy end

    private void GetPalletGoods(EntityUid gridUid, bool excludeCash, out HashSet<EntityUid> toSell, out HashSet<(EntityUid, OverrideSellComponent?, double)> goods) //SS220-station-economy
    {
        goods = new HashSet<(EntityUid, OverrideSellComponent?, double)>();
        toSell = new HashSet<EntityUid>();

        foreach (var (palletUid, _, _) in GetCargoPallets(gridUid, BuySellType.Sell))
        {
            // Containers should already get the sell price of their children so can skip those.
            _setEnts.Clear();

            _lookup.GetEntitiesIntersecting(
                palletUid,
                _setEnts,
                LookupFlags.Dynamic | LookupFlags.Sundries);

            foreach (var ent in _setEnts)
            {
                // Dont sell:
                // - anything already being sold
                // - anything anchored (e.g. light fixtures)
                // - anything blacklisted (e.g. players).
                if (toSell.Contains(ent) ||
                    _xformQuery.TryGetComponent(ent, out var xform) &&
                    (xform.Anchored || !CanSell(ent, xform, excludeCash))) //SS220-station-economy
                {
                    continue;
                }

                if (_blacklistQuery.HasComponent(ent))
                    continue;

                var price = _pricing.GetPrice(ent);
                if (!double.IsFinite(price) || price <= 0) //SS220-station-economy
                    continue;
                toSell.Add(ent);
                goods.Add((ent, CompOrNull<OverrideSellComponent>(ent), price));
            }
        }
    }

    private bool CanSell(EntityUid uid, TransformComponent xform, bool excludeCash) //SS220-station-economy
    {
        if (_mobQuery.HasComponent(uid) || IsExcludedCurrency(uid, excludeCash)) //SS220-station-economy
        {
            return false;
        }

        var complete = IsBountyComplete(uid, out var bountyEntities);

        // Recursively check for mobs at any point.
        var children = xform.ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            //SS220-station-economy begin
            if (complete && bountyEntities.Contains(child))
            {
                // A bounty exempts its required entities from the mob rule, not from currency restrictions.
                if (ContainsExcludedCurrency(child, excludeCash))
                    return false;

                continue;
            }
            //SS220-station-economy end

            if (!CanSell(child, _xformQuery.GetComponent(child), excludeCash)) //SS220-station-economy
                return false;
        }

        return true;
    }

    //SS220-station-economy begin
    private bool IsExcludedCurrency(EntityUid uid, bool excludeCash) =>
        HasComp<BankCertificateComponent>(uid) || excludeCash && HasComp<CashComponent>(uid);

    private bool ContainsExcludedCurrency(EntityUid uid, bool excludeCash)
    {
        if (IsExcludedCurrency(uid, excludeCash))
            return true;

        var children = _xformQuery.GetComponent(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (ContainsExcludedCurrency(child, excludeCash))
                return true;
        }

        return false;
    }
    //SS220-station-economy end

    private void OnPalletSale(EntityUid uid, CargoPalletConsoleComponent component, CargoPalletSellMessage args)
    {
        var xform = Transform(uid);

        if (_station.GetOwningStation(uid) is not { } station ||
            !TryComp<StationBankAccountComponent>(station, out var bankAccount))
        {
            return;
        }

        if (xform.GridUid is not { } gridUid)
        {
            _uiSystem.SetUiState(uid,
                CargoPalletConsoleUiKey.Sale,
                new CargoPalletConsoleInterfaceState(0, 0, false));
            return;
        }

        //SS220-station-economy begin
        GetPalletGoods(gridUid, GetBankBalanceLimit(station) != int.MaxValue, out var toSell, out var goods);
        if (toSell.Count == 0)
            return;

        // First commit the complete, prevalidated distribution. Failed sales leave all goods and bounties intact.
        if (!TryGetPalletSaleDeltas((station, bankAccount), goods, out var deltas) ||
            !TryApplyBankDeltas((station, bankAccount), deltas))
        {
            ConsolePopup(args.Actor, Loc.GetString("bank-balance-limit"));
            return;
        }

        var ev = new EntitySoldEvent(toSell, station);
        RaiseLocalEvent(ref ev);
        foreach (var ent in toSell)
            Del(ent);
        //SS220-station-economy end
        _audio.PlayPvs(ApproveSound, uid);
        UpdatePalletConsoleInterface(uid);
    }

    #endregion
}

/// <summary>
/// Event broadcast raised by-ref before it is sold and
/// deleted but after the price has been calculated.
/// </summary>
[ByRefEvent]
public readonly record struct EntitySoldEvent(HashSet<EntityUid> Sold, EntityUid Station);
