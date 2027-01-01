// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Foldable;
using Robust.Shared.Containers;

namespace Content.Shared.Placeable;

public sealed partial class PlaceableSurfaceSystem
{
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private FoldableSystem _foldableSystem = default!;

    /// <summary>
    /// Surfaces inside containers or folded foldables must not accept items:
    /// placement uses the surface coordinates, which would parent items to the carrier.
    /// </summary>
    private bool CanPlaceOnSurface(EntityUid uid)
    {
        if (_containerSystem.IsEntityInContainer(uid))
            return false;

        if (HasComp<FoldableComponent>(uid) && _foldableSystem.IsFolded(uid))
            return false;

        return true;
    }
}
