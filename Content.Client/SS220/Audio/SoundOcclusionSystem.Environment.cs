// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Effects;

namespace Content.Client.SS220.Audio;

public sealed partial class SoundOcclusionSystem
{
    private void InitializeEnvironment()
    {
        SubscribeLocalEvent<AcousticListenerComponent, ComponentShutdown>(OnListenerShutdown);
    }

    internal static AcousticEnvironment GetEnvironment(AcousticGridComponent geometry, Vector2i center)
    {
        Span<int> distances = stackalloc int[4];
        distances.Clear();
        for (var direction = 0; direction < Neighbours.Length; direction++)
        {
            var cell = center;
            for (var step = 1; step <= 8; step++)
            {
                var next = cell + Neighbours[direction];
                var index = EdgeIndex(geometry, cell, next);
                if (index < 0 || float.IsNaN(geometry.Edges[index]))
                    break;
                if (geometry.Edges[index] > 0.5f)
                {
                    distances[direction] = step;
                    break;
                }

                cell = next;
            }
        }

        if (distances[0] > 0 && distances[2] > 0 && distances[0] + distances[2] <= 4 ||
            distances[1] > 0 && distances[3] > 0 && distances[1] + distances[3] <= 4)
            return AcousticEnvironment.Tunnel;
        return distances[0] > 0 && distances[1] > 0 && distances[2] > 0 && distances[3] > 0
            ? AcousticEnvironment.Room : AcousticEnvironment.Open;
    }

    private void ApplyEnvironment(AcousticListenerComponent listener, AcousticEnvironment environment)
    {
        if (listener.Environment == environment)
            return;

        listener.Environment = environment;
        if (environment == AcousticEnvironment.Open && listener.Effect == null)
            return;

        if (listener.Effect == null)
        {
            var effect = _audio.CreateEffect();
            var auxiliary = _audio.CreateAuxiliary();
            listener.Effect = effect.Entity;
            listener.Auxiliary = auxiliary.Entity;
            _audio.SetEffect(auxiliary.Entity, auxiliary.Component, effect.Entity);
        }

        if (!TryComp<AudioEffectComponent>(listener.Effect, out var effectComp))
            return;

        var preset = environment == AcousticEnvironment.Tunnel ? ReverbPresets.Hallway : ReverbPresets.Room;
        preset.Gain = environment switch
        {
            AcousticEnvironment.Room => 0.08f,
            AcousticEnvironment.Tunnel => 0.14f,
            _ => 0f,
        };
        _audio.SetEffectPreset(listener.Effect.Value, effectComp, preset);
    }

    private void OnListenerShutdown(Entity<AcousticListenerComponent> entity, ref ComponentShutdown args)
    {
        if (entity.Comp.Auxiliary is { } auxiliary)
        {
            var query = EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out var audio))
            {
                if (audio.Auxiliary == auxiliary)
                    _audio.SetAuxiliary(uid, audio, null);
            }
        }
        QueueDel(entity.Comp.Auxiliary);
        QueueDel(entity.Comp.Effect);
    }
}
