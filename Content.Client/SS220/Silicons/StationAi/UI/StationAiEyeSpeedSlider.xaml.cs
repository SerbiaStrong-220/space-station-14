// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.XAML;

namespace Content.Client.SS220.Silicons.StationAi.UI;

public sealed partial class StationAiEyeSpeedSlider : Slider
{
    [Dependency] private IResourceCache _resourceCache = default!;

    public string ScaleTexture { get; set; } = default!;
    public string PointerTexture { get; set; } = default!;
    public string HighlightTexture { get; set; } = default!;
    public Color SelectedColor { get; set; }
    public float IdleOpacity { get; set; }

    private readonly float _scaleWidth;

    public event Action<float>? SpeedSelected;

    public StationAiEyeSpeedSlider()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        Stylesheet = new Stylesheet(Array.Empty<StyleRule>());
        var scale = _resourceCache.GetTexture(ScaleTexture);
        var pointer = _resourceCache.GetTexture(PointerTexture);
        SetSize = scale.Size;
        _scaleWidth = scale.Width;
        _grabber.MinWidth = pointer.Width;
        BackgroundStyleBoxOverride = new StyleBoxTexture { Texture = scale };
        GrabberStyleBoxOverride = new StyleBoxTexture { Texture = pointer };

        var highlight = _resourceCache.GetTexture(HighlightTexture);
        ForegroundStyleBoxOverride = new StyleBoxTexture { Texture = highlight, Modulate = SelectedColor };
        _foregroundPanel.MinWidth = highlight.Width;
        _foregroundPanel.Visible = false;
        LayoutContainer.SetGrowHorizontal(_foregroundPanel, LayoutContainer.GrowDirection.Both);

        Modulate = Color.White.WithAlpha(IdleOpacity);
        OnMouseEntered += _ => Modulate = Color.White;
        OnMouseExited += _ => Modulate = Color.White.WithAlpha(IdleOpacity);
        OnReleased += _ => SpeedSelected?.Invoke(Value);
    }

    /// <summary>
    /// Highlights the given speed on the scale, or hides the highlight when the value is null.
    /// </summary>
    public void SetHighlightedSpeed(float? speed)
    {
        if (speed is not { } highlightedSpeed)
        {
            _foregroundPanel.Visible = false;
            return;
        }

        var ratio = (highlightedSpeed - MinValue) / (MaxValue - MinValue);
        var offset = _grabber.MinWidth * (0.5f - ratio);
        LayoutContainer.SetAnchorLeft(_foregroundPanel, ratio);
        LayoutContainer.SetAnchorRight(_foregroundPanel, ratio);
        LayoutContainer.SetMarginLeft(_foregroundPanel, offset);
        LayoutContainer.SetMarginRight(_foregroundPanel, offset);
        _foregroundPanel.Visible = true;
    }

    /// <summary>
    /// Adjusts the slider to the eye's projected width in UI units while keeping the end ticks aligned.
    /// </summary>
    public void SetEyeWidth(float width)
    {
        var pointerWidth = _grabber.MinWidth;
        // Slider reserves half the pointer at each end of the track.
        width += pointerWidth;
        if (SetWidth == width)
            return;

        SetWidth = width;
        // Keep the outer ticks aligned with the fixed-width pointer at both ends.
        var inset = pointerWidth / 2 * (_scaleWidth - width) / (_scaleWidth - pointerWidth);
        LayoutContainer.SetMarginLeft(_backgroundPanel, inset);
        LayoutContainer.SetMarginRight(_backgroundPanel, -inset);
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        args.Handle();
        if (Grabbed || args.Delta.Y == 0)
            return;

        var previous = Value;
        Value += Math.Sign(args.Delta.Y);
        if (previous != Value)
            SpeedSelected?.Invoke(Value);
    }
}
