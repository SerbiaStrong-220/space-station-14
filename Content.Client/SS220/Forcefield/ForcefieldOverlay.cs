// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System.Numerics;
using Content.Shared.SS220.Forcefield.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.Forcefield;

public sealed partial class ForcefieldOverlay : Overlay
{
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly TransformSystem _transform;
    private readonly List<(EntityUid Uid, ForcefieldComponent Component)> _fields = new();
    private readonly List<Vector2> _vertexBuffer = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;
    public override bool RequestScreenTexture => true;

    private static readonly ProtoId<ShaderPrototype> ShaderProtoId = "Stealth";
    private readonly ShaderInstance _shader;

    public ForcefieldOverlay()
    {
        IoCManager.InjectDependencies(this);

        _transform = _entity.System<TransformSystem>();
        _shader = _prototype.Index(ShaderProtoId).InstanceUnique();

        ZIndex = (int) Shared.DrawDepth.DrawDepth.Overdoors;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _fields.Clear();
        if (_player.LocalEntity is not { } player)
            return false;

        // Preserve the local player's map filter. Do not copy the screen when there are no fields on it.
        var playerMap = _transform.GetMapId(player);
        var query = _entity.EntityQueryEnumerator<ForcefieldComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_transform.GetMapId(uid) == playerMap)
                _fields.Add((uid, comp));
        }

        return _fields.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        try
        {
            if (ScreenTexture == null)
                return;

            var handle = args.WorldHandle;
            foreach (var (uid, comp) in _fields)
            {
                var verts = comp.Params.Shape.GetTrianglesVerts();
                if (verts.Count <= 0)
                    continue;

                var (pos, rot) = _transform.GetWorldPositionRotation(uid);

                var reference = args.Viewport.WorldToLocal(pos);
                reference.X = -reference.X;

                _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
                _shader.SetParameter("reference", reference);
                var finalVisibility = Math.Clamp(comp.Params.Visibility, -1f, 1f);
                _shader.SetParameter("visibility", finalVisibility);

                handle.SetTransform(pos, rot);
                handle.UseShader(_shader);

                // The built-in shapes already cache their triangle lists. Only copy other implementations.
                if (verts is not List<Vector2> vertices)
                {
                    _vertexBuffer.Clear();
                    for (var i = 0; i < verts.Count; i++)
                        _vertexBuffer.Add(verts[i]);

                    vertices = _vertexBuffer;
                }

                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, vertices, Color.SkyBlue);
            }

            handle.UseShader(null);
            handle.SetTransform(Matrix3x2.Identity);
        }
        finally
        {
            // BeforeDraw is also invoked for additional viewports; never retain candidates between draws.
            _fields.Clear();
            _vertexBuffer.Clear();
        }
    }
}
