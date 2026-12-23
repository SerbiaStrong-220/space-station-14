// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Lathe.Components;
using Content.Server.Materials;
using Content.Server.SS220.Lathe.Components;
using Content.Shared.Construction;
using Content.Shared.Database;
using Content.Shared.Lathe;
using Content.Shared.Research.Prototypes;
using Content.Shared.SS220.Lathe.Components;
using Content.Shared.SS220.Lathe.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.Lathe;

public sealed partial class LatheSystem
{
    private static readonly TimeSpan OrderOfferLifetime = TimeSpan.FromSeconds(30);

    private void InitializeOrderConfirmation()
    {
        SubscribeLocalEvent<LatheComponent, LatheOrderRequestMessage>(OnOrderRequest);
        SubscribeLocalEvent<LatheComponent, LatheOrderConfirmMessage>(OnOrderConfirmed);
        SubscribeLocalEvent<LatheComponent, MachineDeconstructedEvent>(OnLatheDeconstructed,
            before: new[] { typeof(MaterialStorageSystem) });
    }

    private void OnOrderRequest(Entity<LatheComponent> ent, ref LatheOrderRequestMessage args)
    {
        if (!TryPrepareOrder(ent, args.Actor, args.Recipe, args.Quantity, out var offer))
            return;

        _uiSys.ServerSendUiMessage(ent.Owner, LatheUiKey.Key, offer, args.Actor);
    }

    /// <summary>
    /// Captures an unpaid offer on the operator. A later request replaces, rather than duplicates, that offer.
    /// </summary>
    public bool TryPrepareOrder(Entity<LatheComponent> ent, EntityUid actor, string recipeId, int quantity,
        out LatheOrderOfferMessage offer)
    {
        offer = default!;
        if (!HasComp<LatheOrderConfirmationComponent>(ent) || quantity <= 0 || quantity > MaxItemsPerRequest ||
            !_proto.TryIndex(recipeId, out LatheRecipePrototype? recipe) || !CanProduce(ent, recipe, quantity, ent.Comp))
            return false;

        var pending = EnsureComp<LathePendingOrderComponent>(actor);
        pending.Lathe = ent;
        pending.Recipe = recipe.ID;
        pending.Quantity = quantity;
        pending.Token = Guid.NewGuid();
        pending.Expires = _timing.CurTime + OrderOfferLifetime;
        pending.Materials.Clear();
        foreach (var (material, amount) in GetAdjustedAmount(ent.Comp, recipe))
            pending.Materials[material] = amount;
        offer = new LatheOrderOfferMessage(pending.Token, pending.Recipe, quantity, new(pending.Materials));
        return true;
    }

    private void OnOrderConfirmed(Entity<LatheComponent> ent, ref LatheOrderConfirmMessage args)
    {
        TryConfirmOrder(ent, args.Actor, args.Token);
    }

    /// <summary>
    /// Consumes a one-shot offer before charging. Changed prices, expired offers and replays cannot create an order.
    /// </summary>
    public bool TryConfirmOrder(Entity<LatheComponent> ent, EntityUid actor, Guid token)
    {
        if (!HasComp<LatheOrderConfirmationComponent>(ent) ||
            !TryComp<LathePendingOrderComponent>(actor, out var pending) ||
            pending.Lathe != ent.Owner || pending.Token != token)
            return false;

        pending.Lathe = null;
        if (_timing.CurTime >= pending.Expires || !_proto.Resolve(pending.Recipe, out var recipe))
            return false;

        foreach (var (material, amount) in GetAdjustedAmount(ent.Comp, recipe))
        {
            if (pending.Materials.TryGetValue(material, out var quoted) && quoted == amount)
                continue;
            _popup.PopupEntity(Loc.GetString("lathe-order-price-changed"), ent, actor);
            return false;
        }
        return QueueRecipeForActor(ent, recipe, pending.Quantity, actor);
    }

    private bool QueueRecipeForActor(Entity<LatheComponent> ent, LatheRecipePrototype recipe, int quantity, EntityUid actor)
    {
        var accepted = TryAddToQueue(ent, recipe, quantity, ent.Comp, actor);
        if (accepted)
            _adminLogger.Add(LogType.Action, LogImpact.Low,
                $"{ToPrettyString(actor):player} queued {quantity} {GetRecipeName(recipe)} at {ToPrettyString(ent):lathe}");
        TryStartProducing(ent, ent.Comp);
        UpdateUserInterfaceState(ent, ent.Comp);
        return accepted;
    }

    private void OnLatheDeconstructed(Entity<LatheComponent> ent, ref MachineDeconstructedEvent args)
    {
        if (!HasComp<LatheOrderConfirmationComponent>(ent))
            return;

        foreach (var batch in ent.Comp.Queue)
            RefundBatch(ent, ent.Comp, batch);
        ent.Comp.Queue.Clear();
        AbortProduction(ent, ent.Comp);
    }

    private bool TryPauseProduction(EntityUid uid, LatheComponent lathe)
    {
        if (!HasComp<LatheOrderConfirmationComponent>(uid))
            return false;
        if (lathe.CurrentRecipe == null || !TryComp<LatheProducingComponent>(uid, out var producing) || producing.ProductionPaused)
            return true;

        producing.ProductionLength = TimeSpan.FromSeconds(Math.Max(0,
            (producing.ProductionLength - (_timing.CurTime - producing.StartTime)).TotalSeconds));
        producing.ProductionPaused = true;
        UpdateRunningAppearance(uid, false);
        return true;
    }

    private bool TryResumeProduction(EntityUid uid, LatheComponent lathe)
    {
        if (!HasComp<LatheOrderConfirmationComponent>(uid) || !TryComp<LatheProducingComponent>(uid, out var producing) ||
            !producing.ProductionPaused || lathe.CurrentRecipe == null)
            return false;

        producing.ProductionPaused = false;
        producing.StartTime = _timing.CurTime;
        if (TryComp<LatheHeatProducingComponent>(uid, out var heat))
            heat.NextSecond = _timing.CurTime;
        UpdateRunningAppearance(uid, true);
        UpdateUserInterfaceState(uid, lathe);
        return true;
    }
}
