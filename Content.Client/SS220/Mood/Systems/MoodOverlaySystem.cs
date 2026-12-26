// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Client.Graphics;

namespace Content.Client.SS220.Mood.Systems;

public sealed partial class MoodOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        _overlays.AddOverlay(new MoodOverlay());
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<MoodOverlay>();
        base.Shutdown();
    }
}
