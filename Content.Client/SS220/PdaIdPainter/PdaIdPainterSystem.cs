using Content.Client.PDA;
using Content.Shared.SS220.PdaIdPainter;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.PdaIdPainter;

public sealed partial class PdaIdPainterSystem : SharedPdaIdPainterSystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PdaIdPainterTargetComponent, AfterAutoHandleStateEvent>(HandleState);
    }

    private void HandleState(Entity<PdaIdPainterTargetComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateVisuals(ent.Comp.NewProto, ent.Owner);
        ApplySticker(ent);
    }

    private void ApplySticker(Entity<PdaIdPainterTargetComponent> ent)
    {
        if (ent.Comp.StickerProto is not { } sticker ||
            !_prototypes.TryIndex(sticker, out var prototype) ||
            !prototype.TryGetComponent(out SpriteComponent? stickerSprite, _factory) ||
            !_sprite.TryGetLayer((stickerSprite.Owner, stickerSprite), 0, out var stickerLayer, logMissing: false) ||
            !_sprite.TryGetLayer(ent.Owner, 0, out var cardLayer, logMissing: false))
            return;

        if (stickerLayer.State.IsValid && stickerLayer.ActualRsi is { } rsi)
            _sprite.LayerSetRsi(cardLayer, rsi, stickerLayer.State);
        else if (stickerLayer.Texture is { } texture)
            _sprite.LayerSetTexture(cardLayer, texture);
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
