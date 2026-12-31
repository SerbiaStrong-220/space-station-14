# CrystallEdge / CrystallPunk-14 source acknowledgement

The modular spell, action-requirement and casting-presentation design in this feature is adapted from [CrystallEdge (CrystallPunk-14)](https://github.com/crystallpunk-14/crystall-punk-14), its contributors, and the original Space Wizards Federation codebase. The reference snapshot is [`5b6108377e40235c768be3ac6ffadb37a085f441`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/README.md), dated 2026-02-20. Its [LICENSE.TXT](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/LICENSE.TXT) and README grant MIT terms for code. No later code is included in this adaptation. The cast rune and impact sprite states imported from the same reference snapshot are separately licensed CC-BY-SA-4.0, by TheShuEd; the corresponding RSI metadata records the exact source and license. The SS220 implementation and its original additions are not a verbatim copy; nothing in the SS220 notices restricts the rights granted by the MIT license to the original CrystallEdge code or any MIT-derived portions.

Relevant refactors: [#1709](https://github.com/crystallpunk-14/crystall-punk-14/pull/1709) (TheShuEd, merged `4debb114e506c9c39513415b5b5ca861249c9187` on 2025-08-25) and [#1757](https://github.com/crystallpunk-14/crystall-punk-14/pull/1757) (TheShuEd, merged `930caa30b350d06195c6a5de9e9f68cb3e457ef3` on 2025-09-17; commit credits keronshb and Princess Cheeseballs/Pronana). Credit to all other contributors in the original history is preserved by the exact source links above, not claimed by SS220.

## Reference mapping

| SS220 area | MIT source used as design reference |
| --- | --- |
| `ActionRequirementsComponent`, `ActionRequirementsSystem` | [`CP14ActionSystem.Attempt.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/Actions/CP14ActionSystem.Attempt.cs), [`CP14ActionSystem.Examine.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/Actions/CP14ActionSystem.Examine.cs), [`CP14ActionSystem.Performed.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/Actions/CP14ActionSystem.Performed.cs), [`Components`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/Actions/Components) |
| `ModularActionComponent`, `ModularActionSystem` | [`CP14SharedActionSystem.ModularEffects.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/Actions/CP14SharedActionSystem.ModularEffects.cs), [`CP14SpellApplyEntityEffect.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/MagicSpell/Spells/CP14SpellApplyEntityEffect.cs), [`CP14SpellArea.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/MagicSpell/Spells/CP14SpellArea.cs), [`CP14SpellSpawnEntityOnTarget.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/MagicSpell/Spells/CP14SpellSpawnEntityOnTarget.cs), [`CP14SpellProjectile.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/MagicSpell/Spells/CP14SpellProjectile.cs) |
| `ActionTimelineComponent`, `ActionTimelineSystem`, `ActiveActionTimelineComponent`, `ActionTimelineMotionSystem` | [`CP14ActionSystem.DoAfters.cs` shared](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/Actions/CP14ActionSystem.DoAfters.cs), [`CP14ActionSystem.DoAfters.cs` server](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Server/_CP14/Actions/CP14ActionSystem.DoAfters.cs), [`CP14ActionDoAfterVisualsComponent.cs`](https://github.com/crystallpunk-14/crystall-punk-14/blob/5b6108377e40235c768be3ac6ffadb37a085f441/Content.Shared/_CP14/Actions/Components/CP14ActionDoAfterVisualsComponent.cs). The SS220 ordered keyframe and client-side sprite motion implementation is independent; the source reference concerns cast presentation and movement slowdown. |
| `SharedActionsSystem`, checked entity-effect outcomes, stamina, speech, magic and caller integration | Existing SS14 / SS220 code and original integration changes; not a CE source-file port. |

## Original MIT license notice

MIT License

Copyright (c) 2017-2025 Space Wizards Federation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.