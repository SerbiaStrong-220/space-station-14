using Content.Server.Mind;
using Content.Server.SS220.Banking.Components;
using Content.Server.SS220.Banking.Systems;
using Content.Server.Popups;
using Content.Server.Roles;
using Content.Server.Stack;
using Content.Server.Store.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking.Components;
using Content.Shared.Interaction;
using Content.Shared.Roles;
using Content.Shared.SS220.Pirates;
using Content.Shared.Stacks;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Pirates;

public sealed partial class PirateMarketSystem : EntitySystem
{
    private static readonly ProtoId<CurrencyPrototype> PirateCurrency = "PirateCredit";

    [Dependency] private StoreSystem _store = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private RoleSystem _roles = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private BankCertificateSystem _certificates = default!;
    [Dependency] private PopupSystem _popup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<StoreBuyFinishedEvent>(OnStorePurchase);
        SubscribeLocalEvent<PirateMarketConsoleComponent, BoundUIOpenedEvent>(OnUiOpened);
        SubscribeLocalEvent<PirateMarketConsoleComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<PirateMarketConsoleComponent, CurrencyInsertAttemptEvent>(OnCurrencyInsertAttempt);
        SubscribeLocalEvent<PirateMarketConsoleComponent, BoundUserInterfaceMessageAttempt>(OnUiMessageAttempt);
        SubscribeLocalEvent<PirateMarketConsoleComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<CashComponent, AfterInteractEvent>(OnCashAfterInteract);
        SubscribeLocalEvent<BankCertificateComponent, AfterInteractEvent>(OnCertificateAfterInteract);
    }

    private void OnOpenAttempt(Entity<PirateMarketConsoleComponent> market, ref ActivatableUIOpenAttemptEvent args)
    {
        if (CanUseMarket(args.User))
            return;

        args.Cancel();
        if (!args.Silent)
            _popup.PopupEntity(Loc.GetString("pirate-market-access-denied"), market, args.User);
    }

    private void OnCurrencyInsertAttempt(Entity<PirateMarketConsoleComponent> market,
        ref CurrencyInsertAttemptEvent args)
    {
        if (CanUseMarket(args.User))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("pirate-market-access-denied"), market, args.User);
    }

    private void OnCashAfterInteract(Entity<CashComponent> cash, ref AfterInteractEvent args)
    {
        if (args.Handled ||
            !args.CanReach ||
            args.Target is not { } target ||
            !HasComp<PirateMarketConsoleComponent>(target))
        {
            return;
        }

        args.Handled = TryInsertCash(args.User, target, cash.Owner);
    }

    private void OnCertificateAfterInteract(Entity<BankCertificateComponent> certificate, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<PirateMarketConsoleComponent>(target))
            return;

        args.Handled = TryInsertCertificate(args.User, target, certificate.Owner);
    }

    private void OnInteractUsing(Entity<PirateMarketConsoleComponent> market, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<BankCertificateComponent>(args.Used))
            args.Handled = TryInsertCertificate(args.User, market, args.Used);
        else if (HasComp<CashComponent>(args.Used))
            args.Handled = TryInsertCash(args.User, market, args.Used);
    }

    private bool TryInsertCertificate(EntityUid user, EntityUid target, EntityUid certificate)
    {
        if (!TryComp<StoreComponent>(target, out var store))
            return false;

        var insertAttempt = new CurrencyInsertAttemptEvent(user, target, certificate, store);
        RaiseLocalEvent(target, insertAttempt);
        if (insertAttempt.Cancelled)
            return true;

        if (!_certificates.TryRedeemCertificate(certificate, amount =>
            {
                // PirateCredit is FixedPoint2, so the existing market cannot hold an arbitrary int balance.
                var cents = (long) amount * 100;
                var current = store.Balance.GetValueOrDefault(PirateCurrency).Value;
                if (cents > int.MaxValue || current + cents > int.MaxValue)
                    return false;

                return _store.TryAddCurrency(new() { [PirateCurrency] = FixedPoint2.FromCents((int) cents) }, target, store);
            }))
            return false;

        _popup.PopupEntity(Loc.GetString("store-currency-inserted", ("used", certificate), ("target", target)), target, user);
        return true;
    }

    private bool TryInsertCash(EntityUid user, EntityUid target, EntityUid cash)
    {
        if (!TryComp<StoreComponent>(target, out var store) ||
            !TryComp<StackComponent>(cash, out var stack) ||
            stack.Count <= 0)
        {
            return false;
        }

        var insertAttempt = new CurrencyInsertAttemptEvent(user, target, cash, store);
        RaiseLocalEvent(target, insertAttempt);
        if (insertAttempt.Cancelled)
            return true;

        var currency = new Dictionary<string, FixedPoint2>
        {
            [PirateCurrency] = stack.Count,
        };

        if (!_store.TryAddCurrency(currency, target, store))
            return false;

        _stack.SetCount((cash, stack), 0);
        _popup.PopupEntity(Loc.GetString("store-currency-inserted", ("used", cash), ("target", target)),
            target,
            user);
        return true;
    }

    private void OnUiMessageAttempt(Entity<PirateMarketConsoleComponent> market,
        ref BoundUserInterfaceMessageAttempt args)
    {
        if (!args.UiKey.Equals(StoreUiKey.Key) || CanUseMarket(args.Actor))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("pirate-market-access-denied"), market, args.Actor);
    }

    private void OnUiOpened(Entity<PirateMarketConsoleComponent> market, ref BoundUIOpenedEvent args)
    {
        if (!args.UiKey.Equals(StoreUiKey.Key) ||
            !TryComp<StoreComponent>(market, out var store) ||
            !TryGetRule(out var rule))
        {
            return;
        }

        ApplyPurchaseCounts(store, rule.Comp);
        _store.UpdateUserInterface(args.Actor, market, store);
    }

    private void OnStorePurchase(ref StoreBuyFinishedEvent args)
    {
        if (!HasComp<PirateMarketConsoleComponent>(args.StoreUid))
            return;

        var purchaseAmount = args.PurchasedItem.PurchaseAmount;
        if (TryGetRule(out var rule))
        {
            var listingId = new ProtoId<ListingPrototype>(args.PurchasedItem.ID);
            rule.Comp.MarketPurchases.TryGetValue(listingId, out purchaseAmount);
            purchaseAmount++;
            rule.Comp.MarketPurchases[listingId] = purchaseAmount;
        }

        var markets = EntityQueryEnumerator<PirateMarketConsoleComponent, StoreComponent>();
        while (markets.MoveNext(out var market, out _, out var store))
        {
            foreach (var listing in store.FullListingsCatalog)
            {
                if (listing.ID != args.PurchasedItem.ID)
                    continue;

                listing.PurchaseAmount = purchaseAmount;
                _store.UpdateUserInterface(args.User, market, store);
                break;
            }
        }
    }

    private static void ApplyPurchaseCounts(StoreComponent store, PirateGameRuleComponent rule)
    {
        foreach (var listing in store.FullListingsCatalog)
        {
            var listingId = new ProtoId<ListingPrototype>(listing.ID);
            if (rule.MarketPurchases.TryGetValue(listingId, out var purchaseAmount))
                listing.PurchaseAmount = purchaseAmount;
        }
    }

    private bool CanUseMarket(EntityUid user)
    {
        return _mind.TryGetMind(user, out var mind, out _) &&
               _roles.MindHasRole<PirateCrewRoleComponent>(mind);
    }

    private bool TryGetRule(out Entity<PirateGameRuleComponent> rule)
    {
        var query = EntityQueryEnumerator<PirateGameRuleComponent, ActiveGameRuleComponent>();
        if (query.MoveNext(out var uid, out var component, out _))
        {
            rule = (uid, component);
            return true;
        }

        rule = default;
        return false;
    }
}
