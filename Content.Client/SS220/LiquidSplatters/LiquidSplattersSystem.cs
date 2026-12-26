// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using System.Linq;
using System.Numerics;
using Content.Client.Inventory;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Inventory.Events;
using Content.Shared.SS220.LiquidSplatters;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Client.SS220.LiquidSplatters;

public sealed partial class LiquidSplattersSystem : SharedLiquidSplattersSystem
{
    private static readonly ProtoId<ShaderPrototype> Shader = "LiquidSplatters";
    private static readonly ProtoId<ShaderPrototype> DisplacedShader = "LiquidSplattersDisplaced";
    private static readonly ProtoId<ShaderPrototype> DisplacedDraw = "DisplacedDraw";

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedItemSystem _item = default!;

    private readonly Dictionary<EntityUid, ShaderInstance> _shaders = new();
    private readonly Dictionary<EntityUid, EquippedLayers> _equippedLayers = new();
    private readonly Dictionary<EntityUid, EquippedLayers> _heldLayers = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LiquidSplattersComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<LiquidSplattersComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<LiquidSplattersComponent, AfterAutoHandleStateEvent>(OnAfterAutoHandleState);
        SubscribeLocalEvent<LiquidSplattersComponent, EquipmentVisualsUpdatedEvent>(OnEquipmentVisualsUpdated);
        SubscribeLocalEvent<LiquidSplattersComponent, GotUnequippedEvent>(OnGotUnequipped);
        SubscribeLocalEvent<LiquidSplattersComponent, HeldVisualsUpdatedEvent>(OnHeldVisualsUpdated);
    }

    private void OnAfterAutoHandleState(Entity<LiquidSplattersComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        SetShader(ent, ent.Comp.Intensity > 0);
    }

    private void OnStartup(Entity<LiquidSplattersComponent> ent, ref ComponentStartup args)
    {
        TryRestoreEquippedLayers(ent);
        RefreshHeldVisuals(ent);
        SetShader(ent, ent.Comp.Intensity > 0);
    }

    private void OnShutdown(Entity<LiquidSplattersComponent> ent, ref ComponentShutdown args)
    {
        SetShader(ent, false);
        _equippedLayers.Remove(ent);
        _heldLayers.Remove(ent);
    }

    private void OnHeldVisualsUpdated(Entity<LiquidSplattersComponent> ent, ref HeldVisualsUpdatedEvent args)
    {
        if (args.RevealedLayers.Count > 0)
        {
            _heldLayers[ent] = new EquippedLayers(args.User, new HashSet<string>(args.RevealedLayers));
        }

        else if (!IsHeld(ent))
        {
            _heldLayers.Remove(ent);
            return;
        }

        SetShader(ent, ent.Comp.Intensity > 0);
    }

    private void RefreshHeldVisuals(EntityUid item)
    {
        if (IsHeld(item))
            _item.VisualsChanged(item);
    }

    private bool IsHeld(EntityUid item)
    {
        return _container.TryGetContainingContainer(item, out var container)
            && _hands.IsHolding(container.Owner, item);
    }

    private void OnEquipmentVisualsUpdated(Entity<LiquidSplattersComponent> ent, ref EquipmentVisualsUpdatedEvent args)
    {
        _equippedLayers[ent] = new EquippedLayers(args.Equipee, new HashSet<string>(args.RevealedLayers));
        SetShader(ent, ent.Comp.Intensity > 0);
    }

    private void OnGotUnequipped(Entity<LiquidSplattersComponent> ent, ref GotUnequippedEvent args)
    {
        if (!_equippedLayers.Remove(ent, out var equipped))
            return;

        ClearEquipmentLayerShaders(equipped);
    }

    // This is needed if component is created while the item is already equipped
    // I don't know how it works, but it does
    private void TryRestoreEquippedLayers(EntityUid item)
    {
        if (!_container.TryGetContainingContainer(item, out var container))
            return;

        var wearer = container.Owner;
        if (!TryComp<InventorySlotsComponent>(wearer, out var slots))
            return;

        if (!slots.VisualLayerKeys.TryGetValue(container.ID, out var layerKeys))
            return;

        _equippedLayers[item] = new EquippedLayers(wearer, new HashSet<string>(layerKeys));
    }

    private void SetShader(Entity<LiquidSplattersComponent> ent, bool enabled)
    {
        TryComp(ent, out SpriteComponent? sprite);

        if (!enabled)
        {
            if (sprite != null)
                ClearLayerShaders(sprite);

            if (_equippedLayers.TryGetValue(ent, out var equipped))
                ClearEquipmentLayerShaders(equipped);

            if (_heldLayers.TryGetValue(ent, out var held))
                ClearEquipmentLayerShaders(held);

            _shaders.Remove(ent);
            return;
        }

        if (!_shaders.TryGetValue(ent, out var shader))
        {
            shader = _proto.Index(Shader).InstanceUnique();
            _shaders[ent] = shader;
        }

        SetSplatterParameters(shader, ent.Comp);

        if (sprite != null)
            ApplyLayerShaders(sprite, shader);

        if (_equippedLayers.TryGetValue(ent, out var equippedLayers))
            ApplyEquipmentLayerShaders(equippedLayers, shader, ent.Comp);

        if (_heldLayers.TryGetValue(ent, out var heldLayers))
            ApplyEquipmentLayerShaders(heldLayers, shader, ent.Comp);
    }

    private static void SetSplatterParameters(ShaderInstance shader, LiquidSplattersComponent comp)
    {
        shader.SetParameter("intensity", comp.Intensity);
        shader.SetParameter("color", ToShaderColor(comp.Color));
        shader.SetParameter("color_darkness", comp.ColorDarkness);
    }

    private static void ClearLayerShaders(SpriteComponent sprite)
    {
        if (!sprite.AllLayers.Any())
            return;

        if (sprite[0] is not SpriteComponent.Layer layer || layer.ShaderPrototype != Shader.Id)
            return;

        sprite.LayerSetShader(0, null, null);
    }

    private static void ApplyLayerShaders(SpriteComponent sprite, ShaderInstance shader)
    {
        if (!sprite.AllLayers.Any())
            return;

        if (sprite[0] is not SpriteComponent.Layer layer || HasForeignShader(layer))
            return;

        sprite.LayerSetShader(0, shader, Shader.Id);
    }

    private void ApplyEquipmentLayerShaders(EquippedLayers equipped, ShaderInstance shader, LiquidSplattersComponent comp)
    {
        if (!TryComp(equipped.Wearer, out SpriteComponent? sprite))
            return;

        foreach (var key in equipped.LayerKeys)
        {
            if (!_sprite.LayerMapTryGet((equipped.Wearer, sprite), key, out var layerIndex, false))
                continue;

            if (sprite[layerIndex] is not SpriteComponent.Layer layer)
                continue;

            if (layer.ShaderPrototype == DisplacedDraw || layer.ShaderPrototype == DisplacedShader)
            {
                ApplyDisplacedLayerShader(sprite, layerIndex, layer, comp);
                continue;
            }

            if (HasForeignShader(layer))
                continue;

            sprite.LayerSetShader(layerIndex, shader, Shader.Id);
        }
    }

    private void ApplyDisplacedLayerShader(SpriteComponent sprite, int layerIndex, SpriteComponent.Layer layer, LiquidSplattersComponent comp)
    {
        if (layer.ShaderPrototype != DisplacedShader || layer.Shader is not { Mutable: true } displaced)
        {
            displaced = _proto.Index(DisplacedShader).InstanceUnique();
            sprite.LayerSetShader(layerIndex, displaced, DisplacedShader.Id);
        }

        SetSplatterParameters(displaced, comp);
    }

    // Layer already has another shader (e.g. unshaded glowing parts): don't override it
    private static bool HasForeignShader(SpriteComponent.Layer layer)
    {
        if (layer.ShaderPrototype == Shader)
            return false;

        return layer.ShaderPrototype != null || layer.Shader != null;
    }

    private void ClearEquipmentLayerShaders(EquippedLayers equipped)
    {
        if (!TryComp(equipped.Wearer, out SpriteComponent? sprite))
            return;

        foreach (var key in equipped.LayerKeys)
        {
            if (!_sprite.LayerMapTryGet((equipped.Wearer, sprite), key, out var layerIndex, false))
                continue;

            if (sprite[layerIndex] is not SpriteComponent.Layer layer)
                continue;

            if (layer.ShaderPrototype == Shader)
                sprite.LayerSetShader(layerIndex, null, null);
            else if (layer.ShaderPrototype == DisplacedShader)
                sprite.LayerSetShader(layerIndex, DisplacedDraw.Id);
        }
    }

    private static Vector3 ToShaderColor(Color color)
    {
        return new Vector3(color.R, color.G, color.B);
    }

    private sealed record EquippedLayers(EntityUid Wearer, HashSet<string> LayerKeys);
}
