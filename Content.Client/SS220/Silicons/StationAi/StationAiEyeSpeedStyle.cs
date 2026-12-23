// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Client.SS220.StyleTools;
using Content.Client.SS220.UserInterface;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Silicons.StationAi;

public sealed class StationAiEyeSpeedStyle(StationAiEyeSpeedWindow window, Slider slider) : QuickStyle
{
    private const string TexturePath = "/Textures/SS220/Interface/StationAiEyeSpeed/";
    private const string FontPath = "/Fonts/NotoSansDisplay/NotoSansDisplay-Regular.ttf";

    protected override void CreateRules()
    {
        var gripTexture = Tex(TexturePath + "grip.png");
        var grip = StrechedStyleBoxTexture(gripTexture);
        grip.SetContentMarginOverride(StyleBox.Margin.Horizontal, gripTexture.Width / 2f);

        var ticks = new TickFill(Tex(TexturePath + "ticks.png"), window, slider);

        Builder
            .Element<PanelContainer>().Class("EyeSpeedPanel")
                .Prop(PanelContainer.StylePropertyPanel, StrechedStyleBoxTexture(Tex(TexturePath + "body.png")))
            .Element<Label>()
                .Prop(Label.StylePropertyFont, VectorFont(FontPath, 10))
                .Prop(Label.StylePropertyFontColor, Color.FromHex("#C7DDE4"))
            .Element<LineEdit>()
                .Prop(LineEdit.StylePropertyStyleBox, new StyleBoxEmpty())
                .Prop(Label.StylePropertyFont, VectorFont(FontPath, 26))
                .Prop(Label.StylePropertyFontColor, Color.FromHex("#65FF77"))
            .Element<Slider>()
                .Prop(Slider.StylePropertyFill, ticks)
                .Prop(Slider.StylePropertyGrabber, grip);

        AddButtonStyle("EyeSpeedClose", "close");
        AddButtonStyle("EyeSpeedDecrease", "minus");
        AddButtonStyle("EyeSpeedIncrease", "plus");

        var presets = Resources.GetResource<RSIResource>(TexturePath + "presets.rsi").RSI;
        Builder
            .Element<Button>()
                .Prop(Button.StylePropertyStyleBox, PresetBox(presets["preset"].Frame0))
            .Element<Button>().Pseudo(Button.StylePseudoClassHover)
                .Prop(Button.StylePropertyStyleBox, PresetBox(presets["preset_hover"].Frame0))
            .Element<Button>().Pseudo(Button.StylePseudoClassPressed)
                .Prop(Button.StylePropertyStyleBox, PresetBox(presets["preset_pressed"].Frame0, true))
            .Element<Button>().Pseudo(Button.StylePseudoClassPressed).Child<Label>()
                .Prop(Label.StylePropertyFontColor, Color.FromHex("#78FF86"))
            .Element<Button>().Pseudo(Button.StylePseudoClassDisabled).Child<Label>()
                .Prop(Label.StylePropertyFontColor, Color.FromHex("#71858D"));
    }

    private StyleBoxTexture PresetBox(Texture texture, bool pressed = false)
    {
        var box = StrechedStyleBoxTexture(texture);
        box.SetContentMarginOverride(pressed ? StyleBox.Margin.Top : StyleBox.Margin.Bottom, 4);
        return box;
    }

    private sealed class TickFill(Texture texture, StationAiEyeSpeedWindow panel, Slider track) : StyleBox
    {
        protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
        {
            // The unlit ticks are part of the panel. Match its pixel scale and compensate
            // for the rounding of each container's position before clipping at the thumb.
            var scale = (Vector2) panel.PixelSize / panel.Size;
            var origin = (track.GlobalPosition - panel.GlobalPosition) * scale;
            var offset = origin - (track.GlobalPixelPosition - panel.GlobalPixelPosition);
            var size = new Vector2(box.Width, texture.Height * scale.Y);
            var target = UIBox2.FromDimensions(box.TopLeft + offset, size);
            var source = UIBox2.FromDimensions(Vector2.Zero, size / scale);
            handle.DrawTextureRectRegion(texture, target, source);
        }
    }

    private void AddButtonStyle(string className, string state)
    {
        const string path = TexturePath + "buttons.rsi";
        Builder
            .Element<SpriteButton>().Class(className)
                .Prop(SpriteButton.StylePropertySprite, Sprite(path, state))
            .Element<SpriteButton>().Class(className).Pseudo(SpriteButton.StylePseudoClassHover)
                .Prop(SpriteButton.StylePropertySprite, Sprite(path, $"{state}_hover"))
            .Element<SpriteButton>().Class(className).Pseudo(SpriteButton.StylePseudoClassPressed)
                .Prop(SpriteButton.StylePropertySprite, Sprite(path, $"{state}_pressed"));
    }
}
