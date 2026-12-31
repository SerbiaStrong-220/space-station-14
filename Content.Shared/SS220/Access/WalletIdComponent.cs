// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Access;

/// <summary>
/// Presents the first ID card in the wallet's storage.
/// </summary>
[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class WalletIdComponent : Component
{
    /// <summary>
    /// The server-selected first ID card in the wallet, shared with the client.
    /// </summary>
    [AutoNetworkedField]
    public EntityUid? SelectedCard;
}
