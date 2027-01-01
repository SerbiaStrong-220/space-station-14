// © 2017-2025 Space Wizards Federation; © 2026 SerbiaStrong-220. CrystallEdge (MIT); see NOTICE.CrystallEdge.md.
// SPDX-License-Identifier: MIT

using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Mana;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(ManaSystem), Other = AccessPermissions.Read)]
public sealed partial class ManaComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [DataField, AutoNetworkedField, ViewVariables(VVAccess.ReadOnly)]
    public FixedPoint2 Current = 100;

    [DataField, AutoNetworkedField, ViewVariables(VVAccess.ReadOnly)]
    public FixedPoint2 Maximum = 100;
}
