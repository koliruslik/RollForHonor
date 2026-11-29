using RollForHonor.Godot.Gameplay.AI;

namespace RollForHonor.Godot.Gameplay.Actors;

/// <summary>Hosts shared actor capabilities driven by an enemy controller.</summary>
public partial class Enemy : DynamicEntity
{
    /// <summary>Gets the controller that supplies movement and attack intentions.</summary>
    public EnemyController Controls => GetRequiredComponent<EnemyController>();

    internal string MonsterName { get; set; } = "Sentinel";
    internal int EncounterLevel { get; set; } = 1;
    internal string WeaponBaseId { get; set; }
    internal string HelmetBaseId { get; set; }
    internal bool IsRunEnemy { get; set; }
    internal bool IsBoss { get; set; }
    internal decimal GoldFactor { get; set; } = 1;
    internal decimal ExperienceFactor { get; set; } = 1;
    internal decimal LootFactor { get; set; } = 1;
    internal decimal RarityChanceMultiplier { get; set; } = 1;
    internal RollForHonor.Domain.Items.Models.ItemRarity? EquipmentRarity { get; set; }
}
