// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.SS220.Forensics.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.SS220.Forensics;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.SS220.Forensics.Systems;

/// <summary>
/// Records individual glove contact traces independently of fingerprints and fibers.
/// </summary>
public sealed partial class GloveMicroFiberSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GloveMicroFiberComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<GloveMicroFiberComponent> ent, ref MapInitEvent args)
    {
        EnsureCode(ent.Comp);
    }

    private string EnsureCode(GloveMicroFiberComponent component)
    {
        if (component.Code != null)
            return component.Code;

        var bytes = new byte[16];
        _random.NextBytes(bytes);
        component.Code = Convert.ToHexString(bytes);
        return component.Code;
    }

    /// <summary>
    /// Obtains a glove's permanent identity and a snapshot of its prototype for contact evidence or a physical sample.
    /// </summary>
    public bool TryGetTrace(Entity<GloveMicroFiberComponent?> ent, out GloveMicroFiberTrace trace)
    {
        trace = default;
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!ent.Comp.Enabled)
            return false;

        EntProtoId? prototypeId = MetaData(ent).EntityPrototype?.ID;
        if (TryComp<ChameleonClothingComponent>(ent, out var chameleon) && chameleon.Default != null)
            prototypeId = chameleon.Default;

        trace = new GloveMicroFiberTrace(EnsureCode(ent.Comp), prototypeId);
        return true;
    }

    /// <summary>
    /// Retains the identity when cutting gloves into another pair of gloves.
    /// Does not turn cloth or other butchering products into sources of glove microfibers.
    /// </summary>
    public void TransferCode(Entity<GloveMicroFiberComponent?> source, Entity<GloveMicroFiberComponent?> target)
    {
        if (!Resolve(source, ref source.Comp, false))
            return;

        if (!Resolve(target, ref target.Comp, false))
            return;

        target.Comp.Code = EnsureCode(source.Comp);
    }
}
