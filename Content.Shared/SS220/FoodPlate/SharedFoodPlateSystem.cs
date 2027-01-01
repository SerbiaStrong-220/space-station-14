// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.ActionBlocker;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Utility;

namespace Content.Shared.SS220.FoodPlate;

public sealed partial class SharedFoodPlateSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _items = default!;
    [Dependency] private EntityWhitelistSystem _whitelists = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IngestionSystem _ingestion = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FoodPlateComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<FoodPlateComponent, ContainerIsInsertingAttemptEvent>(OnInsert);
        SubscribeLocalEvent<FoodPlateComponent, ContainerGettingInsertedAttemptEvent>(OnStore);
        SubscribeLocalEvent<FoodPlateComponent, InteractUsingEvent>(OnInteract);
        SubscribeLocalEvent<FoodPlateComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<FoodPlateComponent, AfterInteractEvent>(OnFeed);
        SubscribeLocalEvent<FoodPlateComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<FoodPlateComponent, GetVerbsEvent<AlternativeVerb>>(OnAlternativeVerbs);
    }

    private void OnInit(Entity<FoodPlateComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Contents = _containers.EnsureContainer<Container>(ent, FoodPlateComponent.ContainerId);
    }

    private void OnStore(Entity<FoodPlateComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (ent.Comp.Contents.ContainedEntities.Count > 0 && !_hands.TryGetHand(args.Container.Owner, args.Container.ID, out _))
            args.Cancel();
    }

    private void OnInsert(Entity<FoodPlateComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == FoodPlateComponent.ContainerId && PlacementError(ent, args.EntityUid, args.AssumeEmpty) != null)
            args.Cancel();
    }

    private int Weight(FoodPlateComponent plate, ItemComponent item)
    {
        var weight = _items.GetItemSizeWeight(item.Size);
        return weight >= _items.GetItemSizeWeight(plate.FullSize) ? plate.MaxWeight : weight;
    }

    private int UsedWeight(FoodPlateComponent plate)
    {
        var total = 0;
        foreach (var food in plate.Contents.ContainedEntities)
        {
            if (TryComp<ItemComponent>(food, out var item))
                total += Weight(plate, item);
        }

        return total;
    }

    private string? PlacementError(Entity<FoodPlateComponent> ent, EntityUid food, bool assumeEmpty = false)
    {
        var plate = ent.Comp;
        if (!TryComp<ItemComponent>(food, out var item)
            || !TryComp<PlateableComponent>(food, out var plateable) || !plateable.Enabled
            || _whitelists.IsWhitelistPass(plate.Blacklist, food))
            return "food-plate-invalid";

        if (_containers.TryGetContainingContainer(ent.Owner, out var parent) && !_hands.IsHolding(parent.Owner, ent.Owner))
            return "food-plate-stored";

        if (plate.MaxItemSize is { } limit && _items.GetItemSizeWeight(item.Size) > _items.GetItemSizeWeight(limit))
            return "food-plate-too-large";

        var used = assumeEmpty ? 0 : UsedWeight(plate);
        if ((!assumeEmpty && plate.Contents.ContainedEntities.Count >= plate.MaxItems)
            || used + Weight(plate, item) > plate.MaxWeight)
            return "food-plate-full";

        return null;
    }

    private void OnInteract(Entity<FoodPlateComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<UtensilComponent>(args.Used, out var utensil))
        {
            if (ent.Comp.Contents.ContainedEntities.Count > 0)
                args.Handled = _ingestion.TryUseUtensil(args.User, ent.Comp.Contents.ContainedEntities[^1], (args.Used, utensil));

            return;
        }

        if (!HasComp<PlateableComponent>(args.Used))
            return;

        args.Handled = true;
        if (PlacementError(ent, args.Used) is { } error)
        {
            _popup.PopupClient(Loc.GetString(error), ent, args.User);
            return;
        }

        _hands.TryDropIntoContainer(args.User, args.Used, ent.Comp.Contents);
    }

    private void OnUse(Entity<FoodPlateComponent> ent, ref UseInHandEvent args)
    {
        if (!args.Handled && ent.Comp.Contents.ContainedEntities.Count > 0)
            args.Handled = _ingestion.TryIngest(args.User, ent.Comp.Contents.ContainedEntities[^1]);
    }

    private void OnFeed(Entity<FoodPlateComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<MobStateComponent>(target)
            || ent.Comp.Contents.ContainedEntities.Count == 0)
            return;

        args.Handled = _ingestion.TryIngest(args.User, target, ent.Comp.Contents.ContainedEntities[^1]);
    }

    private void OnAlternativeVerbs(Entity<FoodPlateComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Contents.ContainedEntities.Count == 0)
            return;

        var eatPriority = AddEatVerb(ent, ref args);
        AddEjectVerbs(ent, ref args, Math.Max(1, (eatPriority ?? 0) + 1));
    }

    private int? AddEatVerb(Entity<FoodPlateComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var foods = ent.Comp.Contents.ContainedEntities;
        var user = args.User;
        var food = foods[^1];
        if (food == user || _ingestion.GetEdibleType(food) is not { } edibleType)
            return null;

        if (!_ingestion.TryGetIngestionVerb(user, food, edibleType, out var verb))
            return null;

        var act = verb.Act;
        verb.Act = () =>
        {
            if (foods.Count > 0 && foods[^1] == food && _interaction.InRangeAndAccessible(user, ent.Owner))
                act?.Invoke();
        };

        args.Verbs.Add(verb);
        return verb.Priority;
    }

    private void AddEjectVerbs(Entity<FoodPlateComponent> ent, ref GetVerbsEvent<AlternativeVerb> args, int basePriority)
    {
        if (args.Hands == null)
            return;

        var foods = ent.Comp.Contents.ContainedEntities;
        var user = args.User;
        for (var i = 0; i < foods.Count; i++)
        {
            var food = foods[i];
            if (!_actionBlocker.CanPickup(user, food))
                continue;

            args.Verbs.Add(new AlternativeVerb
            {
                Category = VerbCategory.Eject,
                IconEntity = GetNetEntity(food),
                Text = Identity.Name(food, EntityManager),
                Priority = basePriority + i,
                Act = () =>
                {
                    if (!ent.Comp.Contents.Contains(food) || !_interaction.InRangeAndAccessible(user, ent.Owner))
                        return;

                    if (!_actionBlocker.CanPickup(user, food, showPopup: true))
                        return;

                    if (_containers.Remove(food, ent.Comp.Contents))
                        _hands.PickupOrDrop(user, food);
                },
            });
        }
    }

    private void OnExamine(Entity<FoodPlateComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var foods = ent.Comp.Contents.ContainedEntities;
        if (foods.Count == 0)
            return;

        var counts = new Dictionary<string, int>();
        foreach (var food in foods)
        {
            var name = Identity.Name(food, EntityManager);
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }

        using (args.PushGroup(nameof(FoodPlateComponent)))
        {
            args.PushMarkup(Loc.GetString("food-plate-examine-contents"));
            foreach (var (name, count) in counts)
            {
                args.PushMarkup(Loc.GetString("food-plate-examine-entry",
                    ("food", FormattedMessage.EscapeText(name)),
                    ("count", count)));
            }
        }
    }
}
