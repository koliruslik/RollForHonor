using Godot;
using RollForHonor.Godot.UI.Settings;

namespace RollForHonor.Godot.Gameplay.Presentation;

internal static class EffectDrawDistance
{
    internal const string Group = "rfh_visual_effect";

    internal static void Register(GeometryInstance3D visual)
    {
        visual.AddToGroup(Group);
        Apply(visual);
    }

    internal static void Apply(GeometryInstance3D visual)
    {
        visual.VisibilityRangeEnd = PresentationState.Current.EffectsDistance;
        visual.VisibilityRangeEndMargin = 2;
    }

    internal static void Apply(Light3D light)
    {
        light.DistanceFadeEnabled = true;
        light.DistanceFadeBegin = PresentationState.Current.EffectsDistance * 0.8f;
        light.DistanceFadeLength = PresentationState.Current.EffectsDistance * 0.2f;
    }
}
