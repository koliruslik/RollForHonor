namespace RollForHonor.Godot.Gameplay.Persistence;

internal sealed record SavedCommand(string Kind, SavedVector Point, bool Secondary);

internal interface ISavedCommand
{
    SavedCommand CaptureCommand();
}
