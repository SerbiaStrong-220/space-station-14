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
    /// Checks whether the copier can accept a report and explains why it cannot.
    /// </summary>
    /// <param name="ent">The copier receiving the report.</param>
    public PhotocopierReportStatus GetReportStatus(Entity<PhotocopierComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp))
            return PhotocopierReportStatus.Disconnected;

        if (TerminatingOrDeleted(ent))
            return PhotocopierReportStatus.Disconnected;

        if (ent.Comp.LifeStage is not (ComponentLifeStage.Starting or ComponentLifeStage.Running))
            return PhotocopierReportStatus.Disconnected;

        if (!TryComp<ApcPowerReceiverComponent>(ent, out var receiver))
            return PhotocopierReportStatus.NoPower;

        if (!this.IsPowered(ent, EntityManager, receiver))
            return PhotocopierReportStatus.NoPower;

        if (ent.Comp.State != PhotocopierState.Idle || ent.Comp.CopiesQueued > 0 || ent.Comp.DocumentsToCopy.Count > 0)
            return PhotocopierReportStatus.Busy;

        if (!TryGetTonerCartridge(ent.Comp, out var toner) || toner.Charges <= 0)
            return PhotocopierReportStatus.OutOfToner;

        return PhotocopierReportStatus.Ready;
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

        if (GetReportStatus(ent) != PhotocopierReportStatus.Ready)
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
