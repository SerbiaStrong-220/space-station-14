// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.DeviceNetwork.Systems;

public sealed partial class DeviceNetworkSystem
{
    /// <summary>
    /// Adds a configured wireless transmitter when no network component exists.
    /// </summary>
    public void EnsureWirelessTransmitter(
        EntityUid uid,
        ProtoId<DeviceFrequencyPrototype> frequency)
    {
        if (HasComp<DeviceNetworkComponent>(uid))
            return;

        AddComp(uid, new DeviceNetworkComponent
        {
            NetIdEnum = DeviceNetworkComponent.DeviceNetIdDefaults.Wireless,
            TransmitFrequencyId = frequency.Id,
        });
    }
}
