// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Popups;
using Content.Server.SS220.SuperMatter.Crystal.Components;
using Content.Server.SS220.SuperMatter.Emitter;
using Content.Shared.Administration;
using Content.Shared.Singularity.Components;

namespace Content.Server.SS220.SuperMatter.Crystal;

public sealed partial class SuperMatterSystem
{
    [Dependency] private PopupSystem _popupSystem = default!;
    [Dependency] private MetaDataSystem _metaData = default!;

    private void ConsumeObject(
        EntityUid targetUid,
        Entity<SuperMatterComponent> crystal,
        bool spawnEntity = false,
        float matter = MatterNondimensionalization / 8f)
    {
        if (HasComp<SuperMatterImmuneComponent>(targetUid))
            return;

        if (HasComp<EventHorizonComponent>(targetUid))
            return;

        if (HasComp<MetaDataComponent>(targetUid)
           && MetaData(targetUid).EntityDeleted)
            return;

        if (HasComp<AdminFrozenComponent>(crystal.Owner))
            return;

        var (crystalUid, smComp) = crystal;
        smComp.Matter += matter;

        if (!smComp.Activated)
        {
            var ev = new SuperMatterActivationEvent(crystalUid, targetUid);
            RaiseLocalEvent(crystalUid, ev);
        }

        if (TryComp<SuperMatterExtraConsumableComponent>(targetUid, out var consumableComponent))
        {
            RaiseLocalEvent(targetUid, new SyncSuperMatterBoltStats());
            smComp.Matter += consumableComponent.AdditionalMatterOnConsumption;
            smComp.InternalEnergy += consumableComponent.AdditionalEnergyOnConsumption;
        }

        _audioSystem.PlayPvs(smComp.ConsumeSound, crystalUid);

        if (spawnEntity)
        {
            _popupSystem.PopupEntity(Loc.GetString("supermatter-consume", ("target", targetUid)), targetUid);
            var spawnedUid = Spawn(smComp.ConsumeResultEntityPrototype, Transform(targetUid).Coordinates);
            if (HasComp<MetaDataComponent>(spawnedUid))
            {
                _metaData.SetEntityName(spawnedUid, $"{MetaData(spawnedUid).EntityName} {Loc.GetString("supermatter-consume-preposition")} {MetaData(targetUid).EntityName}");
            }
            else
                Log.Error($"Spawned Entity {spawnedUid} dont have MetaDataComponent");
        }

        QueueDel(targetUid);
    }
}
