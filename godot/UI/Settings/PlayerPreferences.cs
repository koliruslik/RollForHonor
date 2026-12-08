using System;
using RollForHonor.Godot.UI.Inventory;

namespace RollForHonor.Godot.UI.Settings;

/// <summary>Captures display, audio, language and item-card appearance independently of game progression.</summary>
public sealed record PlayerPreferences
{
    /// <summary>Gets Ukrainian, windowed, synchronized, 80-percent-volume settings with armory item cards.</summary>
    public static PlayerPreferences Default { get; } = new(false, true, 0.8f);

    /// <summary>Gets whether the game uses a borderless fullscreen window.</summary>
    public bool Fullscreen { get; }

    /// <summary>Gets whether display refresh synchronization is enabled.</summary>
    public bool VSync { get; }

    /// <summary>Gets linear master volume between zero and one.</summary>
    public float MasterVolume { get; }

    /// <summary>Gets whether living enemies display overhead health bars.</summary>
    public bool EnemyHealthBars { get; }

    /// <summary>Gets whether the player displays an overhead health bar.</summary>
    public bool PlayerHealthBar { get; }

    /// <summary>Gets whether the player displays an overhead mana bar.</summary>
    public bool PlayerManaBar { get; }

    /// <summary>Gets the supported interface locale, either Ukrainian (uk) or English (en).</summary>
    public string Language { get; }

    /// <summary>Gets the appearance shared by item tooltips and comparison cards.</summary>
    public ItemCardStyle ItemCards { get; }

    /// <summary>Gets optional atmosphere, interface and sandbox preferences independent of a run.</summary>
    public PresentationOptions Presentation { get; init; } = new();

    /// <summary>Gets serialized action overrides; an empty string retains project defaults.</summary>
    public string Bindings { get; init; } = "";

    /// <summary>Creates validated preferences without changing the display or audio.</summary>
    /// <param name="fullscreen">Whether fullscreen is requested.</param>
    /// <param name="vSync">Whether display synchronization is requested.</param>
    /// <param name="masterVolume">A finite linear volume in [0,1].</param>
    /// <param name="enemyHealthBars">Show enemy health bars.</param>
    /// <param name="playerHealthBar">Show player health.</param>
    /// <param name="playerManaBar">Show player mana.</param>
    /// <param name="language">The supported interface locale; defaults to Ukrainian.</param>
    /// <param name="itemCards">The supported item-card appearance; defaults to Armory.</param>
    /// <exception cref="ArgumentOutOfRangeException">The volume is invalid or the card appearance is undefined.</exception>
    /// <exception cref="ArgumentException">The language is neither uk nor en.</exception>
    public PlayerPreferences(bool fullscreen, bool vSync, float masterVolume, bool enemyHealthBars = true, bool playerHealthBar = false, bool playerManaBar = false, string language = "uk", ItemCardStyle itemCards = ItemCardStyle.Armory)
    {
        if (!float.IsFinite(masterVolume) || masterVolume is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(masterVolume));
        }

        if (language is not ("uk" or "en"))
        {
            throw new ArgumentException("The interface language must be uk or en.", nameof(language));
        }

        if (!Enum.IsDefined(itemCards))
        {
            throw new ArgumentOutOfRangeException(nameof(itemCards));
        }

        Fullscreen = fullscreen;
        VSync = vSync;
        MasterVolume = masterVolume;
        EnemyHealthBars = enemyHealthBars;
        PlayerHealthBar = playerHealthBar;
        PlayerManaBar = playerManaBar;
        Language = language;
        ItemCards = itemCards;
    }
}
