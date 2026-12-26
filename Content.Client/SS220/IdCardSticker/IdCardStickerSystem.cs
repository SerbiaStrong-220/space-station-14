// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.SS220.IdCardSticker;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.IdCardSticker;

public sealed partial class IdCardStickerSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private enum Layers
    {
        Sticker,
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AppliedIdCardStickerComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<AppliedIdCardStickerComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<AppliedIdCardStickerComponent> card, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<SpriteComponent>(card, out var sprite))
            Refresh((card.Owner, sprite), card.Comp);
    }

    private void OnShutdown(Entity<AppliedIdCardStickerComponent> card, ref ComponentShutdown args)
    {
        if (TryComp<SpriteComponent>(card, out var sprite))
            _sprite.RemoveLayer((card.Owner, sprite), Layers.Sticker, logMissing: false);
    }

    internal void Refresh(Entity<SpriteComponent> card, AppliedIdCardStickerComponent? applied = null)
    {
        if (!Resolve(card.Owner, ref applied, logMissing: false) ||
            !_prototypes.TryIndex(applied.Sticker, out var prototype) ||
            !prototype.TryGetComponent(out SpriteComponent? sticker, _factory) ||
            sticker.BaseRSI is not { } rsi)
        {
            _sprite.RemoveLayer((card.Owner, card.Comp), Layers.Sticker, logMissing: false);
            return;
        }

        var layer = _sprite.LayerMapReserve((card.Owner, card.Comp), Layers.Sticker);
        _sprite.LayerSetRsi((card.Owner, card.Comp), layer, rsi, "icon");
    }
}
