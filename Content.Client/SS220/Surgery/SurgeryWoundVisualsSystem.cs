// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.Body;
using Content.Shared.SS220.Surgery;
using Content.Shared.SS220.Surgery.Components;
using Content.Shared.SS220.Surgery.Graph;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client.SS220.Surgery;

/// <summary>
/// Draws the wounds by the current nodes of the ongoing operations, the clothes put back on cover them.
/// </summary>
public sealed partial class SurgeryWoundVisualsSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SurgeryGraphSystem _surgeryGraph = default!;

    private const string BodyClothesLayer = "jumpsuit";
    private const string ExtremityClothesLayer = "gloves";
    private const string HeadClothesLayer = "mask";

    /// <summary>
    /// The organ a wound is on and the clothes layer it is drawn under.
    /// </summary>
    private static readonly Dictionary<SurgeryPuppetPart, (ProtoId<OrganCategoryPrototype> Organ, string ClothesLayer)> Zones = new()
    {
        { SurgeryPuppetPart.Head, ("Head", HeadClothesLayer) },
        { SurgeryPuppetPart.Eyes, ("Head", HeadClothesLayer) },
        { SurgeryPuppetPart.Mouth, ("Head", HeadClothesLayer) },
        { SurgeryPuppetPart.Torso, ("Torso", BodyClothesLayer) },
        { SurgeryPuppetPart.LowerTorso, ("Torso", BodyClothesLayer) },
        { SurgeryPuppetPart.LeftArm, ("ArmLeft", BodyClothesLayer) },
        { SurgeryPuppetPart.RightArm, ("ArmRight", BodyClothesLayer) },
        { SurgeryPuppetPart.LeftLeg, ("LegLeft", BodyClothesLayer) },
        { SurgeryPuppetPart.RightLeg, ("LegRight", BodyClothesLayer) },
        { SurgeryPuppetPart.LeftHand, ("HandLeft", ExtremityClothesLayer) },
        { SurgeryPuppetPart.RightHand, ("HandRight", ExtremityClothesLayer) },
        { SurgeryPuppetPart.LeftFoot, ("FootLeft", ExtremityClothesLayer) },
        { SurgeryPuppetPart.RightFoot, ("FootRight", ExtremityClothesLayer) },
    };

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SurgeryPatientComponent, AfterAutoHandleStateEvent>(OnPatientState);
        SubscribeLocalEvent<SurgeryWoundVisualsComponent, OrganInsertedIntoEvent>(OnOrganInserted);
        SubscribeLocalEvent<SurgeryWoundVisualsComponent, OrganRemovedFromEvent>(OnOrganRemoved);
    }

    private void OnPatientState(Entity<SurgeryPatientComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<SurgeryWoundVisualsComponent>(ent, out var visuals))
            Redraw((ent, visuals));
    }

    private void OnOrganInserted(Entity<SurgeryWoundVisualsComponent> ent, ref OrganInsertedIntoEvent args)
    {
        Redraw(ent);
    }

    private void OnOrganRemoved(Entity<SurgeryWoundVisualsComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (!TerminatingOrDeleted(ent))
            Redraw(ent);
    }

    private void Redraw(Entity<SurgeryWoundVisualsComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var spriteComp) || !TryComp<SurgeryPatientComponent>(ent, out var patient))
            return;

        var sprite = new Entity<SpriteComponent?>(ent, spriteComp);
        foreach (var layer in ent.Comp.AddedLayers)
        {
            _sprite.RemoveLayer(sprite, layer);
        }
        ent.Comp.AddedLayers.Clear();

        foreach (var (graphId, nodeName) in patient.OngoingSurgeries)
        {
            if (!_prototype.Resolve(graphId, out var graph)
                || !graph.TryGetNode(nodeName, out var node)
                || !Zones.TryGetValue(graph.TargetPart, out var zone)
                || !_body.HasOrganCategory(ent.Owner, zone.Organ)
                || GetWoundStage(ent, node) is not { } stage)
                continue;

            AddWound(ent, sprite, $"{graph.TargetPart}-{stage}", zone.ClothesLayer);
        }
    }

    private int? GetWoundStage(EntityUid patient, SurgeryGraphNode node)
    {
        foreach (var (organ, stage) in node.MissingOrganWoundStages)
        {
            if (!_body.HasOrganCategory(patient, organ))
                return stage;
        }

        return _surgeryGraph.WoundStage(node);
    }

    private void AddWound(Entity<SurgeryWoundVisualsComponent> ent, Entity<SpriteComponent?> sprite, string state, string clothesLayer)
    {
        var path = SpriteSpecifierSerializer.TextureRoot / ent.Comp.Sprite;
        if (!_resourceCache.TryGetResource<RSIResource>(path, out var rsi) || !rsi.RSI.TryGetState(state, out _))
            return;

        int? index = _sprite.LayerMapTryGet(sprite, clothesLayer, out var clothesIndex, false) ? clothesIndex : null;
        var layer = $"surgery-wound-{state}";
        _sprite.LayerMapSet(sprite, layer, _sprite.AddRsiLayer(sprite, state, rsi.RSI, index));
        ent.Comp.AddedLayers.Add(layer);
    }
}
