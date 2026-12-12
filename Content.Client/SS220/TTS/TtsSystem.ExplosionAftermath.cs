// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.SS220.ExplosionAftermath;
using Content.Shared.SS220.ExplosionAftermath;
using Content.Shared.StatusEffectNew;

namespace Content.Client.SS220.TTS;

public sealed partial class TtsSystem
{
    [Dependency] private StatusEffectsSystem _blastStatus = default!;

    private void InitializeBlastHearingLoss()
    {
        UpdatesAfter.Add(typeof(BlastHearingLossSystem));
    }

    private bool HasBlastHearingLoss()
    {
        return _player.LocalEntity is { } listener
            && _blastStatus.HasStatusEffect(listener, BlastHearingLossComponent.EffectPrototype);
    }
}
