// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Stealth.Components;

namespace Content.Shared.SS220.StealthProvider;

[RegisterComponent, UnsavedComponent]
public sealed partial class ProvidedStealthComponent : Component
{
    /// <summary>Server-side sources currently granting stealth to this entity.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> StealthProviders = [];

    // Only the exact effect components created by this system may be removed by it.
    internal bool EffectsNeedRefresh = true;
    internal StealthComponent? OwnedStealth;
    internal StealthOnMoveComponent? OwnedMovementStealth;
}
