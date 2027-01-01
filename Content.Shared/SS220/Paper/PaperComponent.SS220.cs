// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.Paper;

public sealed partial class PaperComponent
{
    /// <summary>
    /// Expand document placeholders such as %time when writing or copying this paper.
    /// Preformatted reports preserve the recorded text verbatim.
    /// </summary>
    [DataField]
    public bool ParseDocumentTags = true;
}
