using RollForHonor.Domain.Items.Affixes.Models;

namespace RollForHonor.Domain.Items.Models;

/// <summary>Owns a stable base snapshot, explicit rarity and immutable rolled affixes.</summary>
public sealed class ItemInstance
{
    /// <summary>Gets the identifier allocated by the caller, independent of random stat rolls.</summary>
    public string Id { get; }

    /// <summary>Gets the immutable base captured when the item was created.</summary>
    public ItemDefinition Base { get; }

    /// <summary>Gets the explicit capacity category; removing affixes does not lower it.</summary>
    public ItemRarity Rarity { get; }

    /// <summary>Gets the affix capacity validated when this instance was created; future crafting uses its supplied rules.</summary>
    public int CapturedAffixCapacity { get; }

    /// <summary>Gets the captured source level retained for generation provenance and explicit administrative fixtures.</summary>
    public int GenerationLevel { get; }

    /// <summary>Gets the current affix-gating item level: ten per base generation, ten per rarity step and one per enhancement.</summary>
    public int ItemLevel => Progression.ItemLevel(Base.Generation, Rarity);

    /// <summary>Gets captured enhancement and rarity scaling; affix values are unaffected.</summary>
    public ItemProgression Progression { get; }

    /// <summary>Gets the occupied affix slots and their stored values.</summary>
    public IReadOnlyList<AffixInstance> Affixes { get; }

    internal ItemInstance(string id, ItemDefinition definition, ItemRarity rarity, AffixInstance[] affixes, int generationLevel = 1,
        ItemProgression? progression = null, int capturedAffixCapacity = 0)
    {
        Progression = progression ?? new();
        GenerationLevel = generationLevel;
        Id = id;
        Base = definition;
        Rarity = rarity;
        CapturedAffixCapacity = capturedAffixCapacity;
        Affixes = Array.AsReadOnly(affixes);
    }
}
