// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind.Components;
using Content.Shared.Radio.Components;
using Content.Shared.SS220.Language.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using System.Diagnostics.CodeAnalysis;

namespace Content.Shared.SS220.Language.Systems;

public sealed partial class LanguageEncryptionKeySystem : EntitySystem
{
    [Dependency] private LanguageManager _languageManager = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LanguageEncryptionKeyComponent, EntGotInsertedIntoContainerMessage>(OnKeyInserted);
        SubscribeLocalEvent<LanguageEncryptionKeyComponent, EntGotRemovedFromContainerMessage>(OnKeyRemoved);

        SubscribeLocalEvent<GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<GotUnequippedEvent>(OnUnequipped);

        SubscribeLocalEvent<EncryptionKeyHolderComponent, MindAddedMessage>(OnHolderMindAdded);
    }

    private void OnKeyInserted(Entity<LanguageEncryptionKeyComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != EncryptionKeyHolderComponent.KeyContainerName)
            return;

        if (!TryGetWearer(args.Container.Owner, out var wearer))
            return;

        RefreshKeyLanguages(wearer.Value);
    }

    private void OnKeyRemoved(Entity<LanguageEncryptionKeyComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.ID != EncryptionKeyHolderComponent.KeyContainerName)
            return;

        if (!TryGetWearer(args.Container.Owner, out var wearer))
            return;

        RefreshKeyLanguages(wearer.Value);
    }

    private void OnEquipped(GotEquippedEvent args)
    {
        if (!TryComp<HeadsetComponent>(args.Equipment, out var headset) ||
            !args.SlotFlags.HasFlag(headset.RequiredSlot))
        {
            return;
        }

        RefreshKeyLanguages(args.EquipTarget);
    }

    private void OnUnequipped(GotUnequippedEvent args)
    {
        if (!TryComp<HeadsetComponent>(args.Equipment, out var headset) ||
            !args.SlotFlags.HasFlag(headset.RequiredSlot))
        {
            return;
        }

        RefreshKeyLanguages(args.EquipTarget);
    }

    private void OnHolderMindAdded(Entity<EncryptionKeyHolderComponent> ent, ref MindAddedMessage args)
    {
        RefreshKeyLanguages(ent.Owner);
    }

    private void RefreshKeyLanguages(EntityUid wearer)
    {
        if (!TryComp<LanguageComponent>(wearer, out var langComp))
            return;

        var languages = new HashSet<ProtoId<LanguagePrototype>>();
        CollectKeyLanguages(wearer, languages);

        var slots = _inventory.GetSlotEnumerator(wearer);
        while (slots.NextItem(out var item, out var slot))
        {
            if (!TryComp<HeadsetComponent>(item, out var headset))
                continue;

            if (!slot.SlotFlags.HasFlag(headset.RequiredSlot))
                continue;

            CollectKeyLanguages(item, languages);
        }

        SetEncryptionKeyLanguages((wearer, langComp), languages);
    }

    /// <summary>
    /// Replaces languages granted by encryption keys. They allow the entity to understand but not speak them.
    /// </summary>
    private void SetEncryptionKeyLanguages(Entity<LanguageComponent> ent, IEnumerable<ProtoId<LanguagePrototype>> languageIds)
    {
        HashSet<ProtoId<LanguagePrototype>> languages = [];
        foreach (var languageId in languageIds)
        {
            if (_languageManager.TryGetLanguageById(languageId, out _))
                languages.Add(languageId);
        }

        if (ent.Comp.EncryptionKeyLanguages.SetEquals(languages))
            return;

        ent.Comp.EncryptionKeyLanguages.Clear();
        ent.Comp.EncryptionKeyLanguages.UnionWith(languages);
        Dirty(ent);
    }

    private void CollectKeyLanguages(EntityUid holderUid, HashSet<ProtoId<LanguagePrototype>> languages)
    {
        if (!_container.TryGetContainer(holderUid, EncryptionKeyHolderComponent.KeyContainerName, out var container))
            return;

        foreach (var key in container.ContainedEntities)
        {
            if (TryComp<LanguageEncryptionKeyComponent>(key, out var langKey))
                languages.UnionWith(langKey.Languages);
        }
    }

    private bool TryGetWearer(EntityUid holderUid, [NotNullWhen(true)] out EntityUid? wearer)
    {
        wearer = null;

        if (TryComp<HeadsetComponent>(holderUid, out var headset))
        {
            if (!headset.IsEquipped)
                return false;

            wearer = Transform(holderUid).ParentUid;
            return wearer.Value.IsValid();
        }

        if (!HasComp<LanguageComponent>(holderUid))
            return false;

        wearer = holderUid;
        return true;
    }
}
