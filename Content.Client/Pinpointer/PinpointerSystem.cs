using Content.Shared.Pinpointer;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client.Pinpointer;

//SS220-pinpointer-optimization begin
public sealed partial class PinpointerSystem : SharedPinpointerSystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    //SS220-pinpointer-optimization end

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // we want to show pinpointers arrow direction relative
        // to players eye rotation (like it was in SS13)

        // because eye can change it rotation anytime
        // we need to update this arrow in a update loop
        Angle? eyeRotation = null; //SS220-pinpointer-optimization
        var query = EntityQueryEnumerator<PinpointerComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var pinpointer, out var sprite))
        {
            //SS220-pinpointer-optimization begin
            if (!pinpointer.IsActive || !pinpointer.HasTarget)
                continue;
            eyeRotation ??= _eyeManager.CurrentEye.Rotation;
            var angle = pinpointer.ArrowAngle + eyeRotation.Value;
            //SS220-pinpointer-optimization end

            switch (pinpointer.DistanceToTarget)
            {
                case Distance.Close:
                case Distance.Medium:
                case Distance.Far:
                    _sprite.LayerSetRotation((uid, sprite), PinpointerLayers.Screen, angle);
                    break;
                default:
                    _sprite.LayerSetRotation((uid, sprite), PinpointerLayers.Screen, Angle.Zero);
                    break;
            }
        }
    }
}
