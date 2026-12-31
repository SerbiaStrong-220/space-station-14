// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.EntityEffects;

/// <summary>
/// Describes the outcome of an effect, ordered from least to most evidence of application.
/// </summary>
public enum EntityEffectResult
{
    /// <summary>No handler ran, conditions failed, or a handler confirmed that nothing was applied.</summary>
    NotApplied,

    /// <summary>A legacy handler ran but does not report whether it changed anything. Treat this as a possible application.</summary>
    Unconfirmed,

    /// <summary>A handler explicitly confirmed that the effect was applied.</summary>
    Applied,
}
