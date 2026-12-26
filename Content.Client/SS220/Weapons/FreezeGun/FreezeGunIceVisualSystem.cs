// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Client.Clickable;
using Content.Shared.SS220.Weapons.FreezeGun;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;

namespace Content.Client.SS220.Weapons.FreezeGun;

public sealed partial class FreezeGunIceVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IClickMapManager _clickMaps = default!;

    // Cache each RSI direction using the existing CPU click maps.
    private readonly Dictionary<(RSI.State State, RsiDirection Direction), Box2?> _opaqueBounds = new();

    public override void Shutdown()
    {
        base.Shutdown();
        _opaqueBounds.Clear();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var sprites = GetEntityQuery<SpriteComponent>();
        var eyeRotation = _eye.CurrentEye.Rotation;
        var query = EntityQueryEnumerator<FreezeGunIceVisualComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var ice, out var sprite, out var xform))
        {
            if (!sprites.TryGetComponent(xform.ParentUid, out var targetSprite) || !targetSprite.Visible)
            {
                _sprite.SetVisible((uid, sprite), false);
                continue;
            }

            // The effect is a separate child, so it never contributes to the target's bounds.
            var bounds = GetVisibleBounds(targetSprite, _transform.GetWorldRotation(xform.ParentUid), eyeRotation);
            if (bounds is not { } visible)
            {
                _sprite.SetVisible((uid, sprite), false);
                continue;
            }

            var size = visible.Size + new Vector2(ice.Padding * 2);
            var spriteScale = size / ice.InnerSize;

            _sprite.SetVisible((uid, sprite), true);

            if (sprite.Scale != spriteScale)
                _sprite.SetScale((uid, sprite), spriteScale);

            if (sprite.Offset != visible.Center)
                _sprite.SetOffset((uid, sprite), visible.Center);
        }
    }

    private Box2? GetVisibleBounds(SpriteComponent sprite, Angle worldRotation, Angle eyeRotation)
    {
        // Use the same direction and coordinate transforms as ClickableSystem.CheckClick.
        var relativeRotation = (worldRotation + eyeRotation).Reduced().FlipPositive();
        var cardinal = sprite.SnapCardinals ? relativeRotation.GetCardinalDir().ToAngle() : Angle.Zero;
        var rotation = sprite.NoRotation ? Angle.Zero : relativeRotation - cardinal;
        var spriteMatrix = sprite.LocalMatrix * Matrix3Helpers.CreateRotation(rotation);
        Box2? result = null;

        foreach (var item in sprite.AllLayers)
        {
            if (item is not SpriteComponent.Layer layer || !_sprite.IsVisible(layer))
                continue;

            Box2 bounds;
            if (layer.ActualState is { } state)
            {
                var dir = SpriteComponent.Layer.GetDirection(state.RsiDirections, relativeRotation);
                var textureDir = sprite.EnableDirectionOverride
                    ? sprite.DirectionOverride.Convert(state.RsiDirections)
                    : dir;
                textureDir = textureDir.OffsetRsiDir(layer.DirOffset);

                if (GetOpaqueBounds(state, textureDir) is not { } opaque)
                    continue;

                layer.GetLayerDrawMatrix(dir, out var layerMatrix);
                bounds = (layerMatrix * spriteMatrix).TransformBox(opaque);
            }
            else
            {
                bounds = spriteMatrix.TransformBox(_sprite.GetLocalBounds(layer));
            }

            result = result?.Union(bounds) ?? bounds;
        }

        return result;
    }

    private Box2? GetOpaqueBounds(RSI.State state, RsiDirection dir)
    {
        if (_opaqueBounds.TryGetValue((state, dir), out var cached))
            return cached;

        var minX = state.Size.X;
        var minY = state.Size.Y;
        var maxX = -1;
        var maxY = -1;

        // Union animation frames so the ice does not pulse with a walking animation.
        for (var frame = 0; frame < state.Delays.Length; frame++)
        {
            for (var y = 0; y < state.Size.Y; y++)
            {
                for (var x = 0; x < state.Size.X; x++)
                {
                    if (!_clickMaps.IsOccluding(state.RSI, state.StateId, dir, frame, new Vector2i(x, y)))
                        continue;

                    minX = Math.Min(minX, x);
                    minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x);
                    maxY = Math.Max(maxY, y);
                }
            }
        }

        Box2? bounds = null;
        if (maxX >= minX && maxY >= minY)
        {
            var half = state.Size / 2f;
            bounds = new Box2((minX - half.X) / EyeManager.PixelsPerMeter,
                (half.Y - maxY - 1) / EyeManager.PixelsPerMeter,
                (maxX + 1 - half.X) / EyeManager.PixelsPerMeter,
                (half.Y - minY) / EyeManager.PixelsPerMeter);
        }

        _opaqueBounds[(state, dir)] = bounds;
        return bounds;
    }
}
