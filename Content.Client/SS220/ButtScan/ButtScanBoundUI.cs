// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Paper.UI;
using Content.Client.SS220.ButtScan.UI;
using Content.Shared.Paper;
using Content.Shared.SS220.ButtScan;

namespace Content.Client.SS220.ButtScan;

public sealed partial class ButtScanBoundUserInterface : BoundUserInterface
{
    [Dependency] private IEntityManager _entityMgr = default!;

    private ButtScanWindow? _window;
    private readonly EntityUid _paperEntity;

    public ButtScanBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
        _paperEntity = owner;
    }

    /// <inheritdoc/>
    protected override void Open()
    {
        base.Open();

        _window = new ButtScanWindow();
        _window.OnClose += Close;

        if (_entityMgr.TryGetComponent<ButtScanComponent>(_paperEntity, out var scan) &&
            _entityMgr.TryGetComponent<PaperVisualsComponent>(_paperEntity, out var paperVisuals))
            _window.InitVisuals(_paperEntity, scan, paperVisuals);

        _window.OpenCentered();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        _window?.Populate((PaperComponent.PaperBoundUserInterfaceState)state);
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
