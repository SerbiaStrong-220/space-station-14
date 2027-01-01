// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;

namespace Content.Shared.SS220.Forensics;

/// <summary>
/// Matches individual source codes for both the analyzer display and its printed comparison report.
/// </summary>
public static class MicroFiberComparison
{
    /// <summary>
    /// Groups all recorded appearances of each pair in the order they appear in the sample.
    /// </summary>
    public static List<IGrouping<string, GloveMicroFiberTrace>> GroupGloves(List<GloveMicroFiberTrace> traces)
    {
        return [.. traces.GroupBy(static trace => trace.Code, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Returns one group per shared code, including distinct appearances from both samples.
    /// </summary>
    public static List<IGrouping<string, GloveMicroFiberTrace>> FindGloveMatches(
        List<GloveMicroFiberTrace> first,
        List<GloveMicroFiberTrace> second)
    {
        var common = first.Select(static trace => trace.Code).ToHashSet(StringComparer.Ordinal);
        common.IntersectWith(second.Select(static trace => trace.Code));
        if (common.Count == 0)
            return [];

        List<GloveMicroFiberTrace> matches = [];
        foreach (var trace in first.Union(second))
        {
            if (common.Contains(trace.Code))
                matches.Add(trace);
        }

        return GroupGloves(matches);
    }

    /// <summary>
    /// Returns one storage trace per shared ordinal code, retaining the first sample's order and appearance.
    /// </summary>
    public static List<StorageMicroFiberTrace> FindStorageMatches(
        List<StorageMicroFiberTrace> first,
        List<StorageMicroFiberTrace> second)
    {
        var remaining = second.Select(static trace => trace.Code).ToHashSet(StringComparer.Ordinal);
        List<StorageMicroFiberTrace> matches = [];
        foreach (var trace in first)
        {
            if (!remaining.Remove(trace.Code))
                continue;

            matches.Add(trace);
        }

        return matches;
    }
}
