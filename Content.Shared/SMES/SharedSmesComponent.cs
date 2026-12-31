using Robust.Shared.Serialization;

namespace Content.Shared.SMES;

[Serializable, NetSerializable]
public enum SmesVisuals
{
    LastChargeState,
    LastChargeLevel,
    PowerFlow, // SS220-port-smes-resprite
}

// SS220-port-smes-resprite begin
[Serializable, NetSerializable]
public enum SmesPowerFlow : byte
{
    Idle,
    Input,
    Output,
    InputAndOutput,
}
// SS220-port-smes-resprite end
