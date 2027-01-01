// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.SS220.Administration.Ahelp;

/// <summary>Formats only catalogued Ahelp emoji; ordinary game text remains escaped.</summary>
public static class AhelpEmojiText
{
    public const string MarkupTag = "ahelpemoji";
    private const int MaxEmojisPerMessage = 32;
    private const string Truncated = "…";

    private static readonly Regex EmojiTokens = new(
        @"<:[A-Za-z0-9_]+:(?<discordId>[0-9]+)>|:(?<shortcode>[A-Za-z0-9_]+):",
        RegexOptions.CultureInvariant);

    /// <summary>Escapes text and separates adjacent AHelp emoji so the game can wrap them.</summary>
    public static string ForGame(string text, IPrototypeManager prototypes)
    {
        return Replace(
            FormattedMessage.EscapeText(text),
            prototypes,
            static emoji => $"[{MarkupTag}=\"{FormattedMessage.EscapeStringParameter(emoji.ID)}\"][/{MarkupTag}]",
            MaxEmojisPerMessage,
            separateEmojis: true);
    }

    /// <summary>Accounts for expanded Discord markup and never truncates a custom emoji token.</summary>
    public static string ForDiscord(string text, IPrototypeManager prototypes, int maxLength)
    {
        return TruncateDiscord(Replace(text, prototypes, static emoji => emoji.DiscordMarkup), maxLength);
    }

    /// <summary>Shortens Discord text without splitting an emoji token or a UTF-16 surrogate pair.</summary>
    public static string TruncateDiscord(string text, int maxLength, string suffix = Truncated)
    {
        if (maxLength < 0)
            throw new ArgumentOutOfRangeException(nameof(maxLength));

        if (text.Length <= maxLength)
            return text;

        if (maxLength < suffix.Length)
            return suffix[..maxLength];

        var end = maxLength - suffix.Length;
        foreach (Match match in EmojiTokens.Matches(text))
        {
            if (match.Index >= end)
                break;

            if (end < match.Index + match.Length)
            {
                end = match.Index;
                break;
            }
        }

        if (end > 0 && char.IsHighSurrogate(text[end - 1]))
            end--;

        return text[..end] + suffix;
    }

    private static string Replace(
        string text,
        IPrototypeManager prototypes,
        Func<AhelpEmojiPrototype, string> replacement,
        int maxReplacements = int.MaxValue,
        bool separateEmojis = false)
    {
        var match = EmojiTokens.Match(text);
        var start = 0;
        var replacements = 0;
        System.Text.StringBuilder? result = null;

        while (match.Success && replacements < maxReplacements)
        {
            if (!TryResolveEmoji(match, prototypes, out var emoji))
            {
                match = EmojiTokens.Match(text, match.Index + match.Length - 1);
                continue;
            }

            result ??= new System.Text.StringBuilder(text.Length);
            if (separateEmojis && replacements > 0 && match.Index == start)
                result.Append(' ');

            result.Append(text, start, match.Index - start);
            result.Append(replacement(emoji));
            start = match.Index + match.Length;
            replacements++;
            match = match.NextMatch();
        }

        if (result == null)
            return text;

        return result.Append(text, start, text.Length - start).ToString();
    }

    private static bool TryResolveEmoji(
        Match match,
        IPrototypeManager prototypes,
        [NotNullWhen(true)] out AhelpEmojiPrototype? emoji)
    {
        var code = match.Groups["shortcode"];
        if (code.Success)
            return prototypes.TryIndex(code.Value, out emoji);

        // Discord names are not unique. Resolve native Discord tokens by their snowflake ID.
        var discordId = match.Groups["discordId"].Value;
        foreach (var prototype in prototypes.EnumeratePrototypes<AhelpEmojiPrototype>())
        {
            if (prototype.DiscordId != discordId)
                continue;

            emoji = prototype;
            return true;
        }

        emoji = null;
        return false;
    }
}
