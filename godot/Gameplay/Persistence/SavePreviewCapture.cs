using System;
using System.Threading.Tasks;
using Godot;

namespace RollForHonor.Godot.Gameplay.Persistence;

internal static class SavePreviewCapture
{
    internal static async Task Attach(Node3D owner, Camera3D source, RunSaveSlot slot, RunSave saved, string directory)
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }

        var viewport = new SubViewport
        {
            Size = new Vector2I(384, 216),
            World3D = owner.GetWorld3D(),
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        var camera = new Camera3D
        {
            Transform = source.GlobalTransform,
            Projection = source.Projection,
            Size = source.Size,
            Fov = source.Fov,
            Near = source.Near,
            Far = source.Far,
            KeepAspect = source.KeepAspect,
            CullMask = source.CullMask,
            Current = true
        };
        viewport.AddChild(camera);
        owner.AddChild(viewport);
        try
        {
            await owner.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            if (!GodotObject.IsInstanceValid(viewport) || viewport.IsQueuedForDeletion())
            {
                return;
            }

            using var image = viewport.GetTexture().GetImage();
            RunSaveFiles.AttachPreview(slot, saved, image.SavePngToBuffer(), directory);
        }
        catch (Exception error) when (RunSaveFiles.IsSaveError(error))
        {
            GD.PushWarning("Save preview could not be recorded: " + error.Message);
        }
        finally
        {
            if (GodotObject.IsInstanceValid(viewport))
            {
                viewport.QueueFree();
            }
        }
    }
}
