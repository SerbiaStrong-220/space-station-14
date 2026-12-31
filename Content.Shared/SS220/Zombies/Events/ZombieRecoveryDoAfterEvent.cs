// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Zombies.Events;

[Serializable, NetSerializable]
public sealed partial class ZombieRecoveryDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetEntity Injector;

    public ZombieRecoveryDoAfterEvent(NetEntity injector)
    {
        Injector = injector;
    }

    private ZombieRecoveryDoAfterEvent()
    {
    }

    public override DoAfterEvent Clone() => new ZombieRecoveryDoAfterEvent(Injector);
}
