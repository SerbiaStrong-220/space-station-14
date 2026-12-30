// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Stylesheets;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.SS220.Forensics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.SS220.Forensics;

/// <summary>
/// Displays the held scanner's collection mode and whether it has a capsule loaded.
/// </summary>
public sealed class GloveMicroFiberScannerStatusControl : Control
{
    private readonly Entity<GloveMicroFiberScannerComponent> _scanner;
    private readonly ItemSlot _slot;
    private readonly Label _capsuleLabel = new() { StyleClasses = { StyleClass.ItemStatus } };
    private GloveMicroFiberScannerMode _displayedMode;
    private bool _loaded;

    /// <summary>
    /// Shows the selected collection mode in the held item's status panel.
    /// </summary>
    public readonly Label ModeLabel;

    public GloveMicroFiberScannerStatusControl(Entity<GloveMicroFiberScannerComponent> scanner, ItemSlot slot)
    {
        _scanner = scanner;
        _slot = slot;
        ToolTip = Loc.GetString("glove-micro-fiber-scanner-mode-tooltip") + "\n" +
            Loc.GetString("glove-micro-fiber-scanner-switch-hint");
        MouseFilter = MouseFilterMode.Stop;

        var contents = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        contents.AddChild(new Label
        {
            Text = Loc.GetString("glove-micro-fiber-scanner-mode-label"),
            StyleClasses = { StyleClass.ItemStatus },
        });

        ModeLabel = new Label
        {
            StyleClasses = { StyleClass.ItemStatus },
        };
        contents.AddChild(ModeLabel);
        contents.AddChild(_capsuleLabel);
        AddChild(contents);
        UpdateStatus();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_scanner.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        if (_displayedMode == _scanner.Comp.Mode && _loaded == _slot.HasItem)
            return;

        UpdateStatus();
    }

    private void UpdateStatus()
    {
        _loaded = _slot.HasItem;
        _capsuleLabel.Text = Loc.GetString(_loaded
            ? "glove-micro-fiber-scanner-loaded"
            : "glove-micro-fiber-scanner-empty");
        _displayedMode = _scanner.Comp.Mode;
        ModeLabel.Text = Loc.GetString(_displayedMode == GloveMicroFiberScannerMode.SurfaceTraces
            ? "glove-micro-fiber-scanner-mode-surface-short"
            : "glove-micro-fiber-scanner-mode-own-short");
    }
}
