// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.CartridgeLoader.Cartridges;

/// <summary>
/// Marks a messenger cartridge with queued UI states or a full-state request requiring processing.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class ActiveMessengerClientCartridgeComponent : Component;
