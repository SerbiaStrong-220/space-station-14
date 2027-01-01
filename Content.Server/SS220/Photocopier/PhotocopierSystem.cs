// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.SS220.Photocopier.Forms;
using Content.Shared.Chat;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.SS220.ButtScan;
using Content.Shared.SS220.Photocopier;
using Content.Shared.SS220.ShapeCollisionTracker;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using System.Diagnostics.CodeAnalysis;

namespace Content.Server.SS220.Photocopier;

public sealed partial class PhotocopierSystem : EntitySystem
{
    [Dependency] private IEntitySystemManager _sysMan = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private UserInterfaceSystem _userInterface = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private DamageableSystem _damageableSystem = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedContainerSystem _containerSystem = default!;

    private FormManager? _specificFormManager;
    private readonly ISawmill _sawmill = Logger.GetSawmill("photocopier");

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        _specificFormManager = _sysMan.GetEntitySystem<FormManager>();

        SubscribeLocalEvent<PhotocopierComponent, ComponentInit>(OnComponentInit);
        SubscribeLocalEvent<PhotocopierComponent, ComponentRemove>(OnComponentRemove);
        SubscribeLocalEvent<PhotocopierComponent, EntInsertedIntoContainerMessage>(OnItemSlotChanged);
        SubscribeLocalEvent<PhotocopierComponent, EntRemovedFromContainerMessage>(OnItemSlotChanged);
        SubscribeLocalEvent<PhotocopierComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<PhotocopierComponent, ShapeCollisionTrackerUpdatedEvent>(OnCollisionChanged);
        SubscribeLocalEvent<PhotocopierComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ActivePhotocopierComponent, ComponentShutdown>(OnActiveShutdown);

        // UI
        SubscribeLocalEvent<PhotocopierComponent, AfterActivatableUIOpenEvent>(OnToggleInterface);
        SubscribeLocalEvent<PhotocopierComponent, PhotocopierPrintMessage>(OnPrintButtonPressed);
        SubscribeLocalEvent<PhotocopierComponent, PhotocopierCopyMessage>(OnCopyButtonPressed);
        SubscribeLocalEvent<PhotocopierComponent, PhotocopierStopMessage>(OnStopButtonPressed);
        SubscribeLocalEvent<PhotocopierComponent, ExaminedEvent>(OnExamine);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (Count<ActivePhotocopierComponent>() == 0)
            return;

