// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.CrewManifest;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.CrewManifest;

/// <summary>
///     Filters synthetic manifest entries by a search text.
/// </summary>
public static class SyntheticManifestFilter
{
    public static SyntheticManifestEntry[] Filter(
        SyntheticManifestEntry[] entries,
        string text,
        IPrototypeManager prototypeManager)
    {
        var result = new List<SyntheticManifestEntry>();
        foreach (var entry in entries)
        {
            var description = entry.ChassisName;
            if (description == null && prototypeManager.TryIndex(entry.JobIcon, out var jobIcon))
                description = jobIcon.LocalizedJobName;

            if (entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || description?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)
            {
                result.Add(entry);
            }
        }

        return result.ToArray();
    }
}

