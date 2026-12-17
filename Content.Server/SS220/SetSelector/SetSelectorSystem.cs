// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.SS220.SetSelector;
using Content.Shared.Storage;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.SetSelector;

/// <summary>
/// Spawns the sets chosen in <see cref="SetSelectorComponent"/> once the selection is approved.
/// </summary>
public sealed partial class SetSelectorSystem : SharedSetSelectorSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SetSelectorComponent, SetSelectorApproveMessage>(OnApprove);
    }

    private void OnApprove(Entity<SetSelectorComponent> selector, ref SetSelectorApproveMessage args)
    {
        if (TerminatingOrDeleted(selector) || EntityManager.IsQueuedForDeletion(selector)
            || !Equals(args.UiKey, SetSelectorUIKey.Key)
            || !UI.IsUiOpen(selector.Owner, SetSelectorUIKey.Key, args.Actor)
            || !_interaction.InRangeAndAccessible(args.Actor, selector.Owner, UI.GetUiRange(selector.Owner, SetSelectorUIKey.Key))
            || !HasAccess(selector.Owner, args.Actor))
        {
            return;
        }

        var sets = ResolveSelection(selector.Comp, args.SelectedSets);
        if (sets == null)
        {
            _popup.PopupEntity(Loc.GetString("set-selector-approve-failed"), selector, args.Actor);
            return;
        }

        QueueDel(selector);
        UI.CloseUi(selector.Owner, SetSelectorUIKey.Key);

        EntityUid? spawnedStorage = null;
        if (selector.Comp.SpawnedStoragePrototype is { } storageProto)
            spawnedStorage = SpawnNextToOrDrop(storageProto, selector);

        foreach (var set in sets)
        {
            foreach (var item in set.Content)
            {
                if (spawnedStorage is { } storage)
                    SpawnInContainerOrDrop(item, storage, StorageComponent.ContainerId);
                else
                    SpawnNextToOrDrop(item, selector);
            }
        }

        if (spawnedStorage is { } spawned)
        {
            if (_hands.IsHolding(args.Actor, selector.Owner))
                _hands.TryDrop(args.Actor, selector.Owner, checkActionBlocker: false, doDropInteraction: false, suppressDropSound: true);

            _hands.TryPickupAnyHand(args.Actor, spawned);
        }

        _audio.PlayPvs(selector.Comp.ApproveSound, Transform(selector.Owner).Coordinates);
    }

    private List<SelectableSetPrototype>? ResolveSelection(SetSelectorComponent selector, ProtoId<SelectableSetPrototype>[]? selection)
    {
        if (selection == null || selection.Length != selector.MaxSelectedSets)
            return null;

        var sets = new List<SelectableSetPrototype>(selection.Length);
        foreach (var id in selection)
        {
            if (!selector.PossibleSets.Contains(id) || !_proto.TryIndex(id, out var set) || sets.Contains(set))
                return null;

            sets.Add(set);
        }

        return sets;
    }
}