        var query = EntityQueryEnumerator<ActivePhotocopierComponent, PhotocopierComponent, ApcPowerReceiverComponent>();
        while (query.MoveNext(out var uid, out var active, out var photocopier, out var receiver))
        {
            if (!receiver.Powered)
                continue;

            ProcessPrinting(uid, frameTime, photocopier, active);
            DeactivateIfIdle(uid, active);
        }
    }

    /// <summary>
    /// Tries to get toner cartridge from toner cartridge slot of specified component
    /// </summary>
    private bool TryGetTonerCartridge(
        PhotocopierComponent component,
        [NotNullWhen(true)] out TonerCartridgeComponent? tonerCartridgeComponent)
    {
        var tonerSlotItem = component.TonerSlot.Item;
        if (tonerSlotItem is not null)
            return TryComp(tonerSlotItem, out tonerCartridgeComponent);

        tonerCartridgeComponent = null;
        return false;
    }

    #region EventListeners

    private void OnComponentInit(Entity<PhotocopierComponent> ent, ref ComponentInit args)
    {
        _itemSlots.AddItemSlot(ent, PhotocopierComponent.PaperSlotId, ent.Comp.PaperSlot);
        _itemSlots.AddItemSlot(ent, PhotocopierComponent.TonerSlotId, ent.Comp.TonerSlot);
        TryUpdateVisualState(ent);
    }

    private void OnComponentRemove(Entity<PhotocopierComponent> ent, ref ComponentRemove args)
    {
        _itemSlots.RemoveItemSlot(ent, ent.Comp.PaperSlot);
        _itemSlots.RemoveItemSlot(ent, ent.Comp.TonerSlot);
    }

    private void OnShutdown(Entity<PhotocopierComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.EntityOnTop = null;
        ent.Comp.HumanoidProfileOnTop = null;
        if (TryComp<ActivePhotocopierComponent>(ent, out var active))
        {
            StopPrintingSound(active, _audio);
            if (!TerminatingOrDeleted(ent))
                RemComp(ent, active);
        }
    }

    private void OnActiveShutdown(Entity<ActivePhotocopierComponent> ent, ref ComponentShutdown args)
    {
        StopPrintingSound(ent.Comp, _audio);
        if (TerminatingOrDeleted(ent) || !TryComp<PhotocopierComponent>(ent, out var photocopier) ||
            photocopier.LifeStage >= ComponentLifeStage.Stopping)
        {
            return;
        }

        // Ordinary idle removal needs no additional UI work. If the active state is
        // explicitly removed during a job, cancel it and release the paper slot.
        if (ent.Comp.CopiesQueued <= 0 && ent.Comp.PrintingTimeRemaining <= 0 &&
            ent.Comp.ManualButtBurnAnimationRemainingTime == null && !photocopier.PaperSlot.Locked)
        {
            return;
        }

        ResetState(ent, photocopier, ent.Comp);
        ent.Comp.ManualButtBurnAnimationRemainingTime = null;
        UpdateUserInterface(ent, photocopier);
        TryUpdateVisualState(ent, photocopier);
    }

    private void OnCollisionChanged(Entity<PhotocopierComponent> ent, ref ShapeCollisionTrackerUpdatedEvent args)
    {
        if (ent.Comp.EntityOnTop is { } currentEntity &&
            ent.Comp.HumanoidProfileOnTop is not null &&
            args.Colliding.Contains(currentEntity) &&
            !Deleted(currentEntity))
        {
            return;
        }

        ent.Comp.EntityOnTop = null;
        ent.Comp.HumanoidProfileOnTop = null;

        foreach (var otherEntity in args.Colliding)
        {
            if (!TryComp<HumanoidProfileComponent>(otherEntity, out var humanoidAppearance))
                continue;

            ent.Comp.HumanoidProfileOnTop = humanoidAppearance;
            ent.Comp.EntityOnTop = otherEntity;
            break;
        }

        UpdateUserInterface(ent);
    }

    private void OnToggleInterface(Entity<PhotocopierComponent> ent, ref AfterActivatableUIOpenEvent args)
    {
        UpdateUserInterface(ent);
    }

    private void OnExamine(Entity<PhotocopierComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.PaperSlot.Item is null)
            return;

        args.PushText(Loc.GetString("photocopier-examine-scan-got-item"));
    }

    private void OnItemSlotChanged(EntityUid uid, PhotocopierComponent component, ContainerModifiedMessage args)
    {
        switch (args.Container.ID)
        {
            // Paper slot: Manually play paper insert sound, so it can be stopped if power is lost
            case PhotocopierComponent.PaperSlotId:
                if (component.PaperSlot.Item is not null && this.IsPowered(uid, EntityManager))
                    _audio.PlayPvs(component.PaperInsertSound, uid);
                break;

            // Toner slot: Stop printing if toner cartridge is yoinked
            case PhotocopierComponent.TonerSlotId when component.TonerSlot.Item is null:
                StopPrinting(uid, component, false);
                break;
        }

        UpdateUserInterface(uid, component);
        TryUpdateVisualState(uid, component);
    }

    private void OnPowerChanged(Entity<PhotocopierComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered)
        {
            if (TryComp<ActivePhotocopierComponent>(ent, out var active))
                active.ManualButtBurnAnimationRemainingTime = null;

            StopPrinting(ent, ent.Comp, false);
        }

        TryUpdateVisualState(ent, ent.Comp);
    }

    private void OnCopyButtonPressed(Entity<PhotocopierComponent> ent, ref PhotocopierCopyMessage args)
    {
        if (!ent.Comp.Initialized || args.Amount <= 0)
            return;

        if (TryComp<ActivePhotocopierComponent>(ent, out var existing) && existing.CopiesQueued > 0)
            return;

        if (!TryGetTonerCartridge(ent.Comp, out var tonerCartridge) || tonerCartridge.Charges <= 0)
            return;

        // Prioritize inserted paper over butt
        if (TryQueueCopySlot(ent, ent.Comp, args.Amount))
            return;

        if (ent.Comp.EntityOnTop is not { } entityOnTop ||
            ent.Comp.HumanoidProfileOnTop is not { } humanoidAppearanceOnTop ||
            Deleted(entityOnTop))
            return;

        TryQueueCopyPhysicalButt(ent, ent.Comp, humanoidAppearanceOnTop, args.Amount);
        if (ent.Comp.BurnsButts)
            BurnButt(entityOnTop, ent, ent.Comp);
    }

    private void OnPrintButtonPressed(Entity<PhotocopierComponent> ent, ref PhotocopierPrintMessage args)
    {
        if (!ent.Comp.Initialized || args.Amount <= 0)
            return;

        if (_specificFormManager is null)
            return;

        if (TryComp<ActivePhotocopierComponent>(ent, out var existing) && existing.CopiesQueued > 0)
            return;

        if (!TryGetTonerCartridge(ent.Comp, out var tonerCartridge) || tonerCartridge.Charges <= 0)
            return;

        var formToCopy = _specificFormManager.TryGetFormFromDescriptor(args.Descriptor);
        if (formToCopy is null)
            return;

        FormToDataToCopy(formToCopy, out var dataToCopy, out var metaDataToCopy);
        var active = EnsureComp<ActivePhotocopierComponent>(ent);
        active.DocumentsToCopy.Add(new(dataToCopy, metaDataToCopy));
        StartPrinting(ent, ent.Comp, active, PhotocopierState.Copying, args.Amount);
    }

    private void OnStopButtonPressed(Entity<PhotocopierComponent> ent, ref PhotocopierStopMessage args)
    {
        StopPrinting(ent, ent.Comp);
    }

    #endregion

    private bool IsHumanoidOnTop(PhotocopierComponent component)
    {
        return component.HumanoidProfileOnTop is not null &&
               component.EntityOnTop is { } entityOnTop &&
               !Deleted(entityOnTop);
    }

    /// <summary>
    /// Locks/unlocks contraband forms by adding them to available form collections hashset.
    /// Used by PhotocopierSusFormsWireAction.
    /// </summary>
    /// <param name="uid">EntityUid of photocopier entity</param>
    /// <param name="component">PhotocopierComponent to lock/unlock contraband at</param>
    /// <param name="unlocked">To add contraband or to remove?</param>
    public void SetContrabandFormsUnlocked(EntityUid uid, PhotocopierComponent component, bool unlocked)
    {
        foreach (var collection in component.ContrabandFormCollections)
        {
            if (unlocked)
                component.FormCollections.Add(collection);
            else
                component.FormCollections.Remove(collection);
        }

        component.SusFormsUnlocked = unlocked;
        UpdateUserInterface(uid, component);
    }

    /// <summary>
    /// Tries to burn the butt of an entity on top of the specified photocopier.
    /// Has a cooldown, regardless if there is an entity on top.
    /// Also plays the animation and sound effect regardless if there is an entity on top.
    /// </summary>
    public void TryManuallyBurnButtOnTop(EntityUid uid, PhotocopierComponent component)
    {
        var active = EnsureComp<ActivePhotocopierComponent>(uid);
        if (active.ManualButtBurnAnimationRemainingTime > 0)
            return;

        active.ManualButtBurnAnimationRemainingTime = component.ManualButtBurnDuration;
        TryUpdateVisualState(uid, component);

        if (component.EntityOnTop is not { } entityOnTop)
        {
            // play the sound regardless to catch the user's attention,. Will otherwise be done by BurnButt method.
            _audio.PlayPvs(component.ButtDamageSound, uid);
            return;
        }

        BurnButt(entityOnTop, uid, component);
    }

    /// <summary>
    /// Makes the photocopier burn the butt of a mob.
    /// </summary>
    /// <param name="mobUid">UID of mob, whose but to burn</param>
    /// <param name="photocopierUid">UID of photocopier that tries to burn a butt</param>
    /// <param name="component">Component of photocopier that burns.</param>
    private void BurnButt(EntityUid mobUid, EntityUid photocopierUid, PhotocopierComponent component)
    {
        if (component.ButtDamage is null)
            return;

        // TODO LATER: Когда добавим куклу нужно сделать так чтоб дамаг шел в гроин
        if (!TryComp<DamageableComponent>(mobUid, out var damageable))
            return;

        var dealtDamage = _damageableSystem.TryChangeDamage(
            (mobUid, damageable), component.ButtDamage, false, false, photocopierUid);

        _audio.PlayPvs(component.ButtDamageSound, photocopierUid);

        if (!dealtDamage)
            return;

        _chat.TryEmoteWithChat(mobUid, "Scream", ChatTransmitRange.GhostRangeLimit);
        _popup.PopupEntity(Loc.GetString("photocopier-popup-butt-burn"), photocopierUid, PopupType.SmallCaution);
    }

    /// <summary>
    /// Queues copy operation to copy an ass of specified HumanoidAppearanceComponent.
    /// Causes photocopier to check for HumanoidAppearanceComponents on top of it every tick.
    /// </summary>
    private void TryQueueCopyPhysicalButt(
        EntityUid uid,
        PhotocopierComponent component,
        HumanoidProfileComponent humanoidAppearance,
        int amount)
    {
        if (!TryGetTonerCartridge(component, out var tonerCartridge) || tonerCartridge.Charges <= 0)
            return;

        if (!_prototypeManager.TryIndex<SpeciesPrototype>(humanoidAppearance.Species, out var speciesPrototype))
            return;

        if(!component.BurnsButts)
            _popup.PopupEntity(Loc.GetString("photocopier-popup-butt-scan"), uid);

        var dataToCopy = new Dictionary<Type, IPhotocopiedComponentData>();
        var metaDataToCopy = new PhotocopyableMetaData() { PrototypeId = "ButtScan" };

        var buttScanData = new ButtScanPhotocopiedData() { ButtTexturePath = speciesPrototype.ButtScanTexture };
        dataToCopy.Add(typeof(ButtScanComponent), buttScanData);

        var active = EnsureComp<ActivePhotocopierComponent>(uid);
        active.DocumentsToCopy.Add(new(dataToCopy, metaDataToCopy));
        if (StartPrinting(uid, component, active, PhotocopierState.Copying, amount))
        {
            active.IsCopyingPhysicalButt = true;
            active.ButtSpecies = humanoidAppearance.Species;
        }
    }

    /// <summary>
    /// Caches data of item in paper slot and queues copy operation
    /// </summary>
    private bool TryQueueCopySlot(EntityUid uid, PhotocopierComponent component, int amount)
    {
        if (component.PaperSlot.Item is not { } copyEntity)
            return false;

        ActivePhotocopierComponent? active = null;
        if ((!TryComp<ContainerManagerComponent>(copyEntity, out var containerManager) ||
            !TryQueueCopyContainer(uid, containerManager, copyEntity, ref active)) &&
            !TryQueueSingleDocumentEntity(uid, copyEntity, ref active))
        {
            return false;
        }

        StartPrinting(uid, component, active!, PhotocopierState.Copying, amount);
        return true;
    }

    private bool TryQueueCopyContainer(EntityUid uid, ContainerManagerComponent containerManager, EntityUid copyEntity,
        ref ActivePhotocopierComponent? active)
    {
        var isAny = false;
        foreach (var container in _containerSystem.GetAllContainers(copyEntity, containerManager))
        {
            foreach (var entity in container.ContainedEntities)
            {
                isAny |= TryQueueSingleDocumentEntity(uid, entity, ref active);
            }
        }
        return isAny;
    }

    private bool TryQueueSingleDocumentEntity(EntityUid uid, EntityUid copyEntity, ref ActivePhotocopierComponent? active)
    {
        if (!TryGetPhotocopyableMetaData(copyEntity, out var metaData))
            return false;
        var dataToCopy = GetDataToCopyFromEntity(copyEntity);
        if (dataToCopy.Count == 0)
            return false;
        active ??= EnsureComp<ActivePhotocopierComponent>(uid);
        active.DocumentsToCopy.Add(new(dataToCopy, metaData));
        return true;
    }

    /// <summary>
    /// Does everything that ResetState does, plus stops sound.
    /// Effectively equal to pressing a stop button.
    /// </summary>
    private void StopPrinting(EntityUid uid, PhotocopierComponent component, bool updateVisualsAndUi = true)
    {
        if (TryComp<ActivePhotocopierComponent>(uid, out var active))
        {
            ResetState(uid, component, active);
            StopPrintingSound(active, _audio);
            DeactivateIfIdle(uid, active);
        }
        else
        {
            _itemSlots.SetLock(uid, component.PaperSlot, false);
        }

        if (updateVisualsAndUi)
        {
            UpdateUserInterface(uid, component);
            TryUpdateVisualState(uid, component);
        }
    }

    private bool StartPrinting(
        EntityUid uid,
        PhotocopierComponent component,
        ActivePhotocopierComponent active,
        PhotocopierState state,
        int amount)
    {
        if (amount <= 0)
            return false;
        if (active.DocumentsToCopy.Count == 0)
            return false;

        active.State = state;
        active.CopiesQueued = Math.Clamp(amount, 0, component.MaxQueueLength);

        if (state == PhotocopierState.Copying)
            _itemSlots.SetLock(uid, component.PaperSlot, true);

        return true;
    }

    /// <summary>
    /// Stops the active job and clears queue. Resets cached data. Unlocks the paper slot.
    /// </summary>
    private void ResetState(EntityUid uid, PhotocopierComponent component, ActivePhotocopierComponent active)
    {
        active.CopiesQueued = 0;
        active.PrintingTimeRemaining = 0;
        active.CurrentDocumentIndex = 0;
        active.CurrentDocumentCopyIndex = 0;
        active.DocumentsToCopy.Clear();
        active.ButtSpecies = null;
        active.State = PhotocopierState.Idle;
        active.IsCopyingPhysicalButt = false;

        _itemSlots.SetLock(uid, component.PaperSlot, false);
    }

    /// <summary>
    /// A copier only needs per-tick processing while a job, manual burn timer or printing sound is active.
    /// </summary>
    private void DeactivateIfIdle(EntityUid uid, ActivePhotocopierComponent active)
    {
        // Preserve the last printing sound until its normal end, so power loss or Stop
        // can still cancel it even if the final paper has already been produced.
        if (!active.Deleted && active.CopiesQueued <= 0 && active.PrintingTimeRemaining <= 0 &&
            active.ManualButtBurnAnimationRemainingTime == null &&
            (active.PrintAudioStream is not { } audio || TerminatingOrDeleted(audio)))
        {
            RemComp(uid, active);
        }
    }

    private void ProcessPrinting(EntityUid uid, float frameTime, PhotocopierComponent component, ActivePhotocopierComponent active)
    {
        if (active.ManualButtBurnAnimationRemainingTime is not null)
        {
            active.ManualButtBurnAnimationRemainingTime -= frameTime;
            if (active.ManualButtBurnAnimationRemainingTime <= 0)
            {
                TryUpdateVisualState(uid, component);
                active.ManualButtBurnAnimationRemainingTime = null;
            }
        }

        if (active.PrintingTimeRemaining > 0)
        {
            if (!TryGetTonerCartridge(component, out var tonerCartridge) || tonerCartridge.Charges <= 0)
            {
                StopPrinting(uid, component);
                return;
            }

            if (active.IsCopyingPhysicalButt)
            {
                // If there is no butt or someones else butt is in the way - stop copying.
                if (component.HumanoidProfileOnTop is not { } humanoid
                    || active.ButtSpecies is null
                    || active.ButtSpecies != humanoid.Species)
                {
                    StopPrinting(uid, component);
                    return;
                }
            }

            active.PrintingTimeRemaining -= frameTime;

            var isPrinted = active.PrintingTimeRemaining <= 0;
            if (!isPrinted)
                return;

            SpawnCopyFromPhotocopier(uid, active.CurrentDocumentIndex, active);

            tonerCartridge.Charges--;
            active.CurrentDocumentCopyIndex++;

            if (active.CurrentDocumentCopyIndex >= active.CopiesQueued)
            {
                active.CurrentDocumentIndex++;
                active.CurrentDocumentCopyIndex = 0;
                if (active.CurrentDocumentIndex >= active.DocumentsToCopy.Count)
                    ResetState(uid, component, active); //Reset the rest of the fields
            }

            UpdateUserInterface(uid, component);
            TryUpdateVisualState(uid, component);

            return;
        }

        if (active.CopiesQueued > 0)
        {
            if (!TryGetTonerCartridge(component, out var tonerCartridge) || tonerCartridge.Charges <= 0)
            {
                ResetState(uid, component, active);
                UpdateUserInterface(uid, component);
                TryUpdateVisualState(uid, component);
                return;
            }

            active.PrintingTimeRemaining = component.PrintingTime;
            active.PrintAudioStream = _audio.PlayPvs(component.PrintSound, uid)?.Entity;

            if (active.State == PhotocopierState.Copying)
                _itemSlots.SetLock(uid, component.PaperSlot, true);

            UpdateUserInterface(uid, component);
            TryUpdateVisualState(uid, component);
        }
    }

    /// <summary>
    /// Updates visual state using appearance system & component
    /// </summary>
    private void TryUpdateVisualState(EntityUid uid, PhotocopierComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        TryComp<ActivePhotocopierComponent>(uid, out var active);
        var state = PhotocopierVisualState.Powered;
        var outOfToner = (!TryGetTonerCartridge(component, out var tonerCartridge) || tonerCartridge.Charges <= 0);

        if (!this.IsPowered(uid, EntityManager))
            state = PhotocopierVisualState.Off;
        else if (active is { CopiesQueued: > 0 })
            state = active.State == PhotocopierState.Copying ? PhotocopierVisualState.Copying : PhotocopierVisualState.Printing;
        else if (outOfToner)
            state = PhotocopierVisualState.OutOfToner;

        var item = component.PaperSlot.Item;
        var gotItem = item != null;

        var burnsButtManually = active?.ManualButtBurnAnimationRemainingTime > 0;
        var combinedState = new PhotocopierCombinedVisualState(state, gotItem, component.BurnsButts, burnsButtManually);

        _appearance.SetData(uid, PhotocopierVisuals.VisualState, combinedState);
    }

    /// <summary>
    /// Stops the audio stream of a printing sound, dereferences it
    /// </summary>
    private static void StopPrintingSound(ActivePhotocopierComponent active, SharedAudioSystem audio)
    {
        active.PrintAudioStream = audio.Stop(active.PrintAudioStream);
    }

    private void UpdateUserInterface(EntityUid uid, PhotocopierComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        int tonerAvailable;
        int tonerCapacity;
        if (!TryGetTonerCartridge(component, out var tonerCartridge))
        {
            tonerAvailable = 0;
            tonerCapacity = 0;
        }
        else
        {
            tonerAvailable = tonerCartridge.Charges;
            tonerCapacity = tonerCartridge.Capacity;
        }

        var isPaperInserted = component.PaperSlot.Item is not null;
        var assIsOnScanner = IsHumanoidOnTop(component);

        var remainingCount = 0;
        if (TryComp<ActivePhotocopierComponent>(uid, out var active))
        {
            var totalCount = active.CopiesQueued * active.DocumentsToCopy.Count;
            var printedCount = active.CurrentDocumentIndex * active.CopiesQueued + active.CurrentDocumentCopyIndex;
            remainingCount = totalCount - printedCount;
        }
        var state = new PhotocopierUiState(
            component.PaperSlot.Locked,
            isPaperInserted,
            remainingCount,
            component.FormCollections,
            tonerAvailable,
            tonerCapacity,
            assIsOnScanner,
            component.MaxQueueLength);

        _userInterface.SetUiState(uid, PhotocopierUiKey.Key, state);
    }
}
