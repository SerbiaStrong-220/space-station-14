// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Destructible;
using Content.Server.Power.Components;
using Content.Server.SS220.Banking.Components;
using Content.Server.Station.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Power;
using Content.Shared.SS220.Banking;
using Robust.Shared.Map;

namespace Content.Server.SS220.Banking.Systems;

public sealed partial class StationBankSystem
{
    private void InitializeServers()
    {
        SubscribeLocalEvent<BankServerComponent, MapInitEvent>(OnServerMapInit);
        SubscribeLocalEvent<BankServerComponent, ExaminedEvent>(OnServerExamined);
        SubscribeLocalEvent<BankServerComponent, PowerChangedEvent>(OnServerPower);
        SubscribeLocalEvent<BankServerComponent, AnchorStateChangedEvent>(OnServerAnchor);
        SubscribeLocalEvent<BankServerComponent, DamageChangedEvent>(OnServerDamage, after: [typeof(DestructibleSystem)]);
        SubscribeLocalEvent<BankServerComponent, ComponentShutdown>(OnServerShutdown);
        SubscribeLocalEvent<StationGridAddedEvent>(OnStationGridAdded);
        SubscribeLocalEvent<StationGridRemovedEvent>(OnStationGridRemoved);
    }

    private void OnServerExamined(Entity<BankServerComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        string status;
        if (!Transform(ent).Anchored)
            status = "bank-server-unanchored";
        else if (!TryComp<ApcPowerReceiverComponent>(ent, out var power) || !power.Powered || power.PowerDisabled)
            status = "bank-server-no-power";
        else if (TryComp<DestructibleComponent>(ent, out var damage) && damage.IsBroken)
            status = "bank-server-broken";
        else if (_station.GetOwningStation(ent.Owner) == null)
            status = "bank-server-no-station";
        else
            status = "bank-server-connected";

        args.PushMarkup(Loc.GetString(status));
    }

    private void OnServerMapInit(Entity<BankServerComponent> ent, ref MapInitEvent args) => UpdateServer(ent);

    private void OnServerPower(Entity<BankServerComponent> ent, ref PowerChangedEvent args) => UpdateServer(ent);

    private void OnServerAnchor(Entity<BankServerComponent> ent, ref AnchorStateChangedEvent args) => UpdateServer(ent);

    private void OnServerDamage(Entity<BankServerComponent> ent, ref DamageChangedEvent args) => UpdateServer(ent);

    private void OnServerShutdown(Entity<BankServerComponent> ent, ref ComponentShutdown args) => RefreshConsoles(ent);

    private void UpdateServer(Entity<BankServerComponent> server)
    {
        if (TryComp<ApcPowerReceiverComponent>(server, out var power) &&
            TryComp(server, out TransformComponent? transform) &&
            TryComp<DestructibleComponent>(server, out var damage))
        {
            var online = IsOperational(power, transform, damage);
            _appearance.SetData(server, BankServerVisuals.Online, online);

            if (server.Comp.LastOperational == online)
                return;

            server.Comp.LastOperational = online;
        }

        RefreshConsoles(server);
    }

    private void RefreshConsoles(EntityUid server)
    {
        if (!TryComp(server, out TransformComponent? transform))
            return;

        if (_station.GetOwningStation(server, transform) is { } station)
            RefreshStationConsoles(station);
    }

    private void OnStationGridAdded(StationGridAddedEvent args) => RefreshStationConsoles(args.Station, args.GridId);

    private void OnStationGridRemoved(StationGridRemovedEvent args) => RefreshStationConsoles(args.Station, args.GridId);
}
