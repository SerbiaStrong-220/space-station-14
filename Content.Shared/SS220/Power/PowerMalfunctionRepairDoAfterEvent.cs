// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Power;

[Serializable, NetSerializable]
public sealed partial class PowerMalfunctionRepairDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// Controller revision when the repair started.
    /// Prevents the repair from clearing a newer fault or Malf AI capture.
    /// </summary>
    [DataField]
    public int Revision;

    public PowerMalfunctionRepairDoAfterEvent(int revision)
    {
        Revision = revision;
    }

    public override DoAfterEvent Clone()
    {
        return this;
    }
}
