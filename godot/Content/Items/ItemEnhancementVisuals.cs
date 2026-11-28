using Godot;

namespace RollForHonor.Godot.Content.Items;

/// <summary>Shares enhancement colors between inventory frames and equipped world weapons independently of rarity.</summary>
public static class ItemEnhancementVisuals
{
    /// <summary>Reads the enhancement glow threshold.</summary>
    /// <param name="enhancement">The item's captured enhancement level.</param>
    /// <returns>Green at +3, blue at +5, violet at +7, gold at +10, or transparent below +3.</returns>
    public static Color Color(int enhancement) => enhancement switch
    {
        >= 10 => new("dfb76b"),
        >= 7 => new("b39bd0"),
        >= 5 => new("78a9c9"),
        >= 3 => new("8fb697"),
        _ => Colors.Transparent
    };
}
