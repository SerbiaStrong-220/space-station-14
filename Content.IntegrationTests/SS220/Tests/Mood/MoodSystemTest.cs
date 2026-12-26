// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Lathe.Components;
using Content.Server.Lathe;
using Content.Server.Materials;
using Content.Server.Fluids.EntitySystems;
using Content.Server.SS220.Mood.Systems;
using Content.Shared.Alert;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.DoAfter;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition;
using Content.Shared.Power;
using Content.Shared.SS220.Lathe.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.SS220.ChangeSpeedDoAfters.Events;
using Content.Shared.SS220.Mood.Components;
using Content.Shared.SS220.Mood.Events;
using Content.Shared.SS220.Mood.Systems;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Tools.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.SS220.Tests.Mood;

/// <summary>Integration contract of mood: category ownership, lifetime, state progression and gameplay consumers.</summary>
public sealed class MoodSystemTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: MoodCoreDummy
  components:
  - type: Mood
  - type: Alerts
  - type: DoAfter
  - type: MovementSpeedModifier

- type: entity
  id: MoodCoreMedicalDummy
  parent: MoodCoreDummy
  components:
  - type: SolutionContainerManager
    solutions:
      medicine:
        maxVol: 100
  - type: Metabolizer
    stages: [Bloodstream]
    solutions:
      Bloodstream:
        solutionName: medicine
        solutionOnBody: false

- type: entity
  id: MoodCoreHungerDummy
  parent: MoodCoreDummy
  components:
  - type: Hunger

- type: entity
  id: MoodCorePositive
  parent: BaseMoodlet
  components:
  - type: Moodlet
    category: test
    change: 6
    duration: 2
    description: mood-moodlet-GoodFood

- type: entity
  id: MoodCoreNegative
  parent: BaseMoodlet
  components:
  - type: Moodlet
    category: test
    change: -21
    duration: 2
    description: mood-moodlet-BadFood

- type: entity
  id: MoodCoreOther
  parent: BaseMoodlet
  components:
  - type: Moodlet
    category: other
    change: 10
    description: mood-moodlet-Hug

- type: latheRecipe
  id: MoodCoreRecipe
  result: MoodCoreProduct
  completetime: 10
  materials:
    Steel: 1000

- type: latheRecipePack
  id: MoodCorePack
  recipes:
  - MoodCoreRecipe

- type: entity
  id: MoodCoreLathe
  components:
  - type: Lathe
    staticPacks:
    - MoodCorePack
  - type: MoodLatheBonus
  - type: MaterialStorage
  - type: Appearance

- type: entity
  id: MoodCoreProduct
