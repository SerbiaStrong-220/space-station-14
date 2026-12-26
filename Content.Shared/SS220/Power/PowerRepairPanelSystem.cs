// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared.SS220.Power;

/// <summary>
/// Opens and closes physical controller covers. Does not provide a wires interface or context-menu UI actions.
/// </summary>
public sealed partial class PowerRepairPanelSystem : EntitySystem
{
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;

    private static readonly ProtoId<ToolQualityPrototype> OpeningQuality = "Screwing";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PowerRepairPanelComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<PowerRepairPanelComponent, PowerRepairPanelToggleDoAfterEvent>(OnToggleFinished);
        SubscribeLocalEvent<PowerRepairPanelComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInteractUsing(Entity<PowerRepairPanelComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tools.HasQuality(args.Used, OpeningQuality))
            return;

        args.Handled = _tools.UseTool(args.Used, args.User, ent, (float)ent.Comp.OpenDelay.TotalSeconds,
            OpeningQuality, new PowerRepairPanelToggleDoAfterEvent());
    }

    private void OnToggleFinished(Entity<PowerRepairPanelComponent> ent, ref PowerRepairPanelToggleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || TerminatingOrDeleted(ent))
            return;

        if (args.Used is not { } tool || TerminatingOrDeleted(tool) || !_tools.HasQuality(tool, OpeningQuality))
            return;

        ent.Comp.Open = !ent.Comp.Open;
        Dirty(ent);
        args.Handled = true;

        _audio.PlayPredicted(ent.Comp.Open ? ent.Comp.OpenSound : ent.Comp.CloseSound, ent, args.User);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} screwed {ToPrettyString(ent):target}'s repair panel {(ent.Comp.Open ? "open" : "closed")}.");
    }

    private void OnExamined(Entity<PowerRepairPanelComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Open ? "power-repair-panel-examine-open" : "power-repair-panel-examine-closed"));
    }
}
