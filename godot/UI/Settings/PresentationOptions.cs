using System;

namespace RollForHonor.Godot.UI.Settings;

/// <summary>Stores presentation, menu interaction and sandbox preferences independently of run progression.</summary>
public sealed record PresentationOptions
{
    /// <summary>Gets whether scene-authored atmospheric lighting and fog are enabled.</summary>
    public bool Atmosphere { get; init; } = true;
    /// <summary>Gets fog strength from zero through one.</summary>
    public float Fog { get; init; } = 0.55f;
    /// <summary>Gets whether Forward+ volumetric fog is requested; other renderers use ordinary fog.</summary>
    public bool VolumetricFog { get; init; } = true;
    /// <summary>Gets whether luminous surfaces contribute to bloom.</summary>
    public bool Bloom { get; init; } = true;
    /// <summary>Gets exposure multiplier from 0.5 through 1.8.</summary>
    public float Exposure { get; init; } = 1;
    /// <summary>Gets weather: zero follows the map, one clear, two rain, three ash, four mist, five snow.</summary>
    public int Weather { get; init; }
    /// <summary>Gets weather particle strength from zero through one.</summary>
    public float WeatherStrength { get; init; } = 0.6f;
    /// <summary>Gets whether directional lighting casts dynamic shadows.</summary>
    public bool Shadows { get; init; } = true;
    /// <summary>Gets UI styling: zero iron, one ember, two moonlit.</summary>
    public int InterfaceStyle { get; init; }
    /// <summary>Gets permission to open the local sandbox tools; disabled by default.</summary>
    public bool CheatMode { get; init; }

    /// <summary>Gets whether inventory, character and upgrade menus automatically pause the world.</summary>
    public bool AutoPauseMenus { get; init; }

    /// <summary>Gets camera-relative draw distance for visual effects in world units, between 20 and 150.</summary>
    public float EffectsDistance { get; init; } = 65;
    /// <summary>Gets weather coverage radius around the player in world units, between 10 and 75.</summary>
    public float WeatherDistance { get; init; } = 25;
    /// <summary>Gets whether weather changes the ground material with wet patches, ash or snow.</summary>
    public bool GroundWeather { get; init; } = true;
    /// <summary>Gets the 3D rendering scale from 0.5 to 1.5; UI retains its native resolution.</summary>
    public float RenderScale { get; init; } = 1;
    /// <summary>Gets the frame limit from 30 to 240, or zero for uncapped rendering.</summary>
    public int FrameLimit { get; init; }
    /// <summary>Gets antialiasing: zero off, one FXAA, two MSAA 2x, three MSAA 4x.</summary>
    public int AntiAliasing { get; init; } = 1;
    /// <summary>Gets whether experimental Drive character models replace primitive actor visuals on this branch.</summary>
    public bool ExperimentalModels { get; init; } = true;

    internal PresentationOptions Validated() => this with
    {
        Fog = float.IsFinite(Fog) ? Math.Clamp(Fog, 0, 1) : 0.55f,
        Exposure = float.IsFinite(Exposure) ? Math.Clamp(Exposure, 0.5f, 1.8f) : 1,
        WeatherStrength = float.IsFinite(WeatherStrength) ? Math.Clamp(WeatherStrength, 0, 1) : 0.6f,
        Weather = Math.Clamp(Weather, 0, 5),
        EffectsDistance = float.IsFinite(EffectsDistance) ? Math.Clamp(EffectsDistance, 20, 150) : 65,
        WeatherDistance = float.IsFinite(WeatherDistance) ? Math.Clamp(WeatherDistance, 10, 75) : 25,
        RenderScale = float.IsFinite(RenderScale) ? Math.Clamp(RenderScale, 0.5f, 1.5f) : 1,
        FrameLimit = FrameLimit == 0 ? 0 : Math.Clamp(FrameLimit, 30, 240),
        AntiAliasing = Math.Clamp(AntiAliasing, 0, 3),
        InterfaceStyle = Math.Clamp(InterfaceStyle, 0, 2)
    };
}

internal static class PresentationState
{
    internal static PresentationOptions Current { get; private set; } = new();
    internal static event Action Changed;
    internal static void Apply(PresentationOptions options)
    {
        Current = options.Validated();
        GraphicsRendering.Apply(Current);
        Changed?.Invoke();
    }
}
