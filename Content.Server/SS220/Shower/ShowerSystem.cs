// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt
using Content.Server.Administration.Logs;
using Content.Server.Temperature.Systems;
using Content.Shared.Audio;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.SS220.Shower;
using Content.Shared.Temperature.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Shower;

/// <summary>
///     A running shower sprays its tank onto everyone standing under it. The spray is a touch reaction,
///     so it washes splatters off, puts fires out, hurts slime people with water, and so on;
///     it also warms or cools bodies toward the temperature set with a screwdriver.
/// </summary>
public sealed partial class ShowerSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAmbientSoundSystem _ambientSound = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private SharedToolSystem _tool = default!;

    // Reused lookup buffer, cleared before each spray
    private readonly HashSet<EntityUid> _targets = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShowerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ShowerComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<ShowerComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ShowerComponent, ShowerTemperatureDoAfterEvent>(OnTemperatureDoAfter);
        SubscribeLocalEvent<ShowerComponent, ExaminedEvent>(OnExamined);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveShowerComponent, ShowerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var shower, out var xform))
        {
            if (shower.NextSpray > now)
                continue;

            shower.NextSpray += shower.SprayInterval;
            Spray((uid, shower), xform);
        }
    }

    private void OnMapInit(Entity<ShowerComponent> ent, ref MapInitEvent args)
    {
        // A shower mapped as spraying starts for real
        ApplySpraying(ent);
    }

    private void OnActivate(Entity<ShowerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;

        if (!ent.Comp.Spraying && !HasLiquid(ent))
        {
            _popup.PopupEntity(Loc.GetString("shower-dry"), ent, args.User);
            return;
        }

        SetSpraying(ent, !ent.Comp.Spraying);
    }

    private void OnInteractUsing(Entity<ShowerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, ent.Comp.TemperatureTool))
            return;

        args.Handled = _tool.UseTool(args.Used,
            args.User,
            ent,
            (float) ent.Comp.TemperatureToolDelay.TotalSeconds,
            ent.Comp.TemperatureTool,
            new ShowerTemperatureDoAfterEvent());
    }

    private void OnTemperatureDoAfter(Entity<ShowerComponent> ent, ref ShowerTemperatureDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;

        ent.Comp.Temperature = ent.Comp.Temperature switch
        {
            ShowerTemperature.Normal => ShowerTemperature.Freezing,
            ShowerTemperature.Freezing => ShowerTemperature.Boiling,
            _ => ShowerTemperature.Normal,
        };

        _popup.PopupEntity(Loc.GetString("shower-temperature-set",
                ("temperature", GetTemperatureName(ent.Comp.Temperature))),
            ent,
            args.User);

        // Freezing and boiling showers kill
        _adminLog.Add(LogType.Action,
            ent.Comp.Temperature == ShowerTemperature.Normal ? LogImpact.Low : LogImpact.Medium,
            $"{ToPrettyString(args.User):user} set {ToPrettyString(ent):shower} temperature to {ent.Comp.Temperature}");
    }

    private void OnExamined(Entity<ShowerComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        args.PushMarkup(Loc.GetString("shower-examine-temperature",
            ("temperature", GetTemperatureName(ent.Comp.Temperature))));
    }

    private void Spray(Entity<ShowerComponent> ent, TransformComponent xform)
    {
        if (!_solution.TryGetSolution(ent.Owner, ent.Comp.Solution, out var tank, out var tankSolution)
            || tankSolution.Volume <= 0)
        {
            // Out of liquid: turns itself off, the tank keeps refilling
            SetSpraying(ent, false);
            return;
        }

        var spray = _solution.SplitSolution(tank.Value, ent.Comp.SprayAmount);
        var temperature = ent.Comp.Temperatures.GetValueOrDefault(ent.Comp.Temperature, spray.Temperature);
        spray.Temperature = temperature;

        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        _targets.Clear();
        var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        _lookup.GetLocalEntitiesIntersecting(grid, tile, _targets, flags: LookupFlags.Uncontained, gridComp: gridComp);

        foreach (var target in _targets)
        {
            // The shower itself, pipes, puddles and other fixtures of the floor are not under the water
            if (target == ent.Owner || Transform(target).Anchored)
                continue;

            _reactive.DoEntityReaction(target, spray, ReactionMethod.Touch);
            SprayWornItems(target, spray);
            ExchangeHeat(target, temperature, ent.Comp.HeatTransfer);
        }
    }

    private void SprayWornItems(EntityUid wearer, Solution spray)
    {
        if (!TryComp<InventoryComponent>(wearer, out var inventory))
            return;

        var enumerator = _inventory.GetSlotEnumerator((wearer, inventory));
        while (enumerator.NextItem(out var item))
        {
            _reactive.DoEntityReaction(item, spray, ReactionMethod.Touch);
        }
    }

    private void ExchangeHeat(EntityUid target, float temperature, float transfer)
    {
        if (!TryComp<TemperatureComponent>(target, out var targetTemperature))
            return;

        var heat = (temperature - targetTemperature.CurrentTemperature)
                   * _temperature.GetHeatCapacity(target, targetTemperature)
                   * transfer;
        _temperature.ChangeHeat(target, heat, temperature: targetTemperature);
    }

    private void SetSpraying(Entity<ShowerComponent> ent, bool spraying)
    {
        if (ent.Comp.Spraying == spraying)
            return;

        ent.Comp.Spraying = spraying;
        _audio.PlayPvs(spraying ? ent.Comp.StartSound : ent.Comp.StopSound, ent);
        ApplySpraying(ent);
    }

    private void ApplySpraying(Entity<ShowerComponent> ent)
    {
        if (ent.Comp.Spraying)
        {
            EnsureComp<ActiveShowerComponent>(ent);
            ent.Comp.NextSpray = _timing.CurTime;
        }
        else
        {
            RemComp<ActiveShowerComponent>(ent);
        }

        _appearance.SetData(ent, ShowerVisuals.Running, ent.Comp.Spraying);
        _ambientSound.SetAmbience(ent, ent.Comp.Spraying);
    }

    private bool HasLiquid(Entity<ShowerComponent> ent)
    {
        return _solution.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution) && solution.Volume > 0;
    }

    private string GetTemperatureName(ShowerTemperature temperature)
    {
        return temperature switch
        {
            ShowerTemperature.Freezing => Loc.GetString("shower-temperature-freezing"),
            ShowerTemperature.Boiling => Loc.GetString("shower-temperature-boiling"),
            _ => Loc.GetString("shower-temperature-normal"),
        };
    }
}
