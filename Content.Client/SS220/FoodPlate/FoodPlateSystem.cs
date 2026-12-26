// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Client.Clickable;
using Content.Shared.SS220.FoodPlate;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.SS220.FoodPlate;

public sealed partial class FoodPlateSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IClickMapManager _clickMaps = default!;

    private const float PixelsPerMeter = 32f;
    private const int ClickPadding = 2;
    private readonly Dictionary<(RSI, RSI.StateId), Box2> _bounds = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FoodPlateComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FoodPlateComponent, EntInsertedIntoContainerMessage>(OnInsert);
        SubscribeLocalEvent<FoodPlateComponent, EntRemovedFromContainerMessage>(OnRemove);
        SubscribeLocalEvent<PlateableComponent, AppearanceChangeEvent>(OnFoodAppearance);
    }

    private void OnStartup(Entity<FoodPlateComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnInsert(Entity<FoodPlateComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == FoodPlateComponent.ContainerId)
            Refresh(ent);
    }

    private void OnRemove(Entity<FoodPlateComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == FoodPlateComponent.ContainerId)
            Refresh(ent);
    }

    private void OnFoodAppearance(Entity<PlateableComponent> ent, ref AppearanceChangeEvent args)
    {
        RefreshParent(ent);
    }

    public void RefreshParent(EntityUid food)
    {
        var parent = Transform(food).ParentUid;
        if (TryComp<FoodPlateComponent>(parent, out var plate) && plate.Initialized && plate.Contents.Contains(food))
            Refresh((parent, plate));
    }

    private void Refresh(Entity<FoodPlateComponent> ent)
    {
        if (!ent.Comp.Initialized || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        Entity<SpriteComponent?> target = (ent.Owner, sprite);
        var layerIndex = 0;
        while (_sprites.RemoveLayer(target, $"plate-food-{layerIndex}", false))
        {
            layerIndex++;
        }

        var items = new List<(SpriteComponent Sprite, Box2 Bounds)>();
        foreach (var food in ent.Comp.Contents.ContainedEntities)
        {
            if (TryComp<SpriteComponent>(food, out var source) && TryMeasure(source, out var bounds))
                items.Add((source, bounds));
        }

        if (items.Count == 0)
            return;

        var layout = _prototypes.Index(ent.Comp.Layout);
        // Keep insertion order so that the last item always occupies the foreground.
        var bestScale = 0f;
        var bestRows = new List<Vector2>();
        var bestCounts = Array.Empty<int>();
        foreach (var rows in layout.Rows)
        {
            if (rows.Count == 0 || rows.Count > items.Count)
                continue;

            var counts = new int[rows.Count];
            var remaining = items.Count;
            var totalWidth = 0f;
            foreach (var row in rows)
                totalWidth += row.X;

            var scale = 1f;
            for (var row = 0; row < rows.Count; row++)
            {
                var count = Math.Clamp((int) MathF.Round(remaining * rows[row].X / totalWidth),
                    1, remaining - (rows.Count - row - 1));
                counts[row] = count;
                var width = 0f;
                for (var j = 0; j < count; j++)
                {
                    var box = items[items.Count - remaining + j].Bounds;
                    width += box.Width;
                    scale = MathF.Min(scale, layout.MaxHeight / box.Height);
                }

                scale = MathF.Min(scale, rows[row].X / width);
                totalWidth -= rows[row].X;
                remaining -= count;
            }

            if (scale <= bestScale)
                continue;

            bestRows = rows;
            bestCounts = counts;
            bestScale = scale;
        }

        var nextLayer = 0;
        var index = 0;
        for (var row = 0; row < bestRows.Count; row++)
        {
            var end = index + bestCounts[row];
            var x = 0f;
            for (var j = index; j < end; j++)
                x -= items[j].Bounds.Width * bestScale / 2;

            for (; index < end; index++)
            {
                var (source, box) = items[index];
                var offset = new Vector2(x, bestRows[row].Y) - box.BottomLeft * bestScale;
                DrawLayers(target, source, bestScale, offset + new Vector2(0.5f, -1), true, ref nextLayer);
                DrawLayers(target, source, bestScale, offset, false, ref nextLayer);
                x += box.Width * bestScale;
            }
        }
    }

    private void DrawLayers(Entity<SpriteComponent?> target, SpriteComponent source, float scale, Vector2 offset,
        bool shadow, ref int nextLayer)
    {
        foreach (var entry in source.AllLayers)
        {
            if (entry is not SpriteComponent.Layer { Visible: true, Blank: false, ActualRsi: { } rsi } layer
                || layer.State.Name == null || layer.CopyToShaderParameters != null)
                continue;

            var index = _sprites.AddLayer(target, new SpriteSpecifier.Rsi(rsi.Path, layer.State.Name));
            _sprites.LayerMapSet(target, $"plate-food-{nextLayer++}", index);
            _sprites.LayerSetScale(target, index, layer.Scale * scale);
            _sprites.LayerSetRotation(target, index, layer.Rotation);
            _sprites.LayerSetColor(target, index, shadow ? Color.Black.WithAlpha(0.25f) : source.Color * layer.Color);
            _sprites.LayerSetOffset(target, index, offset / PixelsPerMeter + layer.Offset * scale);
        }
    }

    private bool TryMeasure(SpriteComponent sprite, out Box2 bounds)
    {
        bounds = default;
        var found = false;
        foreach (var entry in sprite.AllLayers)
        {
            if (entry is not SpriteComponent.Layer { Visible: true, Blank: false, ActualRsi: { } rsi } layer
                || layer.State.Name == null || layer.CopyToShaderParameters != null)
                continue;

            if (!_bounds.TryGetValue((rsi, layer.State), out var box))
            {
                box = MeasureState(rsi, layer.State);
                _bounds.Add((rsi, layer.State), box);
            }

            var offset = layer.Offset * PixelsPerMeter;
            var part = new Box2(box.BottomLeft * layer.Scale + offset, box.TopRight * layer.Scale + offset);
            bounds = found ? bounds.Union(part) : part;
            found = true;
        }

        return found && bounds.Width > 0 && bounds.Height > 0;
    }

    private Box2 MeasureState(RSI rsi, RSI.StateId state)
    {
        var size = rsi.Size;
        var min = new Vector2(size.X, size.Y);
        var max = Vector2.Zero;
        for (var y = 0; y < size.Y; y++)
        {
            for (var x = 0; x < size.X; x++)
            {
                if (!_clickMaps.IsOccluding(rsi, state, RsiDirection.South, 0, new Vector2i(x, y)))
                    continue;

                min = Vector2.Min(min, new Vector2(x, y));
                max = Vector2.Max(max, new Vector2(x + 1, y + 1));
            }
        }

        var half = new Vector2(size.X, size.Y) / 2;
        if (max == Vector2.Zero)
            return new Box2(-half, half);

        // Click maps include a two-pixel margin around opaque pixels.
        var padding = Vector2.Min(new Vector2(ClickPadding), (max - min - Vector2.One) / 2);
        min += padding;
        max -= padding;
        return new Box2(min.X - half.X, half.Y - max.Y, max.X - half.X, half.Y - min.Y);
    }
}
