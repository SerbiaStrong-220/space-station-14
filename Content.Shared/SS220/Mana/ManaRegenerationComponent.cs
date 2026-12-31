// © 2017-2025 Space Wizards Federation; © 2026 SerbiaStrong-220. CrystallEdge (MIT).
// SPDX-License-Identifier: MIT; see NOTICE.CrystallEdge.md.

using Content.Shared.FixedPoint;

namespace Content.Shared.SS220.Mana;

[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(ManaSystem))]
public sealed partial class ManaRegenerationComponent : Component
{
    [DataField]
    public FixedPoint2 Amount = 1;

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(3);

    [AutoPausedField]
    public TimeSpan NextUpdate;
}
