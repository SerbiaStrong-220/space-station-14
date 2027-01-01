// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Resources;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Chat.UI;

public sealed partial class FancyTextSpeechBubble
{
    private Control BuildVoiceOfGodBubble(ChatMessage message, string speechStyleClass, Color? fontColor)
    {
        // Use the display font for layout too. Inline font tags alone leave the default line height.
        var font = IoCManager.Resolve<IResourceCache>().GetFont("/Fonts/SS220/Triodion/Triodion-Regular.ttf", 30);
        var content = new RichTextLabel
        {
            Stylesheet = new Stylesheet([
                new StyleRule(new SelectorElement(typeof(RichTextLabel), null, null, null),
                    [new StyleProperty(Label.StylePropertyFont, font)]),
            ]),
            MaxWidth = SpeechMaxWidth,
            Margin = new Thickness(2, 0),
            ModulateSelfOverride = Color.White.WithAlpha(ConfigManager.GetCVar(CCVars.SpeechBubbleTextOpacity)),
        };
        content.SetMessage(message.Message.ToUpperInvariant(), Color.FromHex("#FF5252"));

        var background = ConfigManager.GetCVar(CCVars.SpeechBubbleBackgroundOpacity);
        var panel = new PanelContainer
        {
            StyleClasses = { "speechBox", speechStyleClass },
            Children = { content },
            HorizontalAlignment = HAlignment.Center,
            ModulateSelfOverride = Color.White.WithAlpha(background),
        };

        var opacity = ConfigManager.GetCVar(CCVars.SpeechBubbleSpeakerOpacity);
        if (!ConfigManager.GetCVar(CCVars.ChatEnableFancyBubbles) || opacity <= 0f)
            return panel;

        var header = new RichTextLabel
        {
            ModulateSelfOverride = Color.White.WithAlpha(opacity),
            Margin = new Thickness(1),
        };
        header.SetMessage(ExtractAndFormatSpeechSubstring(message, "BubbleHeader", fontColor));

        var headerPanel = new PanelContainer
        {
            StyleClasses = { "speechBox", speechStyleClass },
            Children = { header },
            HorizontalAlignment = HAlignment.Center,
            ModulateSelfOverride = Color.White.WithAlpha(ConfigManager.GetCVar(CCVars.ChatFancyNameBackground) ? background : 0f),
        };

        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children = { headerPanel, panel },
        };
    }
}
