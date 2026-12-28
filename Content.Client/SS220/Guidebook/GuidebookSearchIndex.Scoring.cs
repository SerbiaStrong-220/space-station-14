// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Text;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.SS220.Guidebook;

public sealed partial class GuidebookSearchIndex
{
    private const int SnippetRadiusBefore = 45;
    private const int SnippetRadiusAfter = 95;
    private const string HighlightColorHex = "#ffd700";

    private GuidebookSearchResult? ScoreEntry(
        IndexedGuideEntry entry,
        HashSet<string>? coveredByDescendants,
        string fullQuery,
        string[] sortedTokens,
        string breadcrumb)
    {
        var score = 0;
        DynamicSearchItem? bestDynamicItem = null;
        string? filterHint = null;
        string? matchedItemName = null;

        var titleMatchedAll = ContainsAllTokens(entry.Title, sortedTokens);
        if (entry.Title.Equals(fullQuery, StringComparison.OrdinalIgnoreCase))
            score += 100;
        else if (entry.Title.StartsWith(fullQuery, StringComparison.OrdinalIgnoreCase))
            score += 65;
        else if (entry.Title.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
            score += 45;
        else if (titleMatchedAll)
            score += 35;

        var bestDynamicScore = 0;
        var matchedDynamicNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sourceKey in entry.DynamicSourceKeys)
        {
            if (coveredByDescendants != null && coveredByDescendants.Contains(sourceKey))
                continue;

            var items = GetOrBuildDynamicSource(sourceKey);
            foreach (var item in items)
            {
                var itemScore = 0;
                if (item.Name.Equals(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 80;
                else if (item.Name.StartsWith(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 55;
                else if (item.Name.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 45;
                else if (ContainsAllTokens(item.Name, sortedTokens))
                    itemScore = 35;
                else if (item.Details.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
                    itemScore = 22;
                else if (ContainsAllTokens(item.Details, sortedTokens) ||
                         ContainsAllTokensAcross(item.Name, item.Details, sortedTokens))
                    itemScore = 15;

                if (itemScore > 0)
                    matchedDynamicNames.Add(item.Name);

                if (itemScore > bestDynamicScore)
                {
                    bestDynamicScore = itemScore;
                    bestDynamicItem = item;
                    filterHint = fullQuery;
                    matchedItemName = item.Name;
                }
            }
        }

        score += bestDynamicScore;

        var bodyMatched = false;
        if (entry.PlainText.Contains(fullQuery, StringComparison.OrdinalIgnoreCase))
        {
            score += 25;
            bodyMatched = true;
        }
        else if (ContainsAllTokens(entry.PlainText, sortedTokens))
        {
            score += 18;
            bodyMatched = true;
        }
        else if (score == 0 && ContainsAllTokensAcross(entry.Title, entry.PlainText, sortedTokens))
        {
            score += 12;
            bodyMatched = true;
        }

        if (score == 0)
            return null;

        EntProtoId? previewEntity = null;
        ProtoId<ReagentPrototype>? previewReagent = null;
        string snippetMarkup;
        if (bestDynamicItem is { } matchedItem && (bestDynamicScore >= 22 || !bodyMatched))
        {
            previewEntity = matchedItem.PreviewEntity;
            previewReagent = matchedItem.PreviewReagent;

            if (matchedItem.HasStructuredCard)
            {
                snippetMarkup = BuildStructuredSnippetMarkup(matchedItem, matchedDynamicNames.Count, sortedTokens);
            }
            else
            {
                var highlightedName = HighlightText(matchedItem.Name, sortedTokens);
                if (!string.IsNullOrEmpty(matchedItem.Details))
                {
                    var detailSnippet = BuildSnippetMarkup(matchedItem.Details, fullQuery, sortedTokens);
                    snippetMarkup = $"{highlightedName} — {detailSnippet}";
                }
                else
                {
                    snippetMarkup = highlightedName;
                }
            }
        }
        else if (bodyMatched && !string.IsNullOrEmpty(entry.PlainText))
        {
            snippetMarkup = BuildSnippetMarkup(entry.PlainText, fullQuery, sortedTokens);
        }
        else if (!string.IsNullOrEmpty(entry.PlainText))
        {
            var preview = entry.PlainText.Length > 130
                ? $"{entry.PlainText[..130].TrimEnd()}..."
                : entry.PlainText;
            snippetMarkup = FormattedMessage.EscapeText(preview);
        }
        else
        {
            snippetMarkup = string.Empty;
        }

        return new GuidebookSearchResult(
            entry.Id,
            entry.Title,
            breadcrumb,
            snippetMarkup,
            filterHint,
            score,
            previewEntity,
            previewReagent,
            matchedItemName);
    }

    private string BuildStructuredSnippetMarkup(DynamicSearchItem item, int matchedDynamicCount, string[] sortedTokens)
    {
        var sb = new StringBuilder();

        if (item.AccentColor is { } color)
            sb.Append($"[color={color.ToHex()}]■[/color] ");

        sb.Append($"[bold]{HighlightText(item.Name, sortedTokens)}[/bold]");

        if (matchedDynamicCount > 1)
        {
            var extraText = _loc.GetString("ss220-guidebook-search-more-matches", ("count", matchedDynamicCount - 1));
            sb.Append($" [color=#9ea4b0]{FormattedMessage.EscapeText(extraText)}[/color]");
        }

        if (!string.IsNullOrEmpty(item.FormattedMeta))
        {
            sb.Append('\n');
            sb.Append(HighlightText(item.FormattedMeta, sortedTokens));
        }

        if (!string.IsNullOrEmpty(item.FormattedSecondaryMeta))
        {
            sb.Append('\n');
            sb.Append(HighlightText(item.FormattedSecondaryMeta, sortedTokens));
        }

        if (!string.IsNullOrEmpty(item.FormattedDescription))
        {
            var desc = item.FormattedDescription.Length > 140
                ? $"{item.FormattedDescription[..140].TrimEnd()}..."
                : item.FormattedDescription;
            sb.Append('\n');
            sb.Append($"[color=#b8b8c2]{HighlightText(desc, sortedTokens)}[/color]");
        }

        return sb.ToString();
    }

    private static bool ContainsAllTokens(string source, string[] tokens)
    {
        if (string.IsNullOrEmpty(source))
            return false;

        foreach (var token in tokens)
        {
            if (!source.Contains(token, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool ContainsAllTokensAcross(string first, string second, string[] tokens)
    {
        foreach (var token in tokens)
        {
            if (!first.Contains(token, StringComparison.OrdinalIgnoreCase) &&
                !second.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static string BuildSnippetMarkup(string text, string fullQuery, string[] sortedTokens)
    {
        var matchIndex = text.IndexOf(fullQuery, StringComparison.OrdinalIgnoreCase);
        if (matchIndex < 0)
        {
            foreach (var token in sortedTokens)
            {
                var idx = text.IndexOf(token, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0 && (matchIndex < 0 || idx < matchIndex))
                    matchIndex = idx;
            }
        }

        if (matchIndex < 0)
            matchIndex = 0;

        var start = Math.Max(0, matchIndex - SnippetRadiusBefore);
        var end = Math.Min(text.Length, matchIndex + fullQuery.Length + SnippetRadiusAfter);

        if (start > 0)
        {
            var spaceAfter = text.IndexOf(' ', start);
            if (spaceAfter > start && spaceAfter < matchIndex)
                start = spaceAfter + 1;
        }

        if (end < text.Length)
        {
            var spaceBefore = text.LastIndexOf(' ', end - 1);
            if (spaceBefore > matchIndex && spaceBefore > start)
                end = spaceBefore;
        }

        var slice = text[start..end].Trim();
        var highlighted = HighlightText(slice, sortedTokens);

        var prefix = start > 0 ? "..." : string.Empty;
        var suffix = end < text.Length ? "..." : string.Empty;
        return $"{prefix}{highlighted}{suffix}";
    }

    private static string HighlightText(string plainText, string[] sortedTokens)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        if (sortedTokens.Length == 0)
            return FormattedMessage.EscapeText(plainText);

        var sb = new StringBuilder(plainText.Length + 32);
        var pos = 0;

        while (pos < plainText.Length)
        {
            var bestIdx = -1;
            var bestLen = 0;

            foreach (var token in sortedTokens)
            {
                var idx = plainText.IndexOf(token, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                    continue;

                if (bestIdx < 0 || idx < bestIdx || (idx == bestIdx && token.Length > bestLen))
                {
                    bestIdx = idx;
                    bestLen = token.Length;
                }
            }

            if (bestIdx < 0)
            {
                sb.Append(FormattedMessage.EscapeText(plainText[pos..]));
                break;
            }

            if (bestIdx > pos)
                sb.Append(FormattedMessage.EscapeText(plainText[pos..bestIdx]));

            var matched = FormattedMessage.EscapeText(plainText.Substring(bestIdx, bestLen));
            sb.Append($"[color={HighlightColorHex}][bold]{matched}[/bold][/color]");
            pos = bestIdx + bestLen;
        }

        return sb.ToString();
    }
}
