using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Dice.Models;
using RollForHonor.Domain.Items.Affixes.Models;
using RollForHonor.Domain.Items.Affixes.Services;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Domain.Rewards;

namespace RollForHonor.Infrastructure.Persistence;

/// <summary>Encodes captured value objects through explicit constructors and a closed list of effect kinds.</summary>
public static class SnapshotJson
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>Captures value data without runtime services, delegates or scene objects.</summary>
    /// <typeparam name="T">The snapshot data contract.</typeparam>
    /// <param name="value">The complete snapshot.</param>
    /// <returns>A self-contained JSON value.</returns>
    public static JsonElement Capture<T>(T value) => JsonSerializer.SerializeToElement(value, Options);

    /// <summary>Reconstructs value data using validated domain constructors.</summary>
    /// <typeparam name="T">The expected data contract.</typeparam>
    /// <param name="value">The captured JSON value.</param>
    /// <returns>The restored nonnull value.</returns>
    /// <exception cref="JsonException">The value is missing, malformed or has an unknown effect kind.</exception>
    /// <exception cref="ArgumentException">A domain invariant is violated.</exception>
    public static T Restore<T>(JsonElement value) => value.Deserialize<T>(Options)
        ?? throw new JsonException("Missing snapshot value.");

    private static T Get<T>(JsonElement value, string key) => value.GetProperty(key).Deserialize<T>(Options)!;

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type == typeof(CombatEffectDefinition))
            {
                info.PolymorphismOptions = new JsonPolymorphismOptions
                {
                    DerivedTypes =
                    {
                        new JsonDerivedType(typeof(PeriodicDamageEffectDefinition), "periodic"),
                        new JsonDerivedType(typeof(DamageTakenEffectDefinition), "damage-taken")
                    }
                };
            }
            else if (info.Type == typeof(AttackBehaviorDefinition))
            {
                info.PolymorphismOptions = new JsonPolymorphismOptions
                {
                    DerivedTypes =
                    {
                        new JsonDerivedType(typeof(LifestealDefinition), "life-leech"),
                        new JsonDerivedType(typeof(SkillLifestealDefinition), "skill-life-leech"),
                        new JsonDerivedType(typeof(ManaLeechDefinition), "mana-leech")
                    }
                };
            }
        });
        var options = new JsonSerializerOptions { TypeInfoResolver = resolver, MaxDepth = 128 };
        Add<GenerationLuck>(options, value => new(value.GetDecimal()), value => value.Value);
        Add<LootOutcome>(options, value => value.GetProperty("Gold").ValueKind != JsonValueKind.Null
            ? LootOutcome.GoldEntry(Get<GoldRange>(value, "Gold"))
            : value.GetProperty("ItemPoolId").ValueKind != JsonValueKind.Null
                ? LootOutcome.EquipmentEntry(Get<string>(value, "ItemPoolId"), Get<ItemRarity>(value, "Rarity")) : LootOutcome.Nothing(),
            value => new { value.Gold, value.ItemPoolId, value.Rarity });
        Add<StatKey>(options, value => new(Get<StatType>(value, "Type"), Get<DamageType?>(value, "DamageKind")),
            value => new { value.Type, value.DamageKind });
        Add<StatBlock>(options, value => new(Restore<KeyValuePair<StatKey, decimal>[]>(value)), value => value.CaptureValues().ToArray());
        Add<StatProfile>(options, value => new(Get<StatBlock>(value, "BaseValues"), Get<StatModifier[]>(value, "Modifiers")),
            value => new { value.BaseValues, value.Modifiers });
        Add<ItemDefinition>(options, value => new(Get<string>(value, "Id"), Get<string>(value, "Name"), Get<string[]>(value, "Tags"),
                Get<ItemModifier[]>(value, "Modifiers"), Get<WeaponProperties?>(value, "Weapon"), Get<ItemFootprint>(value, "Footprint"),
                Get<EquipmentRequirement>(value, "Requirements"), Get<int>(value, "Generation")),
            value => new { value.Id, value.Name, Tags = value.Tags.ToArray(), value.Modifiers, value.Weapon, value.Footprint, value.Requirements, value.Generation });
        Add<WeaponProperties>(options, value => new(Get<decimal>(value, "AttacksPerSecond"), Get<decimal>(value, "ManaCost"),
                Get<DamageComponent[]>(value, "Damage"), Get<bool>(value, "UsesDiceProgression")),
            value => new { value.AttacksPerSecond, value.ManaCost, value.Damage, value.UsesDiceProgression });
        Add<AffixInstance>(options, RestoreAffix, value => new
        {
            value.Id,
            value.DefinitionId,
            value.FamilyId,
            Tags = value.RequiredItemTags.ToArray(),
            value.TierId,
            value.Modifiers,
            value.Ranges,
            value.AvailableTierIds,
            Luck = value.RollContext.Luck.Value,
            value.RollContext.QualityRoll,
            value.RollContext.TierRoll,
            value.RollContext.TierProgressionBonus
        });
        Add<ItemInstance>(options, value =>
        {
            var selectedRarity = Get<ItemRarity>(value, "Rarity");
            var capacity = Get<int>(value, "CapturedAffixCapacity");
            var capacities = Enum.GetValues<ItemRarity>()
                .Select(rarity => KeyValuePair.Create(rarity, rarity == selectedRarity ? capacity : 0));
            return new ItemFactory(new ItemRarityRules(capacities), ItemStatRules.Default).Create(
                Get<string>(value, "Id"), Get<ItemDefinition>(value, "Base"), Get<ItemRarity>(value, "Rarity"),
                Get<AffixInstance[]>(value, "Affixes"), Get<int>(value, "GenerationLevel"), Get<ItemProgression>(value, "Progression"));
        }, value => new
        {
            value.Id,
            value.Base,
            value.Rarity,
            value.Affixes,
            value.GenerationLevel,
            value.Progression,
            value.CapturedAffixCapacity
        });
        Add<CombatEffectSnapshot>(options, value =>
        {
            var id = Get<EffectInstanceId>(value, "Id");
            var definition = Get<CombatEffectDefinition>(value, "Definition");
            var source = Get<CombatantSnapshot?>(value, "SourceSnapshot");
            return source is null ? new(id, definition) : new(id, definition, source);
        }, value => new { value.Id, value.Definition, value.SourceSnapshot });
        Add<CombatOffense>(options, value => new(Get<int>(value, "AttackModifier"), Get<KeyValuePair<DamageType, decimal>[]>(value, "Multipliers"),
                Get<DamageAmount[]>(value, "AddedDamage"), Get<DamageComponent[]>(value, "AddedDice"), Get<int>(value, "CriticalRollBonus"),
                Get<decimal>(value, "CriticalMultiplier"), Get<decimal>(value, "PoisonChance"), Get<int>(value, "PoisonDice"), Get<StatBlock>(value, "StatusStats")),
            value => new
            {
                value.AttackModifier,
                Multipliers = Enum.GetValues<DamageType>()
                    .Select(type => KeyValuePair.Create(type, value.DamageMultiplier(type)))
                    .ToArray(),
                value.AddedDamage,
                value.AddedDice,
                value.CriticalRollBonus,
                value.CriticalMultiplier,
                value.PoisonChance,
                value.PoisonDice,
                value.StatusStats
            });
        Add<CombatantSnapshot>(options, value => new(Get<CombatantId>(value, "Id"), Get<int>(value, "Health"), Get<int>(value, "MaxHealth"),
                Get<int>(value, "Armor"), Get<int>(value, "Evasion"), Get<ResistanceValue[]>(value, "Resistances"), Get<CombatEffectSnapshot[]>(value, "Effects"),
                Get<CombatOffense>(value, "Offense"), Get<decimal>(value, "EvasionRating")),
            value => new { value.Id, value.Health, value.MaxHealth, value.Armor, value.Evasion, value.Resistances, value.Effects, value.Offense, value.EvasionRating });
        Add<AttributeAdvancement>(options, value =>
        {
            var budget = new AttributeAdvancement().ReachLevel(Get<int>(value, "AwardedLevel"));
            var spent = Get<int>(value, "SpentPoints");
            if (spent < 0 || spent > budget.AvailablePoints)
            {
                throw new JsonException("Invalid attribute budget.");
            }

            for (var index = 0; index < spent; index++)
            {
                budget = budget.SpendPoint();
            }

            return budget;
        }, value => new { value.AwardedLevel, value.SpentPoints });
        Add<SkillAdvancement>(options, value =>
        {
            var budget = new SkillAdvancement().ReachLevel(Get<int>(value, "AwardedLevel"));
            foreach (var entry in Get<KeyValuePair<string, int>[]>(value, "Ranks"))
            {
                if (entry.Value is < 1 or > SkillAdvancement.MaximumRank || budget.GetRank(entry.Key) != 1)
                {
                    throw new JsonException("Invalid skill rank.");
                }

                for (var rank = 1; rank < entry.Value; rank++)
                {
                    budget = budget.Upgrade(entry.Key);
                }
            }

            return budget;
        }, value => new { value.AwardedLevel, Ranks = new[] { "bow", "sword", "wand" }.Select(branch => KeyValuePair.Create(branch, value.GetRank(branch))).ToArray() });
        return options;
    }

    private static AffixInstance RestoreAffix(JsonElement value)
    {
        var ranges = Get<AffixModifierRange[]>(value, "Ranges");
        var definition = new AffixDefinition(Get<string>(value, "DefinitionId"), Get<string>(value, "FamilyId"), 1,
            Get<string[]>(value, "AvailableTierIds").Select(id => new AffixTier(id, 0, ranges)), Get<string[]>(value, "Tags"));
        return new AffixRoller().Restore(Get<string>(value, "Id"), definition, Get<string>(value, "TierId"), Get<DiceRoll>(value, "QualityRoll"),
            Get<ItemModifier[]>(value, "Modifiers"), Get<decimal>(value, "Luck"), Get<DiceRoll?>(value, "TierRoll"), Get<int>(value, "TierProgressionBonus"));
    }

    private static void Add<T>(JsonSerializerOptions options, Func<JsonElement, T> read, Func<T, object> write) =>
        options.Converters.Add(new ValueConverter<T>(read, write));

    private sealed class ValueConverter<T>(Func<JsonElement, T> read, Func<T, object> write) : JsonConverter<T>
    {
        /// <inheritdoc />
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            return read(document.RootElement);
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, write(value), options);
    }
}
