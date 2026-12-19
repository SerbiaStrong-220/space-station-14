// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

#if DEBUG
using Content.Shared.Administration;
using Robust.Client.Graphics;
using Robust.Shared.Console;

namespace Content.Client.SS220.Audio;

[AnyCommand]
public sealed class AcousticDebugCommand : LocalizedCommands
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override string Command => "acoustic_debug";
    public override string Description => Loc.GetString("cmd-acoustic-debug-desc");
    public override string Help => Loc.GetString("cmd-acoustic-debug-help");

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length > 1 || args.Length == 1 && args[0] is not ("on" or "off"))
        {
            shell.WriteError(Help);
            return;
        }

        var enabled = args.Length == 0 ? !_overlays.HasOverlay<AcousticDebugOverlay>() : args[0] == "on";
        if (enabled && !_overlays.HasOverlay<AcousticDebugOverlay>())
            _overlays.AddOverlay(new AcousticDebugOverlay());
        else if (!enabled)
            _overlays.RemoveOverlay<AcousticDebugOverlay>();

        shell.WriteLine(Loc.GetString(enabled ? "cmd-acoustic-debug-enabled" : "cmd-acoustic-debug-disabled"));
    }
}
#endif
