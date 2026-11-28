using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.CombatDemo;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Inventory;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Verifies independent pins, dragging and result-based combat inspection.</summary>
public sealed class GodotPinnedInspectionTest : TestClass
{
    /// <summary>Creates pinned-inspection integration checks.</summary>
    /// <param name="testScene">The engine test host.</param>
    public GodotPinnedInspectionTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>A pinned child survives parent closure, new roots and closing both source windows.</summary>
    /// <returns>Completes after native layout and dragging settle.</returns>
    [Test]
    public async Task PinnedCardsSurviveWindowsAndRetainDraggedPositions()
    {
        var arena = CreateArena();

        try
        {
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud.ToggleInventory();
            hud.ToggleCharacter();
            var stack = hud.GetNode<InspectionStack>("Root/Design/Inspections");
            stack.Open(CombatGlossary.Physical(), new Vector2(500, 100));
            stack.GetNode<RichTextLabel>("Level0/Card/Body").EmitSignal(RichTextLabel.SignalName.MetaClicked, "0");
            await Frames(3);
            var retained = stack.GetNode<InspectionPane>("Level1");
            retained.GetNode<Button>("Card/Pin").EmitSignal(BaseButton.SignalName.Pressed);
            retained.IsPinned.ShouldBeTrue();
            var handle = retained.GetNode<Control>("Card/DragHandle");
            using var down = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(20, 20) };
            handle.EmitSignal(Control.SignalName.GuiInput, down);
            var before = retained.Position;
            using var motion = new InputEventMouseMotion { Position = new Vector2(-60, 60) };
            handle.EmitSignal(Control.SignalName.GuiInput, motion);
            using var up = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false };
            handle.EmitSignal(Control.SignalName.GuiInput, up);
            retained.Position.ShouldBe(before + new Vector2(-80, 40));
            var moved = retained.Position;
            stack.GetNode<Button>("Level0/Card/Close").EmitSignal(BaseButton.SignalName.Pressed);
            stack.Count.ShouldBe(1);
            hud.ToggleInventory();
            hud.ToggleCharacter();
            await Frames(3);
            retained.IsVisibleInTree().ShouldBeTrue();
            retained.Position.ShouldBe(moved);
            retained.GetNode<RichTextLabel>("Card/Body").EmitSignal(RichTextLabel.SignalName.MetaClicked, "0");
            stack.Count.ShouldBe(2);
            stack.CloseLast().ShouldBeTrue();
            stack.Open(CombatGlossary.Armor(), new Vector2(200, 100));
            stack.Count.ShouldBe(2);
            stack.CloseLast().ShouldBeTrue();
            stack.Count.ShouldBe(1);
            stack.CloseLast().ShouldBeFalse();
            retained.GetNode<Button>("Card/Pin").EmitSignal(BaseButton.SignalName.Pressed);
            stack.Clear();
            stack.Count.ShouldBe(0);
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Affix-only stats appear once and never masquerade as implicit base properties.</summary>
    [Test]
    public void AffixOnlyDamageIsNotDuplicatedInBaseProperties()
    {
        var arena = CreateArena();

        try
        {
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud.ToggleInventory();
            hud.FindChild("oathkeeper-ring", true, false).EmitSignal(BaseButton.SignalName.Pressed);
            var text = hud.FindChild("ItemDetails", true, false).GetNode<RichTextLabel>("Card/Properties").GetParsedText();
            text.Split("all damage").Length.ShouldBe(2);
            text[..text.IndexOf("AFFIXES", StringComparison.Ordinal)].ShouldNotContain("all damage");
            text.ShouldContain("+5 mana");
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>The d20 control opens nested roll history, and journal links retain a real committed attack's arithmetic.</summary>
    /// <returns>Completes after actual physics contact commits the sample attack.</returns>
    [Test]
    public async Task DiceAndJournalUseTheSameRetainedCombatFacts()
    {
        var arena = CreateArena();
        var runtime = arena.GetParent<GameBootstrap>();
        var combat = GD.Load<PackedScene>("res://Game.tscn").Instantiate<CombatDemoScene>();
        combat.Position = new Vector3(0, 0, 200);
        runtime.AddChild(combat);

        try
        {
            var hud = arena.GetNode<ArenaHud>("Presentation");
            var history = hud.GetNode<ActionJournalPanel>("Root/Design/History");
            var input = runtime.CombatState.Read(combat.Source.CombatantId, combat.Target.CombatantId);
            combat.Fire();

            for (var frame = 0; frame < 180 && combat.LastContact is null; frame++)
            {
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            combat.LastContact.ShouldNotBeNull();
            history.Record("Player", combat.LastContact, input, "Target");
            hud._Process(0);
            var dice = hud.GetNode<DiceRollControl>("Root/Design/ActionBar/RollValue");
            var number = dice.GetNode<Label>("Value");
            number.Text.ShouldBe(history.LastRoll.ToString());
            number.HorizontalAlignment.ShouldBe(HorizontalAlignment.Center);
            number.VerticalAlignment.ShouldBe(VerticalAlignment.Center);
            number.GetRect().GetCenter().ShouldBe(new Vector2(48, 40));
            dice.EmitSignal(Control.SignalName.MouseEntered);
            ((FloatingTip)hud.FindChild("TextTooltip", true, false)).Visible.ShouldBeFalse();
            using var click = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true };
            dice._GuiInput(click);
            var stack = hud.GetNode<InspectionStack>("Root/Design/Inspections");
            stack.GetNode<Label>("Level0/Card/Title").Text.ShouldBe("Recent rolls");
            stack.GetNode<RichTextLabel>("Level0/Card/Body").EmitSignal(RichTextLabel.SignalName.MetaClicked, "0");
            stack.GetNode<RichTextLabel>("Level1/Card/Body").GetParsedText().ShouldContain("1d20");
            var retained = stack.GetNode<InspectionPane>("Level1");
            retained.GetNode<Button>("Card/Pin").EmitSignal(BaseButton.SignalName.Pressed);
            history.GetNode<RichTextLabel>("Journal/Entries").EmitSignal(RichTextLabel.SignalName.MetaClicked, "1");
            stack.Count.ShouldBe(2);
            stack.GetNode<Label>("Level0/Card/Title").Text.ShouldBe("Damage breakdown");
            var breakdown = stack.GetNode<RichTextLabel>("Level0/Card/Body");
            breakdown.GetParsedText().ShouldContain("Weapon dice");
            breakdown.GetParsedText().ShouldNotContain("ceil(");
            breakdown.GetParsedText().ShouldNotContain("Critical check");
            breakdown.GetParsedText().ShouldNotContain("Critical d20");
            breakdown.EmitSignal(RichTextLabel.SignalName.MetaClicked, "0");
            stack.Count.ShouldBe(2);
            CombatInspectionTopics.Damage(((ResolvedCombat)combat.LastContact.Impact.Outcome).Resolution.Result.Target).Links.Count.ShouldBe(0);
            history.CreateDiceHistoryTopic().Links.Count.ShouldBe(1);
        }
        finally
        {
            combat.Free();
            arena.Free();
        }
    }

    /// <summary>A real secondary hit retains its skill stage in one scrollable card across a locale change and pinning.</summary>
    /// <returns>Completes after physical contact and native card rendering.</returns>
    [Test]
    public async Task SecondaryDamageUsesOneLocalizedScrollableCard()
    {
        var arena = CreateArena();
        try
        {
            var state = arena.GetParent<GameBootstrap>().CombatState;
            var bow = state.ReadEquipment(arena.Player.CombatantId).OwnedItems.Values.Single(item => item.Base.Id == "ashen-longbow");
            new EquipmentService(state).EquipItem(arena.Player.CombatantId, bow.Id, EquipmentSlot.Weapon)
                .ShouldBe(RollForHonor.Application.Equipment.Models.EquipmentChangeStatus.Applied);
            var ring = state.ReadEquipment(arena.Player.CombatantId).OwnedItems.Values.Single(item => item.Base.Id == "oathkeeper-ring");
            new EquipmentService(state).EquipItem(arena.Player.CombatantId, ring.Id, EquipmentSlot.RingLeft)
                .ShouldBe(RollForHonor.Application.Equipment.Models.EquipmentChangeStatus.Applied);
            var target = arena.GetNode<DemoCombatant>("Targets/CourtyardTarget");
            target.Position = arena.Player.Position + Vector3.Forward * 4;
            ResolvedCombat committed = null;
            arena.Player.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, _, _) =>
            {
                if (contact.Impact is { IsCommitted: true, Outcome: ResolvedCombat result })
                {
                    committed = result;
                }
            };
            var start = arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(target.AimPoint);
            for (var frame = 0; frame < 180 && committed is null; frame++)
            {
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            committed.ShouldNotBeNull();
            var result = committed.Resolution.Result.Target;
            var stage = result.DamageResolution.AfterDefenses.Breakdown.Steps.Single(step => step.Type == DamageStepType.SkillBaseMultiplier);
            stage.Multiplier.ShouldBe(1.75m);
            var topic = CombatInspectionTopics.Damage(result);
            topic.Links.ShouldBeEmpty();
            var stack = arena.GetNode<InspectionStack>("Presentation/Root/Design/Inspections");
            stack.Open(topic, new Vector2(440, 24));
            var pane = stack.GetNode<InspectionPane>("Level0");
            pane.GetNode<Button>("Card/Pin").EmitSignal(BaseButton.SignalName.Pressed);
            var body = pane.GetNode<RichTextLabel>("Card/Body");

            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                await Frames(4);
                stack.Count.ShouldBe(1);
                pane.IsPinned.ShouldBeTrue();
                body.GetParsedText().ShouldContain(locale == "en" ? "Skill base damage" : "Базова шкода навички");
                body.GetParsedText().ShouldContain("×1.75");
                body.ScrollActive.ShouldBeTrue();
                pane.Size.Y.ShouldBeLessThanOrEqualTo(stack.Size.Y - 32);
                body.GetVScrollBar().Value = 0;
                await Capture($"damage-{locale}-top.png");
                body.GetVScrollBar().Value = body.GetVScrollBar().MaxValue;
                await Capture($"damage-{locale}-bottom.png");
            }
        }
        finally
        {
            TranslationServer.SetLocale("en");
            arena.Free();
        }
    }

    /// <summary>No-op defenses and critical checks stay hidden; real mitigation, weakness and critical scaling remain visible.</summary>
    [Test]
    public void DamageCardOnlyShowsEffectiveChanges()
    {
        foreach (var changed in new[] { false, true })
        {
            var raw = new DamagePacket([new(DamageType.Slashing, 10), new(DamageType.Fire, 8)]);
            var critical = changed ? new DamagePacket([new(DamageType.Slashing, 20), new(DamageType.Fire, 16)]) : raw;
            var armored = changed ? new DamagePacket([new(DamageType.Slashing, 12), new(DamageType.Fire, 16)]) : raw;
            var final = changed ? new DamagePacket([new(DamageType.Slashing, 12), new(DamageType.Fire, 20)]) : raw;
            var stages = new DamageBreakdown([
                new(DamageStepType.WeaponRoll, new DamagePacket([]), raw),
                new(DamageStepType.CriticalCheck, raw, critical, changed ? 2 : 1,
                    decisionRoll: new(new(1, 20), [20], 20)),
                new(DamageStepType.ArmorMitigation, critical, armored),
                new(DamageStepType.ResistanceMitigation, armored, final)
            ]);
            var result = new TargetCombatResult(new(Guid.NewGuid()), null, null,
                new(new(new DamageBreakdown(stages.Steps.Take(2).ToArray()), critical), new(stages, final)), [], false);
            var topic = CombatInspectionTopics.Damage(result);
            var text = string.Join("\n", topic.Facts.Select(fact => fact.Text));
            topic.Links.ShouldBeEmpty();
            text.ShouldNotContain("ceil(");
            text.ShouldNotContain("Critical check");
            text.ShouldNotContain("Critical d20");
            if (changed)
            {
                text.ShouldContain("Critical damage");
                text.ShouldContain("×2");
                text.ShouldContain("Armor reduction");
                text.ShouldContain("Slashing  20 → 12");
                text.ShouldContain("Resistance reduction");
                text.ShouldContain("Fire  16 → 20");
                text.ShouldNotContain("Fire  16 → 16");
            }
            else
            {
                text.ShouldNotContain("Critical damage");
                text.ShouldNotContain("Armor reduction");
                text.ShouldNotContain("Resistance reduction");
                text.ShouldNotContain("×1");
            }
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_DAMAGE_BREAKDOWN_CAPTURE_DIRECTORY");
        if (!string.IsNullOrEmpty(directory))
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, name)).ShouldBe(Error.Ok);
        }
    }

    private GreyboxArena CreateArena()
    {
        var runtime = TestScene.GetTree().Root.GetChildren()
            .OfType<GameBootstrap>()
            .Single();
        var arena = GD.Load<PackedScene>("res://Arena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        arena.Opponent.Controls.ThinkingEnabled = false;

        ArenaItemFixtures.UseAuthoredKit(arena);

        return arena;
    }

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
