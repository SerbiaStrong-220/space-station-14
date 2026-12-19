// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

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
    [Dependency] private SharedLanguageSystem _language = default!;
    [Dependency] private SharedContainerSystem _container = default!;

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

        RefreshKeyLanguages(wearer.Value, args.Container.Owner);
    }

    private void OnKeyRemoved(Entity<LanguageEncryptionKeyComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.ID != EncryptionKeyHolderComponent.KeyContainerName)
            return;

        if (!TryGetWearer(args.Container.Owner, out var wearer))
            return;

        RefreshKeyLanguages(wearer.Value, args.Container.Owner);
    }

    private void OnEquipped(GotEquippedEvent args)
    {
        if (!HasComp<HeadsetComponent>(args.Equipment))
            return;

        RefreshKeyLanguages(args.EquipTarget, args.Equipment);
    }

    private void OnUnequipped(GotUnequippedEvent args)
    {
        if (!HasComp<HeadsetComponent>(args.Equipment))
            return;

        RefreshKeyLanguages(args.EquipTarget);
    }

    private void OnHolderMindAdded(Entity<EncryptionKeyHolderComponent> ent, ref MindAddedMessage args)
    {
        RefreshKeyLanguages(ent.Owner);
    }

    private void RefreshKeyLanguages(EntityUid wearer, EntityUid? changedHolder = null)
    {
        if (!TryComp<LanguageComponent>(wearer, out var langComp))
            return;

        var languages = new HashSet<ProtoId<LanguagePrototype>>();
        CollectKeyLanguages(wearer, languages);

        if (changedHolder is { } holder && holder != wearer)
            CollectKeyLanguages(holder, languages);

        _language.SetEncryptionKeyLanguages((wearer, langComp), languages);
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
