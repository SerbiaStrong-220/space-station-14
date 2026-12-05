// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Lidgren.Network;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Preferences;

public sealed class MsgSponsorCharacterSaveResult : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.Command;

    public int Slot;
    public LocId? Error;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        Slot = buffer.ReadInt32();
        var error = buffer.ReadString();
        Error = error.Length == 0 ? (LocId?) null : new LocId(error);
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(Slot);
        buffer.Write(Error?.Id ?? string.Empty);
    }
}