";

    [Test]
    public async Task MoodletOwnershipRefreshAndExpiration()
    {
        var actor = await Spawn("MoodCoreDummy");
        var other = await Spawn("MoodCoreDummy");
        var mood = SEntMan.System<SharedMoodSystem>();
        EntityUid firstEffect = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(mood.TryAddMoodlet(actor, "MoodCorePositive"), Is.True);
            var state = SComp<MoodComponent>(actor);
            firstEffect = state.Moodlets["test"];
            Assert.That(state.Score, Is.EqualTo(6f));
            Assert.That(state.Mood, Is.EqualTo(MoodLevel.Happy));
            Assert.That(mood.TryAddMoodlet(actor, "MoodCoreOther"), Is.True);
            Assert.That(state.Score, Is.EqualTo(16f));
            Assert.That(state.Mood, Is.EqualTo(MoodLevel.Ecstatic));
            Assert.That(SComp<MoodComponent>(other).Score, Is.Zero);
            Assert.That(SEntMan.System<MoodSystem>().TryGetStatusReport(actor, out var report), Is.True);
            var plainText = report.ToString();
            var mentalState = Loc.GetString($"mood-sanity-feeling-{state.MentalState}");
            Assert.That(plainText, Does.StartWith(Loc.GetString("mood-report-title", ("state", mentalState))));
            Assert.That(plainText, Does.Contain(Loc.GetString("mood-feeling-Ecstatic")));
            Assert.That(plainText, Does.Contain(Loc.GetString("mood-moodlet-GoodFood")));
            Assert.That(plainText.Any(char.IsDigit), Is.False, "The IC report must not expose internal scores or timers.");
            Assert.That(report.ToMarkup(), Does.Contain("[color="));
            var displayedReport = FormattedMessage.FromMarkupOrThrow(report.ToMarkup());
            Assert.That(displayedReport.ToString(), Is.EqualTo(plainText),
                "Chat markup parsing must preserve the entire report, not only its heading.");

            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var orderId = new ProtoId<AlertOrderPrototype>("BaseAlertOrder");
            var moodId = new ProtoId<AlertPrototype>("Mood");
            var order = prototypes.Index(orderId);
            var moodAlert = prototypes.Index(moodId);
            foreach (var alert in prototypes.EnumeratePrototypes<AlertPrototype>())
            {
                if (alert.ID != moodId.Id)
                    Assert.That(order.Compare(moodAlert, alert), Is.LessThan(0), $"Mood must precede {alert.ID}.");
            }
        });

        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(mood.TryAddMoodlet(actor, "MoodCorePositive"), Is.True);
            Assert.That(SComp<MoodComponent>(actor).Moodlets["test"], Is.EqualTo(firstEffect));
        });
        await Pair.RunSeconds(1.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(firstEffect), Is.True, "Refresh must extend the original lifetime.");
            Assert.That(mood.TryAddMoodlet(actor, "MoodCoreNegative"), Is.True);
            Assert.That(SComp<MoodComponent>(actor).Score, Is.EqualTo(-11f));
            // Rapid category replacement within one tick must not resurrect an old queued-for-deletion effect.
            Assert.That(mood.TryAddMoodlet(actor, "MoodCorePositive"), Is.True);
            Assert.That(SComp<MoodComponent>(actor).Score, Is.EqualTo(16f));
            Assert.That(mood.TryRemoveMoodlet(actor, "other"), Is.True);
            Assert.That(SComp<MoodComponent>(actor).Score, Is.EqualTo(6f));
        });
        await Pair.RunSeconds(2.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodComponent>(actor).Moodlets, Is.Empty);
            Assert.That(SComp<MoodComponent>(actor).Score, Is.Zero);
            Assert.That(SComp<MoodComponent>(actor).Mood, Is.EqualTo(MoodLevel.Indifferent));
            Assert.That(SEntMan.System<MoodSystem>().TryGetStatusReport(actor, out var report), Is.True);
            Assert.That(report.ToString(), Does.Contain(Loc.GetString("mood-report-no-modifiers")));
        });
    }

    [Test]
    public async Task PausesAndComponentRemovalPreserveCoreContract()
    {
        var maps = SEntMan.System<SharedMapSystem>();
        EntityUid map = default;
        EntityUid actor = default;
        float sanity = 0f;
        await Server.WaitAssertion(() =>
        {
            map = maps.CreateMap();
            actor = SSpawnAtPosition("MoodCoreHungerDummy", new EntityCoordinates(map, Vector2.Zero));
            var mood = SEntMan.System<SharedMoodSystem>();
            Assert.That(mood.TryAddMoodlet(actor, "MoodCorePositive"), Is.True);
            Assert.That(mood.TryAdjustSanity(actor, -1000f), Is.True);
            sanity = SComp<MoodComponent>(actor).Sanity;
            maps.SetPaused(map, true);
        });
        await Pair.RunSeconds(3f);
        await Server.WaitAssertion(() =>
        {
            var state = SComp<MoodComponent>(actor);
            Assert.That(state.Sanity, Is.EqualTo(sanity));
            Assert.That(state.Moodlets.ContainsKey("test"), Is.True);
            maps.SetPaused(map, false);
        });
        await Pair.RunSeconds(0.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodComponent>(actor).Moodlets.ContainsKey("test"), Is.True,
                "Unpausing must shift the original expiration, not expire it immediately.");
        });
        await Pair.RunSeconds(2.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodComponent>(actor).Moodlets.ContainsKey("test"), Is.False);
            SEntMan.RemoveComponent<MoodComponent>(actor);
            Assert.That(SComp<MovementSpeedModifierComponent>(actor).WalkSpeedModifier, Is.EqualTo(1f));
            var hunger = SComp<HungerComponent>(actor);
            Assert.That(hunger.ActualDecayRate,
                Is.EqualTo(hunger.BaseDecayRate * hunger.HungerThresholdDecayModifiers[hunger.CurrentThreshold]).Within(0.00001f));
            SEntMan.DeleteEntity(map);
        });
    }

    [Test]
    public async Task WikiStatesSanityProgressionAndGameplayModifiers()
    {
        var actor = await Spawn("MoodCoreHungerDummy");
        var mood = SEntMan.System<SharedMoodSystem>();
        var hunger = SEntMan.System<HungerSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        float before = 0f;
        float rate = 0f;

        await Server.WaitAssertion(() =>
        {
            var scores = new[] { -20f, -19f, -14f, -9f, 0f, 2f, 6f, 10f, 15f };
            var rates = new[] { -0.4f, -0.25f, -0.15f, -0.05f, 0.1f, 0.15f, 0.2f, 0.25f, 0.4f };
            for (var i = 0; i < scores.Length; i++)
            {
                var level = SharedMoodSystem.ResolveMoodLevel(scores[i]);
                Assert.That((int)level, Is.EqualTo(i));
                Assert.That(SharedMoodSystem.ResolveSanityRate(level), Is.EqualTo(rates[i]));
            }
            var boundaries = new[] { 0f, 25f, 50f, 75f, 100f, 125f };
            for (var i = 0; i < boundaries.Length; i++)
            {
                Assert.That((int)SharedMoodSystem.ResolveSanityLevel(boundaries[i]), Is.EqualTo(i));
                Assert.That(mood.TryAdjustSanity(actor, boundaries[i] - SComp<MoodComponent>(actor).Sanity), Is.True);
                Assert.That(SEntMan.System<MoodSystem>().TryGetStatusReport(actor, out var report), Is.True);
                var mentalState = Loc.GetString($"mood-sanity-feeling-{(SanityLevel)i}");
                Assert.That(report.ToString(), Does.StartWith(Loc.GetString("mood-report-title", ("state", mentalState))));
                Assert.That(report.ToString().Any(char.IsDigit), Is.False);
            }

            var state = SComp<MoodComponent>(actor);
            hunger.SetHunger(actor, 125f);
            Assert.That(mood.TryAdjustSanity(actor, 1000f), Is.True);
            Assert.That(state.Sanity, Is.EqualTo(150f));
            Assert.That(state.MentalState, Is.EqualTo(SanityLevel.Great));
            Assert.That(SComp<MovementSpeedModifierComponent>(actor).WalkSpeedModifier, Is.EqualTo(1.05f));
            var decay = new HungerGetDecayMultiplierEvent(1f);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref decay);
            Assert.That(decay.Multiplier, Is.EqualTo(0.9f));
            Assert.That(SComp<HungerComponent>(actor).ActualDecayRate,
                Is.EqualTo(SComp<HungerComponent>(actor).BaseDecayRate * 0.9f).Within(0.00001f));

            Assert.That(mood.TryAdjustSanity(actor, -1000f), Is.True);
            Assert.That(state.Sanity, Is.Zero);
            Assert.That(SComp<MovementSpeedModifierComponent>(actor).WalkSpeedModifier, Is.EqualTo(0.85f));
            var beforeDoAfter = new BeforeDoAfterStartEvent(new DoAfterArgs(SEntMan, actor, 1f,
                new EatingDoAfterEvent(), null), 0);
            SEntMan.EventBus.RaiseLocalEvent(actor, beforeDoAfter);
            Assert.That(beforeDoAfter.Args.DelayModifier, Is.EqualTo(1.25f));

            SComp<MoodEpisodeComponent>(actor).Stage = MoodEpisodeStage.Depressive;
            var work = new DoAfterArgs(SEntMan, actor, 1f, new SimpleToolDoAfterEvent(), null) { Broadcast = true };
            Assert.That(SEntMan.System<SharedDoAfterSystem>().TryStartDoAfter(work), Is.False);
            Assert.That(SComp<DoAfterComponent>(actor).DoAfters, Is.Empty);
            var essential = new DoAfterArgs(SEntMan, actor, 1f, new EatingDoAfterEvent(), null) { Broadcast = true };
            Assert.That(SEntMan.System<SharedDoAfterSystem>().TryStartDoAfter(essential, out var id), Is.True);
            SEntMan.System<SharedDoAfterSystem>().Cancel(id.Value);

            Assert.That(mood.TryAdjustSanity(actor, 50f), Is.True);
            Assert.That(mood.TryAddMoodlet(actor, "MoodCoreNegative"), Is.True);
            mood.TryRemoveMoodlet(actor, "nutrition");
            state.NextUpdate = timing.CurTime + state.UpdateInterval;
            before = state.Sanity;
            rate = SharedMoodSystem.ResolveSanityRate(state.Mood);
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodComponent>(actor).Sanity, Is.EqualTo(before + rate).Within(0.03f));
        });
    }

    [Test]
    public async Task VisibleSceneMemoryAndAdaptation()
    {
        var testMap = await Pair.CreateTestMap();
        var maps = SEntMan.System<SharedMapSystem>();
        var fluids = SEntMan.System<PuddleSystem>();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();
        var grid = testMap.Tile.GridUid;
        var origin = testMap.Tile.GridIndices;
        EntityUid actor = default;
        EntityUid puddle = default;
        float afterFirstSight = 0f;
        float afterNewBlood = 0f;

        await Server.WaitAssertion(() =>
        {
            var gridComponent = SComp<MapGridComponent>(grid);
            for (var x = 0; x < 4; x++)
            {
                for (var y = 0; y < 4; y++)
                    maps.SetTile((grid, gridComponent), origin + new Vector2i(x, y), new Tile(1));
            }
            actor = SSpawnAtPosition("MoodCoreDummy", maps.GridTileToLocal(grid, gridComponent, origin));
            SComp<MoodComponent>(actor).NextUpdate = timing.CurTime + TimeSpan.FromDays(1);
            var memory = SComp<MoodVisualMemoryComponent>(actor);
            memory.PartialHabituation = TimeSpan.FromSeconds(2);
            memory.FullHabituation = TimeSpan.FromSeconds(4);
            Assert.That(fluids.TrySpillAt(maps.GridTileToLocal(grid, gridComponent, origin + new Vector2i(1, 0)),
                new Solution("Blood", 20), out puddle), Is.True);
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            afterFirstSight = SComp<MoodComponent>(actor).Sanity;
            Assert.That(afterFirstSight, Is.EqualTo(96f).Within(0.01f));
            Assert.That(SComp<MoodComponent>(actor).Score, Is.EqualTo(-6f).Within(0.01f));
            Assert.That(solutions.TryGetSolution(puddle, "puddle", out var source, out _), Is.True);
            var split = solutions.SplitSolution(source.Value, 10);
            Assert.That(fluids.TrySpillAt(maps.GridTileToLocal(grid, SComp<MapGridComponent>(grid),
                origin + new Vector2i(1, 1)), split, out _), Is.True);
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodComponent>(actor).Sanity, Is.EqualTo(afterFirstSight).Within(0.01f),
                "Splitting already seen blood into a neighboring tile must not cause another shock.");
            Assert.That(fluids.TrySpillAt(maps.GridTileToLocal(grid, SComp<MapGridComponent>(grid),
                origin + new Vector2i(2, 1)), new Solution("Blood", 20), out _), Is.True);
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            afterNewBlood = SComp<MoodComponent>(actor).Sanity;
            Assert.That(afterNewBlood, Is.LessThan(afterFirstSight), "New visible blood can still cause additional shock.");
        });
        await Pair.RunSeconds(3.1f);
        await Server.WaitAssertion(() =>
        {
            var state = SComp<MoodComponent>(actor);
            Assert.That(state.Sanity, Is.EqualTo(afterNewBlood).Within(0.01f));
            Assert.That(Math.Abs(state.Score), Is.LessThan(3f), "Continuous observation weakens the mood penalty.");
            SEntMan.System<SharedTransformSystem>().SetCoordinates(actor,
                maps.GridTileToLocal(grid, SComp<MapGridComponent>(grid), origin + new Vector2i(30, 30)));
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodVisualMemoryComponent>(actor).HasVisibleScene, Is.False);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(actor,
                maps.GridTileToLocal(grid, SComp<MapGridComponent>(grid), origin));
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodComponent>(actor).Sanity, Is.EqualTo(afterNewBlood).Within(0.01f),
                "Returning to the same remembered scene does not replay its shock.");
        });
    }

    [Test]
    public async Task EpisodeProgressionAndMetabolicTreatment()
    {
        var actor = await Spawn("MoodCoreMedicalDummy");
        var mood = SEntMan.System<SharedMoodSystem>();
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();

        await Server.WaitAssertion(() =>
        {
            var state = SComp<MoodComponent>(actor);
            mood.TryAdjustSanity(actor, -state.Sanity);
            // Isolate episode transitions from passive mood drift; treatment still uses real metabolism and game time.
            state.NextUpdate = timing.CurTime + TimeSpan.FromDays(1);
            var episode = SComp<MoodEpisodeComponent>(actor);
            episode.MaximumChance = 1f;
            episode.InitialDeepeningChance = 1f;
            episode.MaximumDeepeningChance = 1f;
            episode.CheckInterval = TimeSpan.FromSeconds(1);
            episode.DeepeningDelay = TimeSpan.FromSeconds(1);
            episode.RequiredTreatment = TimeSpan.FromSeconds(4);
            episode.RecoveryDuration = TimeSpan.FromSeconds(2);
            episode.NextCheck = timing.CurTime;
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodEpisodeComponent>(actor).Stage, Is.EqualTo(MoodEpisodeStage.Depressive));
        });
        await Pair.RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodEpisodeComponent>(actor).Stage, Is.EqualTo(MoodEpisodeStage.Deep));
            mood.TryAdjustSanity(actor, 80f);
        });
        await Pair.RunSeconds(3.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodEpisodeComponent>(actor).Stage, Is.EqualTo(MoodEpisodeStage.Deep),
                "Restoring sanity alone does not clear a deep episode.");
            Assert.That(solutions.TryGetSolution(actor, "medicine", out var medicine, out _), Is.True);
            Assert.That(solutions.TryAddReagent(medicine.Value, "Psicodine", 0.25), Is.True);
        });
        await Pair.RunSeconds(2.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MoodEpisodeComponent>(actor).TreatmentProgress, Is.EqualTo(TimeSpan.Zero),
                "A trace dose below the therapeutic condition must not count as treatment.");
            Assert.That(solutions.TryGetSolution(actor, "medicine", out var medicine, out _), Is.True);
            Assert.That(solutions.TryAddReagent(medicine.Value, "Psicodine", 10), Is.True);
        });
        await Pair.RunSeconds(2.1f);
        await Server.WaitAssertion(() =>
        {
            var episode = SComp<MoodEpisodeComponent>(actor);
            Assert.That(episode.Stage, Is.EqualTo(MoodEpisodeStage.Deep), "A dose does not immediately cure an episode.");
            Assert.That(episode.TreatmentProgress, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(episode.TreatmentProgress.TotalSeconds, Is.LessThanOrEqualTo(2.2));
        });
        await Pair.RunSeconds(6.1f);
        await Server.WaitAssertion(() =>
        {
            var episode = SComp<MoodEpisodeComponent>(actor);
            Assert.That(episode.Stage, Is.EqualTo(MoodEpisodeStage.None));
            Assert.That(episode.TreatmentProgress, Is.EqualTo(TimeSpan.Zero), "Treatment credit belongs to the ended episode.");
            Assert.That(SComp<MoodComponent>(actor).Sanity, Is.LessThanOrEqualTo(episode.TreatmentSanityCap));
        });
    }

    [Test]
    public async Task LatheReservationsCancellationAndPerItemSaving()
    {
        var actor = await Spawn("MoodCoreDummy");
        var lathe = await Spawn("MoodCoreLathe");
        var operatorWithoutMood = await Spawn(null);
        var mood = SEntMan.System<SharedMoodSystem>();
        var lathes = SEntMan.System<LatheSystem>();
        var materials = SEntMan.System<MaterialStorageSystem>();
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        var recipeId = new ProtoId<LatheRecipePrototype>("MoodCoreRecipe");
        var recipe = prototypes.Index(recipeId);

        await Server.WaitAssertion(() =>
        {
            var state = SComp<MoodComponent>(actor);
            state.MaterialSavingChance = 1f;
            Assert.That(mood.TryAdjustSanity(actor, 1000f), Is.True);
            Assert.That(materials.TryChangeMaterialAmount(lathe, "Steel", 10000), Is.True);
            Assert.That(lathes.TryAddToQueue(lathe, recipe, 2, user: actor), Is.True);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(8000));
            Assert.That(lathes.TryStartProducing(lathe), Is.True);
            lathes.FinishProducing(lathe);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(8050));
            lathes.AbortProduction(lathe);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(9050));
            Assert.That(SComp<LatheComponent>(lathe).Queue, Is.Empty);
            Assert.That(lathes.TryStartProducing(lathe), Is.False, "Refunded items cannot remain available for a free reprint.");
        });
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            // Reservation belongs to its operator: another operator cannot replace the bonus by merging orders.
            Assert.That(lathes.TryAddToQueue(lathe, recipe, 1, user: actor), Is.True);
            Assert.That(lathes.TryAddToQueue(lathe, recipe, 1), Is.True);
            Assert.That(SComp<LatheComponent>(lathe).Queue.Count, Is.EqualTo(2));
            var cancel = new LatheDeleteRequestMessage(0) { Actor = actor };
            lathes.OnLatheDeleteRequestMessage(lathe, SComp<LatheComponent>(lathe), ref cancel);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(8050));
            Assert.That(lathes.TryStartProducing(lathe), Is.True);
            lathes.FinishProducing(lathe);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(8050), "Anonymous orders have no mood bonus.");
            var machine = SComp<LatheComponent>(lathe);
            SEntMan.EnsureComponent<LatheOrderConfirmationComponent>(lathe);
            SEntMan.RemoveComponent<MoodLatheBonusComponent>(lathe);
            Assert.That(SEntMan.HasComponent<MoodComponent>(operatorWithoutMood), Is.False);
            Assert.That(lathes.TryPrepareOrder((lathe, machine), operatorWithoutMood, recipe.ID, 2, out var firstOffer), Is.True);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(8050), "An offer is not a paid order.");
            Assert.That(lathes.TryPrepareOrder((lathe, machine), operatorWithoutMood, recipe.ID, 2, out var offer), Is.True);
            Assert.That(lathes.TryConfirmOrder((lathe, machine), operatorWithoutMood, firstOffer.Token), Is.False,
                "A replacement offer invalidates the previous confirmation.");
            Assert.That(lathes.TryConfirmOrder((lathe, machine), actor, offer.Token), Is.False,
                "A different operator cannot confirm someone else's order.");
            Assert.That(lathes.TryConfirmOrder((lathe, machine), operatorWithoutMood, offer.Token), Is.True,
                "Confirmation must work without mood on either the machine or the operator.");
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(6050));
            Assert.That(lathes.TryConfirmOrder((lathe, machine), operatorWithoutMood, offer.Token), Is.False);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(6050), "Replays must not charge twice.");
            cancel = new LatheDeleteRequestMessage(0) { Actor = operatorWithoutMood };
            lathes.OnLatheDeleteRequestMessage(lathe, machine, ref cancel);
            var abort = new LatheAbortFabricationMessage { Actor = operatorWithoutMood };
            lathes.OnLatheAbortFabricationMessage(lathe, machine, ref abort);
            Assert.That(machine.CurrentRecipe, Is.Not.Null);
            Assert.That(machine.Queue, Has.Count.EqualTo(1));
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(6050));

            var reservation = SComp<LatheProducingComponent>(lathe).CurrentBatch;
            var lostPower = new PowerChangedEvent(false, 0f);
            SEntMan.EventBus.RaiseLocalEvent(lathe, ref lostPower);
            Assert.That(SComp<LatheProducingComponent>(lathe).ProductionPaused, Is.True);
            lathes.FinishProducing(lathe);
            Assert.That(SComp<LatheProducingComponent>(lathe).CurrentBatch, Is.SameAs(reservation));
            Assert.That(machine.Queue, Has.Count.EqualTo(1));
            var restoredPower = new PowerChangedEvent(true, 0f);
            SEntMan.EventBus.RaiseLocalEvent(lathe, ref restoredPower);
            Assert.That(SComp<LatheProducingComponent>(lathe).ProductionPaused, Is.False);
            lathes.FinishProducing(lathe);
            lathes.FinishProducing(lathe);
            Assert.That(machine.CurrentRecipe, Is.Null);
            Assert.That(machine.Queue, Is.Empty);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(6050));

            Assert.That(lathes.TryPrepareOrder((lathe, machine), operatorWithoutMood, recipe.ID, 1, out offer), Is.True);
            machine.MaterialUseMultiplier *= 0.5f;
            Assert.That(lathes.TryConfirmOrder((lathe, machine), operatorWithoutMood, offer.Token), Is.False);
            Assert.That(materials.GetMaterialAmount(lathe, "Steel"), Is.EqualTo(6050), "A changed price requires a new offer.");
            machine.MaterialUseMultiplier *= 2f;

            // Clean up products created by the real fabrication system, not GameTest spawn helpers.
            var products = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
            while (products.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "MoodCoreProduct")
                    SEntMan.QueueDeleteEntity(uid);
            }
        });
    }
}
