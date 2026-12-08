using Godot;

namespace RollForHonor.Godot.UI.Settings;

internal static class GraphicsRendering
{
    internal static void Apply(PresentationOptions options)
    {
        Engine.MaxFps = options.FrameLimit;
        if (DisplayServer.GetName() == "headless" || Engine.GetMainLoop() is not SceneTree tree)
        {
            return;
        }

        var viewport = tree.Root;
        viewport.Scaling3DScale = options.RenderScale;
        viewport.Msaa3D = options.AntiAliasing switch
        {
            2 => Viewport.Msaa.Msaa2X,
            3 => Viewport.Msaa.Msaa4X,
            _ => Viewport.Msaa.Disabled
        };
        viewport.ScreenSpaceAA = options.AntiAliasing == 1 ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
    }
}
