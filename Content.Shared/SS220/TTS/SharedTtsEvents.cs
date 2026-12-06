// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Shared.Radio;
using Content.Shared.SS220.Telepathy;
using Content.Shared.SS220.TTS.Prototypes;
using Content.Shared.SS220.TTS.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.TTS;

[Serializable, NetSerializable]
public sealed class RequestTtsVoiceTestEvent(ProtoId<TtsVoicePrototype> voiceId) : EntityEventArgs
{
    public readonly ProtoId<TtsVoicePrototype> VoiceId = voiceId;
}

[Serializable, NetSerializable]
public sealed class TtsClearAllQueuesMessage : EntityEventArgs { }

[Serializable, NetSerializable]
public sealed class ReceiveTtsCVarChanged(bool value) : EntityEventArgs
{
    public bool Value { get; init; } = value;
}

[ByRefEvent]
public readonly record struct TelepathySpokeEvent(
    EntityUid Source,
    string Message,
    EntityUid[] Receivers,
    ProtoId<TelepathyChannelPrototype> ChannelId,
    ProtoId<TelepathyChannelPrototype> HearingChannelPrototype);

[ByRefEvent]
public record struct TelepathyTtsSendAttemptEvent(
    ProtoId<TelepathyChannelPrototype> HearingChannelPrototype,
    bool Cancelled = false);

public sealed partial class RadioTtsSendAttemptEvent(RadioChannelPrototype channel) : CancellableEntityEventArgs
{
    public readonly RadioChannelPrototype Channel = channel;
}
