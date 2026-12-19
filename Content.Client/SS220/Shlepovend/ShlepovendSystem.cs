using Content.Shared.Roles;
using Content.Shared.SS220.Shlepovend;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.Shlepovend;

public sealed class ShlepovendSystem : SharedShlepovendSystem
{
    public int Tokens { get; private set; } = 0;
    public ProtoId<JobPrototype>? Job { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<ShlepovendStateMsg>(OnState);
    }

    private void OnState(ShlepovendStateMsg args)
    {
        Tokens = args.Tokens;
        Job = args.Job;
    }
}
