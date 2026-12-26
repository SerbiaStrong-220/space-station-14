// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.SS220.CriminalRecords.UI;
using Content.Shared.CrewManifest;
using Content.Shared.SS220.CriminalRecords;
using Content.Shared.StationRecords;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.CriminalRecords;

public sealed class CriminalRecordsBoundUserInterface : BoundUserInterface
{
    private CriminalRecordsWindow? _window;

    public CriminalRecordsBoundUserInterface(EntityUid owner, Enum key) : base(owner, key)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = new();
        _window.OnClose += Close;
        _window.OnKeySelected += OnKeySelected;
        _window.OnCriminalStatusChange += OnStatusUpdated;
        _window.OnCriminalStatusDelete += OnStatusDeleted;
        _window.OnLinkRecordToId += OnLinkRecord;

        if (EntMan.TryGetComponent<CriminalRecordsConsole220Component>(Owner, out var comp))
        {
            _window.SetSecurityMode(comp.IsSecurity);
            _window.EditCooldown = (int)comp.EditCooldown.TotalSeconds;
        }

        _window.OpenCentered();
        if (EntMan.TryGetComponent<MetaDataComponent>(Owner, out var metaData))
            _window.Title = metaData.EntityName;
    }

    private void OnKeySelected(uint? key)
    {
        SendMessage(new SelectStationRecord(key));
    }

    private void OnStatusUpdated((string, ProtoId<CriminalStatusPrototype>?) statusUpdate)
    {
        SendMessage(new UpdateCriminalRecordStatus(statusUpdate.Item1, statusUpdate.Item2));
    }

    private void OnStatusDeleted(int time)
    {
        SendMessage(new DeleteCriminalRecordStatus(time));
    }

    private void OnLinkRecord(uint key)
    {
        SendMessage(new RequestLinkIdToRecord(key));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not CriminalRecordConsoleState cast)
            return;

        _window?.UpdateState(cast);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;

        if (_window == null)
            return;

        _window.OnClose -= Close;
        _window.Close();
        _window = null;
    }
}
