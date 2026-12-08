using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using RollForHonor.Godot.Gameplay.Combat;

namespace RollForHonor.Godot.Experimental.DriveModels;

internal sealed class LayeredModelAnimation
{
    private sealed record Clips(AnimationLibrary Lower, AnimationLibrary Upper, float RunSpeed, IReadOnlyDictionary<string, (Animation Clip, int Track)> BodyTracks);
    private static readonly Dictionary<string, Clips> Cache = new();
    private readonly AnimationPlayer _source;
    private readonly UpperBodyAim _aim;
    private readonly string _branch;
    private readonly IReadOnlyDictionary<string, (Animation Clip, int Track)> _bodyTracks;
    private bool _attacking;
    private bool _dead;
    private bool _casting;
    private double _castSpeed = 1;
    internal AnimationPlayer Lower { get; }
    internal AnimationPlayer Upper { get; }
    internal Skeleton3D Skeleton { get; }
    internal float ReferenceRunSpeed { get; }
    internal Vector3 AimDirection { set => _aim.DesiredForward = _branch == "wand" ? value : Vector3.Zero; }

    internal LayeredModelAnimation(Node3D model, string branch)
    {
        _branch = branch;
        _source = model.FindChildren("*", "AnimationPlayer", true, false)
            .OfType<AnimationPlayer>()
            .Single();
        Skeleton = model.FindChildren("*", "Skeleton3D", true, false)
            .OfType<Skeleton3D>()
            .Single();
        if (!Cache.TryGetValue(branch, out var clips))
        {
            clips = FilterClips(_source, Skeleton);
            Cache[branch] = clips;
        }

        ReferenceRunSpeed = clips.RunSpeed;
        _bodyTracks = clips.BodyTracks;
        var root = _source.GetNode(_source.RootNode);
        _source.Stop();
        _source.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        _source.Active = false;
        Lower = Player(model, root, "LocomotionLayer", clips.Lower);
        Upper = Player(model, root, "UpperBodyLayer", clips.Upper);
        _aim = new UpperBodyAim { Name = "UpperBodyAim" };
        Skeleton.AddChild(_aim);
    }

    private static AnimationPlayer Player(Node3D model, Node root, string name, AnimationLibrary library)
    {
        var player = new AnimationPlayer { Name = name, CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual };
        model.AddChild(player);
        player.RootNode = player.GetPathTo(root);
        player.AddAnimationLibrary("", library);
        return player;
    }

    private static Clips FilterClips(AnimationPlayer source, Skeleton3D skeleton)
    {
        var upperBones = Enumerable.Range(0, skeleton.GetBoneCount())
            .Where(bone => IsUpper(skeleton, bone))
            .Select(skeleton.GetBoneName)
            .ToHashSet(StringComparer.Ordinal);
        var lower = new AnimationLibrary();
        var upper = new AnimationLibrary();
        var bodyTracks = new Dictionary<string, (Animation Clip, int Track)>();
        foreach (var key in source.GetAnimationList())
        {
            var original = source.GetAnimation(key);
            var name = key.Split('/')[^1];
            lower.AddAnimation(name, Filter(original, upperBones, false));
            upper.AddAnimation(name, Filter(original, upperBones, true));
            for (var track = 0; track < original.GetTrackCount(); track++)
            {
                if (original.TrackGetType(track) == Animation.TrackType.Rotation3D && original.TrackGetPath(track).ToString().EndsWith(":Body", StringComparison.Ordinal))
                {
                    bodyTracks[name] = (original, track);
                    break;
                }
            }
        }

        return new(lower, upper, RunSpeed(source), bodyTracks);
    }

    private static bool IsUpper(Skeleton3D skeleton, int bone)
    {
        for (var current = bone; current >= 0; current = skeleton.GetBoneParent(current))
        {
            if (skeleton.GetBoneName(current) == "Hips")
            {
                return true;
            }
        }

        return false;
    }

    private static Animation Filter(Animation source, HashSet<string> upperBones, bool upper)
    {
        var animation = (Animation)source.Duplicate(true);
        for (var track = animation.GetTrackCount() - 1; track >= 0; track--)
        {
            var path = animation.TrackGetPath(track);
            var bone = path.GetSubNameCount() > 0 ? path.GetSubName(0).ToString() : "";
            if (upperBones.Contains(bone) != upper)
            {
                animation.RemoveTrack(track);
            }
        }

        animation.LoopMode = Animation.LoopModeEnum.None;
        return animation;
    }

