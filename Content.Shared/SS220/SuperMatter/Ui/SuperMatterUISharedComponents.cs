// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.SuperMatter.Ui;

public abstract partial class SharedSuperMatterObserverComponent : Component { }

/// <summary> We use this component to mark entities which can receiver </summary>
[NetworkedComponent]
public abstract partial class SharedSuperMatterObserverReceiverComponent : Component { }
