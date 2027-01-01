// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.Chemistry.Components;
using Content.Shared.Forensics;

namespace Content.Shared.Chemistry.EntitySystems;

public sealed partial class InjectorSystem
{
    /// <summary>
    ///     Raises the DNA transfer as an event too, like implanters do, so liquid splatters leave
    ///     a little of the patient's blood on the needle. Forensics handles it like the direct call:
    ///     the same DNA is added once more to a set, so nothing changes for it.
    /// </summary>
    private void RaiseNeedleDnaEvent(Entity<InjectorComponent> injector, EntityUid target)
    {
        var ev = new TransferDnaEvent { Donor = target, Recipient = injector };
        RaiseLocalEvent(target, ref ev);
    }
}
