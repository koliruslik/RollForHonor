using System;
using System.Collections.Generic;
using System.Linq;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.Gameplay.Actors;

namespace RollForHonor.Godot.Gameplay.Commands;

/// <summary>Consumes FIFO commands once, without automatic retries, buffering windows or hidden cooldown waits.</summary>
public partial class CommandProcessor : EntityComponent
{
    /// <inheritdoc />
    public override ActorPhysicsStage PhysicsStage => ActorPhysicsStage.Commands;

    /// <summary>Gets the reserved maximum queue age; null currently indicates that age-based expiry is not implemented.</summary>
    /// <remarks>TODO: define command retention, its clock and retry policy before implementing expiry. This placeholder is not configurable; commands are currently consumed once at the next command stage.</remarks>
    public TimeSpan? CommandLifetime { get; } = null;

    private readonly Queue<IEntityCommand> _commands = new();

    /// <inheritdoc />
    public override void PhysicsStep(double delta)
    {
        while (_commands.TryDequeue(out var command))
        {
            command.Execute(Host);
        }
    }

    /// <inheritdoc />
    public override void _ExitTree() => _commands.Clear();

    /// <summary>Adds an intention for the next actor command stage.</summary>
    /// <param name="command">The intention consumed once in FIFO order.</param>
    /// <exception cref="ArgumentNullException">The command is null.</exception>
    public void Enqueue(IEntityCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _commands.Enqueue(command);
    }

    internal SavedCommand[] CaptureCommands() => _commands.Select(command => command switch
    {
        AttackAt primary => new SavedCommand("aim", SavedVector.From(primary.Point), false),
        SecondaryAttackAt secondary => new SavedCommand("aim", SavedVector.From(secondary.Point), true),
        ISavedCommand saved => saved.CaptureCommand(),
        _ => throw new InvalidOperationException("Unsupported queued command in save.")
    }).ToArray();

    internal void RestoreCommands(SavedCommand[] saved)
    {
        _commands.Clear();
        foreach (var command in saved)
        {
            _commands.Enqueue(command.Kind == "aim"
                ? command.Secondary ? new SecondaryAttackAt(command.Point.Value) : new AttackAt(command.Point.Value)
                : PlayerInput.RestoreCommand(command, Host));
        }
    }
}
