#nullable enable
using System.Text.Json;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Godot.Gameplay.Persistence;

internal sealed record SavedDelivery(string Kind, CombatantId Source, CombatantId? Target,
    AttackInstanceSnapshot Attack, JsonElement State, SavedVector Position, string Scene,
    SavedVector? Direction, float Speed, bool Magic, CombatantId[] Visited);
