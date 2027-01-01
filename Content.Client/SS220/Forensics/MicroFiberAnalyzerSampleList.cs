// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using Content.Shared.SS220.Forensics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Forensics;

/// <summary>
/// Displays one row per source code for analyzer results and comparisons.
/// </summary>
public sealed class MicroFiberAnalyzerSampleList : BoxContainer
{
    /// <summary>
    /// Creates a vertical list whose spacing is configured by its containing view.
    /// </summary>
    public MicroFiberAnalyzerSampleList()
    {
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
    }

    /// <summary>
    /// Displays one row for all recorded appearances of the same pair of gloves.
    /// </summary>
    public void ShowGloveSamples(List<IGrouping<string, GloveMicroFiberTrace>> samples)
    {
        RemoveAllChildren();
        Visible = samples.Count > 0;
        foreach (var sample in samples)
        {
            AddChild(new MicroFiberAnalyzerSampleCard(sample));
        }
    }

    /// <summary>
    /// Displays the recorded storage samples.
    /// </summary>
    public void ShowStorageSamples(List<StorageMicroFiberTrace> samples)
    {
        RemoveAllChildren();
        Visible = samples.Count > 0;
        foreach (var sample in samples)
        {
            AddChild(new MicroFiberAnalyzerSampleCard(sample));
        }
    }
}
