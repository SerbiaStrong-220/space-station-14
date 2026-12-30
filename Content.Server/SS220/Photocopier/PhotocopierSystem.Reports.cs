// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.DeviceLinking;
using Content.Shared.Paper;
using Content.Shared.SS220.Photocopier;
using Content.Shared.SS220.Photocopier.Forms;
using Robust.Shared.Prototypes;

namespace Content.Server.SS220.Photocopier;

public sealed partial class PhotocopierSystem
{
    private void NotifyLinkedSources(EntityUid uid)
    {
        if (!TryComp<DeviceLinkSinkComponent>(uid, out var sink))
            return;

        var ev = new PhotocopierStatusChangedEvent(uid);
        foreach (var source in sink.LinkedSources)
        {
            RaiseLocalEvent(source, ref ev);
        }
    }

    /// <summary>
    /// Whether the copier can accept a report into its normal printing queue.
    /// </summary>
    /// <param name="ent">The copier receiving the report.</param>
    public bool CanPrintReport(Entity<PhotocopierComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (TerminatingOrDeleted(ent))
            return false;

        if (ent.Comp.LifeStage is not (ComponentLifeStage.Starting or ComponentLifeStage.Running))
            return false;

        if (!TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            return false;

        if (!this.IsPowered(ent, EntityManager, receiver))
            return false;

        if (ent.Comp.State != PhotocopierState.Idle)
            return false;

        if (ent.Comp.CopiesQueued > 0)
            return false;

        if (ent.Comp.DocumentsToCopy.Count > 0)
            return false;

        if (!TryGetTonerCartridge(ent.Comp, out var toner))
            return false;

        return toner.Charges > 0;
    }

    /// <summary>
    /// Queues one report for printing at the copier, with the normal delay, sound and toner consumption.
    /// </summary>
    /// <param name="ent">The copier receiving the report.</param>
    /// <param name="prototype">The paper prototype used for the printed report.</param>
    /// <param name="title">The printed paper's name.</param>
    /// <param name="content">The report content, with user text already escaped for paper formatting.</param>
    public bool TryQueueReport(Entity<PhotocopierComponent?> ent, EntProtoId prototype, string title, string content)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (!CanPrintReport(ent))
            return false;

        if (!_prototypeManager.TryIndex(prototype, out var reportPrototype))
            return false;

        if (!reportPrototype.TryGetComponent<PaperComponent>(out _, EntityManager.ComponentFactory))
            return false;

        var form = new Form(title, content, prototypeId: prototype.Id);
        FormToDataToCopy(form, out var data, out var metadata);
        QueueDocument(ent.Comp, new PrintableDocumentData(data, metadata));
        if (!StartPrinting(ent, ent.Comp, PhotocopierState.Printing, 1))
        {
            ResetState(ent, ent.Comp);
            return false;
        }

        UpdateUserInterface(ent, ent.Comp);
        TryUpdateVisualState(ent, ent.Comp);
        return true;
    }
}
