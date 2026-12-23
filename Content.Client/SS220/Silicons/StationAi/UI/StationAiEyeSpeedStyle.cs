// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.SS220.StyleTools;
using Content.Client.SS220.UserInterface;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Silicons.StationAi.UI;

public sealed class StationAiEyeSpeedStyle : QuickStyle
{
    private const string SpritePath = "SS220/Interface/StationAiEyeSpeed/";
    private const string TexturePath = "/Textures/" + SpritePath;
    private const string FontPath = "/Fonts/NotoSansDisplay/NotoSansDisplay-Regular.ttf";

    public static readonly Color DisabledButtonColor = Color.White.WithAlpha(0.45f);

    public SpriteSpecifier Eye => Sprite(SpritePath + "eye.rsi", "blink");
    public SpriteSpecifier Scanlines => Sprite(SpritePath + "scanlines.rsi", "scan");
    public Texture Ticks => Tex(TexturePath + "ticks.png");

    protected override void CreateRules()
    {
        Builder
            .Element<PanelContainer>()
            .Class("EyeSpeedPanel")
            .Prop(PanelContainer.StylePropertyPanel, StrechedStyleBoxTexture(Tex(TexturePath + "body.png")));

        Builder
            .Element<Label>()
            .Prop(Label.StylePropertyFont, VectorFont(FontPath, 10))
            .Prop(Label.StylePropertyFontColor, Color.FromHex("#C7DDE4"));

        Builder
            .Element<Label>()
            .Class("EyeSpeedTitle")
            .Prop(Label.StylePropertyFontColor, Color.FromHex("#C0E6D0"));

        Builder
            .Element<Label>()
            .Class("EyeSpeedUnit")
            .Prop(Label.StylePropertyFontColor, Color.FromHex("#82CD93"));

        Builder
            .Element<LineEdit>()
            .Prop(LineEdit.StylePropertyStyleBox, new StyleBoxEmpty())
            .Prop(Label.StylePropertyFont, VectorFont(FontPath, 26))
            .Prop(Label.StylePropertyFontColor, Color.FromHex("#65FF77"));

        var gripTexture = Tex(TexturePath + "grip.png");
        var grip = StrechedStyleBoxTexture(gripTexture);
        grip.SetContentMarginOverride(StyleBox.Margin.Horizontal, gripTexture.Width / 2f);

        // The panel sprite already contains the slider track and outline.
        var emptyTrack = new StyleBoxEmpty();
        Builder
            .Element<Slider>()
            .Prop(Slider.StylePropertyBackground, emptyTrack)
            .Prop(Slider.StylePropertyForeground, emptyTrack)
            .Prop(Slider.StylePropertyGrabber, grip);

        AddButtonStyle("EyeSpeedClose", "close");
        AddButtonStyle("EyeSpeedDecrease", "minus");
        AddButtonStyle("EyeSpeedIncrease", "plus");

        var presets = Resources.GetResource<RSIResource>(TexturePath + "presets.rsi").RSI;
        var normal = PresetBox(presets["preset"].Frame0);
        AddPresetStyle(Button.StylePseudoClassNormal, normal);
        AddPresetStyle(Button.StylePseudoClassDisabled, normal);
        AddPresetStyle(Button.StylePseudoClassHover, PresetBox(presets["preset_hover"].Frame0));
        AddPresetStyle(Button.StylePseudoClassPressed, PresetBox(presets["preset_pressed"].Frame0, true));

        Builder
            .Element<Button>()
            .Pseudo(Button.StylePseudoClassPressed)
            .Child<Label>()
            .Prop(Label.StylePropertyFontColor, Color.FromHex("#78FF86"));

        Builder
            .Element<Button>()
            .Class(Button.StyleClassButton)
            .Pseudo(Button.StylePseudoClassDisabled)
            .Child<Label>()
            .Prop(Label.StylePropertyFontColor, Color.FromHex("#71858D"));
    }

    private void AddPresetStyle(string pseudoClass, StyleBoxTexture box)
    {
        Builder
            .Element<Button>()
            .Class(Button.StyleClassButton)
            .Pseudo(pseudoClass)
            .Prop(Control.StylePropertyModulateSelf, Color.White)
            .Prop(Button.StylePropertyStyleBox, box);
    }

    private StyleBoxTexture PresetBox(Texture texture, bool pressed = false)
    {
        var box = StrechedStyleBoxTexture(texture);
        box.SetContentMarginOverride(pressed ? StyleBox.Margin.Top : StyleBox.Margin.Bottom, 4);
        return box;
    }

    private void AddButtonStyle(string className, string state)
    {
        const string path = TexturePath + "buttons.rsi";
        Builder
            .Element<SpriteButton>()
            .Class(className)
            .Prop(SpriteButton.StylePropertySprite, Sprite(path, state));

        Builder
            .Element<SpriteButton>()
            .Class(className)
            .Pseudo(SpriteButton.StylePseudoClassHover)
            .Prop(SpriteButton.StylePropertySprite, Sprite(path, $"{state}_hover"));

        Builder
            .Element<SpriteButton>()
            .Class(className)
            .Pseudo(SpriteButton.StylePseudoClassPressed)
            .Prop(SpriteButton.StylePropertySprite, Sprite(path, $"{state}_pressed"));
    }
}
