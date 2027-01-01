// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.DoAfter;

public abstract partial class SharedDoAfterSystem
{
    /// <summary>
    /// Checks the identity of a running local event, not just its recyclable DoAfter ID.
    /// </summary>
    public bool IsRunningEvent(DoAfterId id, DoAfterEvent ev)
    {
        return TryComp<DoAfterComponent>(id.Uid, out var component) &&
               component.DoAfters.TryGetValue(id.Index, out var doAfter) &&
               ReferenceEquals(doAfter.Args.Event, ev) && !doAfter.Cancelled && !doAfter.Completed;
    }
}
