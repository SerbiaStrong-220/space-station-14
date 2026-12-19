// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Access.Components;
using Content.Shared.Interaction;
using Robust.Shared.Network;

namespace Content.Shared.SS220.IdCardSticker;

public sealed partial class SharedIdCardStickerSystem : EntitySystem
{
    [Dependency] private readonly INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IdCardStickerComponent, AfterInteractEvent>(OnApply);
    }

    private void OnApply(Entity<IdCardStickerComponent> sticker, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } card || !HasComp<IdCardComponent>(card))
            return;

        args.Handled = true;
        if (_net.IsClient || EntityManager.IsQueuedForDeletion(sticker) ||
            MetaData(sticker).EntityPrototype is not { } prototype)
            return;

        var applied = EnsureComp<AppliedIdCardStickerComponent>(card);
        applied.Sticker = prototype;
        Dirty(card, applied);
        QueueDel(sticker);
    }
}
