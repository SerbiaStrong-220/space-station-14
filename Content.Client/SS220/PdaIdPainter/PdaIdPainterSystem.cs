using Content.Client.PDA;
using Content.Shared.SS220.PdaIdPainter;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.SS220.PdaIdPainter;

public sealed partial class PdaIdPainterSystem : SharedPdaIdPainterSystem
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

        SubscribeLocalEvent<PdaIdPainterTargetComponent, AfterAutoHandleStateEvent>(HandleState);
    }

    private void HandleState(Entity<PdaIdPainterTargetComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.NewProto is { } paint)
            UpdateVisuals(paint, ent.Owner);

        if (TryComp<SpriteComponent>(ent, out var sprite))
            RefreshSticker((ent.Owner, sprite), ent.Comp);
    }

    internal void RefreshSticker(Entity<SpriteComponent> card, PdaIdPainterTargetComponent? target = null)
    {
        if (!Resolve(card.Owner, ref target, logMissing: false))
            return;

        var cardSprite = (card.Owner, card.Comp);
        if (target.Sticker is not { } sticker)
        {
            _sprite.RemoveLayer(cardSprite, Layers.Sticker, logMissing: false);
            return;
        }

        if (sticker is not SpriteSpecifier.EntityPrototype source)
        {
            var layer = _sprite.LayerMapReserve(cardSprite, Layers.Sticker);
            _sprite.LayerSetSprite(cardSprite, layer, sticker);
            return;
        }

        if (!_prototypes.TryIndex<EntityPrototype>(source.EntityPrototypeId, out var prototype) ||
            !prototype.TryGetComponent(out SpriteComponent? stickerSprite, _factory) ||
            !_sprite.TryGetLayer((stickerSprite.Owner, stickerSprite), 0, out var stickerLayer, logMissing: false))
            return;

        var rsi = stickerLayer.State.IsValid ? stickerLayer.ActualRsi : null;
        if (rsi == null && stickerLayer.Texture == null)
            return;

        var index = _sprite.LayerMapReserve(cardSprite, Layers.Sticker);
        if (rsi != null)
            _sprite.LayerSetRsi(cardSprite, index, rsi, stickerLayer.State);
        else
            _sprite.LayerSetTexture(cardSprite, index, stickerLayer.Texture);
    }

    protected override void UpdateSprite(EntityUid uid, EntityPrototype proto)
    {
        base.UpdateSprite(uid, proto);

        if (TryComp(uid, out SpriteComponent? sprite)
            && proto.TryGetComponent(out SpriteComponent? otherSprite, _factory))
        {
            sprite.CopyFrom(otherSprite);
        }

        if (TryComp(uid, out IconComponent? icon)
            && proto.TryGetComponent(out IconComponent? otherIcon, _factory))
        {
            icon.Icon = otherIcon.Icon;
        }

        if (!TryComp(uid, out PdaBorderColorComponent? borderColor)
            || !proto.TryGetComponent(out PdaBorderColorComponent? otherBorderColor, _factory))
            return;

        borderColor.BorderColor = otherBorderColor.BorderColor;
        borderColor.AccentHColor = otherBorderColor.AccentHColor;
        borderColor.AccentVColor = otherBorderColor.AccentVColor;

    }
}
