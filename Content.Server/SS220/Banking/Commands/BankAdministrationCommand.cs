// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Server.Administration;
using Content.Server.SS220.Banking.Systems;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Server.SS220.Banking.Commands;

[AdminCommand(AdminFlags.Server)]
public sealed partial class BankAdministrationCommand : IConsoleCommand
{
    [Dependency] private IEntityManager _entities = default!;
    public string Command => "bankadmin";
    public string Description => "Управление экономикой станции от лица ЦК (права Server).";
    public string Help => "bankadmin stations | status <station> | rate <station> <job> <amount> | reset-rate <station> <job> | multiplier <station> <percent> | cargo-permille <station> <permille> | pause <station> <0|1> | fund <station> <budget> <signed amount> <reason> confirm | transfer <station> <source> <target> <amount> <reason> confirm";

    public void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var bank = _entities.System<StationBankSystem>();
        if (args is ["stations"])
        {
            shell.WriteLine(bank.DescribeBankingStations());
            return;
        }

        if (args.Length < 2 || !EntityUid.TryParse(args[1], out var station))
        {
            shell.WriteLine(Help);
            return;
        }

        if (args is ["status", _])
        {
            shell.WriteLine(bank.DescribeBankingStation(station));
            return;
        }

        var actor = shell.Player?.Name ?? "Server console";
        var success = args switch
        {
            ["rate", _, var job, var raw] when int.TryParse(raw, out var amount) =>
                bank.TrySetPayrollPolicy(station, "rate", job, amount, actor),
            ["reset-rate", _, var job] => bank.TrySetPayrollPolicy(station, "reset-rate", job, 0, actor),
            [var policy, _, var raw] when policy is "multiplier" or "cargo-permille" or "pause" && int.TryParse(raw, out var value) =>
                bank.TrySetPayrollPolicy(station, policy, "", value, actor),
            ["fund", _, var target, var raw, var reason, "confirm"] when int.TryParse(raw, out var delta) && ValidReason(reason) =>
                bank.TryAdjustOperatingBudget(station, target, delta, actor, reason.Trim()),
            ["transfer", _, var source, var target, var raw, var reason, "confirm"] when int.TryParse(raw, out var amount) && ValidReason(reason) =>
                bank.TryTransferOperatingBudget(station, source, target, amount, actor, reason.Trim()),
            _ => false
        };
        shell.WriteLine(success ? "Изменение выполнено и записано в аудит." : "Изменение отклонено. Проверьте станцию, диапазон, доступность банка и аргументы.");
    }

    private static bool ValidReason(string reason)
    {
        return reason.Trim().Length is >= 3 and <= 128 && !reason.Contains('\n') && !reason.Contains('\r');
    }
}
