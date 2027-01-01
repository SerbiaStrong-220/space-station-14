// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Shared.SS220.Audio;

/// <summary>Shared scope rules for audio occlusion and server-authoritative speech intelligibility.</summary>
public sealed class SharedSoundOcclusionSystem : EntitySystem
{
    private EntityQuery<IgnoreSoundOcclusionComponent> _ignoreQuery;
    private EntityQuery<TransformComponent> _transformQuery;

    public override void Initialize()
    {
        base.Initialize();
        _ignoreQuery = GetEntityQuery<IgnoreSoundOcclusionComponent>();
        _transformQuery = GetEntityQuery<TransformComponent>();
    }

    public bool IsIgnored(EntityUid? uid)
    {
        if (uid == null)
            return false;

        if (_ignoreQuery.HasComp(uid))
            return true;

        return _transformQuery.TryComp(uid, out var transform) &&
            (_ignoreQuery.HasComp(transform.GridUid) || _ignoreQuery.HasComp(transform.MapUid));
    }
}
