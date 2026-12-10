using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Exercises retired actors, presentation failures and test-preference isolation in native sessions.</summary>
/// <param name="testScene">The active native test host.</param>
public sealed class GodotCombatLifetimeTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Completed waves retire enemy state while old ground gold remains collectible after disk restoration.</summary>
    /// <returns>Completes after five real wave transitions and reconstruction in a fresh bootstrap.</returns>
    [Test]
    [Timeout(60000)]
    public async Task RetiredWavesKeepBoundedActorsAndCollectibleSavedGold()
    {
        var runtime = Runtime();
        var arena = Create(runtime);
        GameBootstrap restored = null;
        var directory = Path.Combine(Path.GetTempPath(), "rfh-lifetime-" + Guid.NewGuid().ToString("N"));
        try
        {
            var actorCount = 0;
            for (var wave = 1; wave <= 5; wave++)
            {
                runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
                await Until(() => arena.WaveNumber == wave && arena.Enemies.Count > 0);
                foreach (var enemy in arena.Enemies)
                {
                    enemy.Controls.ThinkingEnabled = false;
                    var actor = runtime.CombatState.Read(enemy.CombatantId, enemy.CombatantId).Source;
                    runtime.CombatState.UpdateCombatant(new(actor.Id, 0, actor.MaxHealth, actor.Armor,
                        actor.Evasion, actor.Resistances, actor.Effects, actor.Offense, actor.EvasionRating));
                }

                await Frames(3);
                var count = arena.CaptureRun().Combat.GetProperty("Actors").GetArrayLength();
                if (wave == 1)
                {
                    actorCount = count;
                }

                count.ShouldBe(actorCount);
            }

            var gold = arena.GoldDrops[0].Reward;
            Should.Throw<System.Collections.Generic.KeyNotFoundException>(() => runtime.CombatState.Read(gold.SourceId, gold.SourceId));
            var saved = arena.CaptureRun();
            RunSaveFiles.Validate(saved);
            RunSaveFiles.Write(RunSaveSlot.Manual, saved, directory);
            restored = GD.Load<PackedScene>("res://ArenaBootstrap.tscn").Instantiate<GameBootstrap>();
            restored.SkipTestDiscovery = true;
            restored.PendingRunSave = RunSaveFiles.Read(RunSaveSlot.Manual, directory);
            TestScene.GetTree().Root.AddChild(restored);
            restored.RunLoadSucceeded.ShouldBeTrue();
            var loaded = restored.GetChildren().OfType<GreyboxArena>().Single();
            var drop = loaded.GoldDrops.Single(value => value.Reward.SourceId == gold.SourceId);
            loaded.Player.GlobalPosition = drop.GlobalPosition;
            var before = restored.CombatState.ReadGoldWallet(loaded.Player.CombatantId).Balance;
            loaded.PickUpGold(drop.LootId).ShouldBeTrue();
            loaded.PickUpGold(drop.LootId).ShouldBeFalse();
            restored.CombatState.ReadGoldWallet(loaded.Player.CombatantId).Balance.ShouldBe(before + gold.Amount);
            RunSaveFiles.Validate(loaded.CaptureRun());
        }
        finally
        {
            restored?.Free();
            arena.Free();
            TestScene.GetTree().Paused = false;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    /// <summary>A failed combat observer cannot prevent periodic admission, ticks or effect expiry.</summary>
    /// <returns>Completes after a real attack has committed through the scene's delivery callback.</returns>
    [Test]
    public async Task PresentationFailureDoesNotInterruptPeriodicMechanics()
    {
        var runtime = Runtime();
        var arena = Create(runtime);
        try
        {
            runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
            await Until(() => arena.Enemies.Count > 0);
            foreach (var enemy in arena.Enemies)
            {
                enemy.Controls.ThinkingEnabled = false;
            }

            var target = arena.Enemies[0];
            var effect = new PeriodicDamageEffectDefinition(new(Guid.NewGuid()), [new(new(1, 2), 0, DamageType.Pure)],
                tickInterval: TimeSpan.FromSeconds(1), tickCount: 2);
            var definition = new RollForHonor.Application.Combat.Models.AttackDefinition("lifetime-observer-test",
                new(new(1, 20), 100, NaturalOutcomeShiftRules.Standard, [], [effect], AttackTags.None), TimeSpan.Zero, []);
            var started = runtime.Attacks.Start(Guid.NewGuid(), arena.Player.CombatantId, definition);
            arena.CombatResolved += FailingObserver;
            arena.Player.GetRequiredComponent<ProjectileAttack>().ResolveBody(started.Attack, target);
            runtime.CombatState.Read(target.CombatantId, target.CombatantId).Target.Effects.Count.ShouldBe(1);
            runtime.PeriodicEffects.CaptureSnapshot().Effects.Count(entry => entry.Target == target.CombatantId).ShouldBe(1);
            runtime._Process(2);
            runtime.PeriodicEffects.Advance(runtime.GameTime).Count.ShouldBe(2);
            runtime.CombatState.Read(target.CombatantId, target.CombatantId).Target.Effects.ShouldBeEmpty();
        }
        finally
        {
            arena.CombatResolved -= FailingObserver;
            arena.Free();
            TestScene.GetTree().Paused = false;
        }
    }

    /// <summary>The default store used by engine tests persists settings without modifying the player's actual preference file.</summary>
    [Test]
    public void TestPreferencesDoNotOverwritePlayerSettings()
    {
        var personalPath = ProjectSettings.GlobalizePath("user://presentation.cfg");
        var personal = File.Exists(personalPath) ? File.ReadAllBytes(personalPath) : null;
        var store = new PreferencesStore();
        var previous = store.Load();
        try
        {
            var sentinel = new PlayerPreferences(false, true, 0.123f)
            {
                Presentation = new() { AutoPauseMenus = true }
            };
            store.Save(sentinel).ShouldBe(Error.Ok);
            store.Load().MasterVolume.ShouldBe(0.123f);
            store.Load().Presentation.AutoPauseMenus.ShouldBeTrue();
            if (personal is null)
            {
                File.Exists(personalPath).ShouldBeFalse();
            }
            else
            {
                File.ReadAllBytes(personalPath).ShouldBe(personal);
            }
        }
        finally
        {
            store.Save(previous);
        }
    }

    private GameBootstrap Runtime() => TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();

    private static GreyboxArena Create(GameBootstrap runtime)
    {
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 946;
        arena.AutoGoldPickupEnabled = false;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        return arena;
    }

    private async Task Until(Func<bool> ready)
    {
        for (var index = 0; index < 120 && !ready(); index++)
        {
            await Frames(1);
        }

        ready().ShouldBeTrue();
    }

    private async Task Frames(int count)
    {
        for (var index = 0; index < count; index++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private static void FailingObserver(CombatResolution resolution) => throw new InvalidOperationException("Expected test observer failure");
}