    private static float RunSpeed(AnimationPlayer source)
    {
        var key = source.GetAnimationList().First(name => name == "Run" || name.EndsWith("/Run", StringComparison.Ordinal));
        var run = source.GetAnimation(key);
        for (var track = 0; track < run.GetTrackCount(); track++)
        {
            if (run.TrackGetType(track) != Animation.TrackType.Position3D || !run.TrackGetPath(track).ToString().EndsWith(":Foot.L", StringComparison.Ordinal))
            {
                continue;
            }

            var count = run.TrackGetKeyCount(track);
            var values = Enumerable.Range(0, count)
                .Select(index => run.TrackGetKeyValue(track, index).AsVector3())
                .ToArray();
            var low = values.Min(value => value.Y) + 0.12f;
            var speeds = new List<float>();
            for (var index = 1; index < count; index++)
            {
                var time = run.TrackGetKeyTime(track, index) - run.TrackGetKeyTime(track, index - 1);
                if (time > 0 && values[index].Y < low && values[index - 1].Y < low)
                {
                    var displacement = values[index] - values[index - 1];
                    displacement.Y = 0;
                    speeds.Add(displacement.Length() / (float)time * 0.6f);
                }
            }

            var ordered = speeds.Order().ToArray();
            if (ordered.Length > 0)
            {
                return Mathf.Clamp(ordered[ordered.Length / 2], 0.5f, 8);
            }
        }

        return 2;
    }

    internal void Attack(bool releasedCharge = false)
    {
        if (_dead)
        {
            return;
        }

        _attacking = true;
        var clip = _branch switch { "sword" => "Sword_Attack", "wand" => "Spell1", _ => "Bow_Shoot" };
        Upper.Play(clip, releasedCharge && _casting ? 0 : 0.05);
        Upper.SpeedScale = releasedCharge && _casting ? (float)_castSpeed : 1;
        Upper.Seek(releasedCharge && _casting ? StaffCastTiming.FireFrame : 0, true);
        _casting = false;
    }

    internal void SetEnabled(bool enabled)
    {
        Lower.Active = Upper.Active = enabled && !_dead;
        _source.Active = enabled && _dead;
        _aim.Active = enabled && !_dead;
    }

    internal void Step(double delta, float speed, float scale, bool backwards, float aimYaw, bool dead, bool charging,
        double? castTime = null, double castSpeed = 1)
    {
        if (dead)
        {
            if (!_dead)
            {
                _dead = true;
                _casting = false;
                SetEnabled(true);
                Lower.Stop();
                Upper.Stop();
                _source.Play("Death", 0.1);
            }

            _source.Advance(delta);
            return;
        }

        if (_dead)
        {
            _dead = false;
            _attacking = false;
            _source.Stop();
            SetEnabled(true);
        }

        var moving = speed > 0.12f;
        var locomotion = moving ? "Run" : "Idle";
        if (Lower.CurrentAnimation != locomotion)
        {
            Lower.GetAnimation(locomotion).LoopMode = Animation.LoopModeEnum.Linear;
            Lower.Play(locomotion, 0.12, 1, backwards);
        }

        Lower.SpeedScale = moving ? Mathf.Clamp(speed / (ReferenceRunSpeed * Mathf.Max(scale, 0.01f)), 0.05f, 8) * (backwards ? -1 : 1) : 1;
        var preparing = _branch == "wand" && charging;
        if (preparing)
        {
            _casting = true;
            _castSpeed = castSpeed;
            _attacking = false;
            if (Upper.AssignedAnimation != "Spell1")
            {
                Upper.Play("Spell1", 0);
            }

            Upper.Seek(castTime ?? StaffCastTiming.HoldFrame, true);
        }
        else if (!_attacking || !Upper.IsPlaying())
        {
            _casting = false;
            _attacking = false;
            var idle = charging && Upper.HasAnimation("Idle_Attacking") ? "Idle_Attacking" : "Idle_Weapon";
            if (!Upper.HasAnimation(idle))
            {
                idle = "Idle";
            }

            if (Upper.CurrentAnimation != idle)
            {
                Upper.GetAnimation(idle).LoopMode = Animation.LoopModeEnum.Linear;
                Upper.SpeedScale = 1;
                Upper.Play(idle, 0.12);
            }
        }

        _aim.Yaw = Mathf.Clamp(aimYaw, -Mathf.Pi * 0.6f, Mathf.Pi * 0.6f);
        Lower.Advance(delta);
        Upper.Advance(preparing ? 0 : delta);
        if (_bodyTracks.TryGetValue(Upper.AssignedAnimation.ToString(), out var body))
        {
            var time = Upper.IsPlaying() ? Upper.CurrentAnimationPosition : body.Clip.Length;
            _aim.AuthoredBodyRotation = body.Clip.RotationTrackInterpolate(body.Track, time);
        }
        else
        {
            _aim.AuthoredBodyRotation = Quaternion.Identity;
        }
    }
}
