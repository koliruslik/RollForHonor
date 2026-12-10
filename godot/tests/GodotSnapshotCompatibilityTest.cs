using System.Text.Json;
using System.Text.Json.Nodes;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Persistence.Snapshots;
using RollForHonor.Infrastructure.Persistence;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Protects the version-one component payloads independently of current capture implementations.</summary>
/// <param name="testScene">The native test host.</param>
public sealed class GodotSnapshotCompatibilityTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Previously serialized payloads retain every legacy key and distinct value after a round trip.</summary>
    [Test]
    public void NamedSnapshotsPreserveLegacyPayloads()
    {
        CheckLegacyPayload<BossControllerSnapshot>("""
            {"Value0":1.25,"Value1":2,"Value2":0.75}
            """);
        CheckLegacyPayload<EnemyControllerSnapshot>("""
            {"Value0":0.1,"Value1":0.2,"Value2":{"X":1,"Y":2,"Z":3},
             "Value3":{"X":4,"Y":5,"Z":6},"Value4":0.4,"Value5":0.5,"Value6":0.6,
             "Value7":{"X":7,"Y":8,"Z":9},"Value8":true,"Value9":false,"Value10":true,
             "Value11":false,"Value12":12,"Value13":13,"Value14":14,"Value15":15,"Value16":16}
            """);
        CheckLegacyPayload<BossAreaDeliverySnapshot>("""
            {"Value0":{"X":1,"Y":2,"Z":3},"Value1":{"X":0,"Y":0,"Z":1},
             "Value2":2,"Value3":0.3,"Value4":0.4,"Value5":true,"Value6":false,
             "Value7":{"X":7,"Y":8,"Z":9},"Value8":true}
            """);
        CheckLegacyPayload<ChargedWeaponDeliverySnapshot>("""
            {"Value0":1.5,"Value1":0.8,"Value2":0.3,"Value3":true,"Value4":false,
             "Value5":true,"Value6":false,"Value7":0.7,"Value8":0.28}
            """);
        CheckLegacyPayload<WeaponSkillDeliverySnapshot>("""
            {"Value0":{"primaryWindow":0.25},"Value1":{"X":1,"Y":0,"Z":0},
             "Value2":{"X":2,"Y":3,"Z":4},"Value3":{"X":5,"Y":6,"Z":7},
             "Value4":"wand","Value5":true,"Value6":0.6,"Value7":0.7,"Value8":0.8,"Value9":3}
            """);
        CheckLegacyPayload<MovementMotorSnapshot>("""
            {"Value0":{"X":1,"Y":2,"Z":3},"Value1":0.4,
             "Value2":{"X":4,"Y":5,"Z":6},"Value3":{"X":7,"Y":8,"Z":9}}
            """);
    }

    /// <summary>Earlier version-one boss and charge payloads retain their original optional-field fallbacks.</summary>
    [Test]
    public void OlderPayloadsKeepBossLockAndChargeDefaults()
    {
        var boss = new BossController();
        var charge = new ChargedWeaponDelivery();
        try
        {
            using var legacyBoss = JsonDocument.Parse("""{"Value0":1.25,"Value1":2}""");
            boss.RestoreState(legacyBoss.RootElement);
            boss.CaptureState().GetProperty("Value2").GetDouble().ShouldBe(1.25);

            using var legacyCharge = JsonDocument.Parse("""
                {"Value0":1.5,"Value1":0.8,"Value2":0.3,"Value3":true,"Value4":false}
                """);
            charge.RestoreState(legacyCharge.RootElement);
            var captured = charge.CaptureState();
            captured.GetProperty("Value5").GetBoolean().ShouldBeFalse();
            captured.GetProperty("Value6").GetBoolean().ShouldBeFalse();
            captured.GetProperty("Value7").GetDouble().ShouldBe(0);
            captured.GetProperty("Value8").GetDouble().ShouldBe(0);
        }
        finally
        {
            boss.Free();
            charge.Free();
        }
    }

    private static void CheckLegacyPayload<T>(string json)
    {
        using var original = JsonDocument.Parse(json);
        var restored = SnapshotJson.Restore<T>(original.RootElement);
        var captured = SnapshotJson.Capture(restored);
        JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(captured.GetRawText())).ShouldBeTrue();
    }
}
