using System;

namespace RollForHonor.Godot.UI.Inventory;

/// <summary>Broadcasts applied item-card appearance independently of equipment and saved game state.</summary>
public static class ItemCardAppearance
{
    /// <summary>Gets the active appearance; the selected armory direction is the initial default.</summary>
    public static ItemCardStyle Current { get; private set; } = ItemCardStyle.Armory;

    /// <summary>Raised after an applied style changes, allowing existing cards to retain their item and interaction state.</summary>
    public static event Action Changed;

    /// <summary>Applies one supported appearance and notifies existing cards only when it changes.</summary>
    /// <param name="style">The requested supported appearance.</param>
    /// <exception cref="ArgumentOutOfRangeException">The style is undefined.</exception>
    public static void Apply(ItemCardStyle style)
    {
        if (!Enum.IsDefined(style))
        {
            throw new ArgumentOutOfRangeException(nameof(style));
        }

        if (Current == style)
        {
            return;
        }

        Current = style;
        Changed?.Invoke();
    }
}
