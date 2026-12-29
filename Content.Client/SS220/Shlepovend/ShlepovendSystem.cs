// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Roles;
using Content.Shared.SS220.Shlepovend;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.Shlepovend;

public sealed class ShlepovendSystem : SharedShlepovendSystem
{
    public int Tokens { get; private set; }
    public ProtoId<JobPrototype>? Job { get; private set; }
    public event Action<bool>? StateChanged;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<ShlepovendStateMsg>(OnState);
    }

    private void OnState(ShlepovendStateMsg args)
    {
        var jobChanged = Job != args.Job;
        if (Tokens == args.Tokens && !jobChanged)
            return;

        Tokens = args.Tokens;
        Job = args.Job;
        StateChanged?.Invoke(jobChanged);
    }
}
