using Godot;

namespace RollForHonor.Godot.Experimental.DriveModels;

/// <summary>Compensates torso yaw after both layers evaluate and aligns a requested visible facing with aim.</summary>
public partial class UpperBodyAim : SkeletonModifier3D
{
    internal float Yaw { get; set; }
    internal Quaternion AuthoredBodyRotation { get; set; } = Quaternion.Identity;
    internal Vector3 DesiredForward { get; set; }

    /// <inheritdoc />
    public override void _ProcessModificationWithDelta(double delta)
    {
        var skeleton = GetSkeleton();
        if (skeleton is null)
        {
            return;
        }

        var body = skeleton.FindBone("Body");
        var hips = skeleton.FindBone("Hips");
        if (body >= 0 && hips >= 0 && skeleton.GetBoneParent(hips) == body)
        {
            var correction = skeleton.GetBonePoseRotation(body).Inverse() * AuthoredBodyRotation;
            skeleton.SetBonePoseRotation(hips, (correction * skeleton.GetBonePoseRotation(hips)).Normalized());
        }

        Rotate(skeleton, "Abdomen", Yaw * 0.55f);
        Rotate(skeleton, "Torso", Yaw * 0.45f);
        var head = skeleton.FindBone("Head");
        if (head >= 0 && hips >= 0 && !DesiredForward.IsZeroApprox())
        {
            var facing = skeleton.GlobalBasis * skeleton.GetBoneGlobalPose(head).Basis.Z;
            facing.Y = 0;
            var target = new Vector3(DesiredForward.X, 0, DesiredForward.Z);
            if (!facing.IsZeroApprox() && !target.IsZeroApprox())
            {
                facing = facing.Normalized();
                target = target.Normalized();
                var angle = Mathf.Atan2(facing.Cross(target).Dot(Vector3.Up), facing.Dot(target));
                var pose = skeleton.GetBoneGlobalPose(hips);
                var up = (skeleton.GlobalBasis.Inverse() * Vector3.Up).Normalized();
                pose.Basis = new Basis(up, angle) * pose.Basis;
                skeleton.SetBoneGlobalPose(hips, pose);
            }
        }
    }

    private static void Rotate(Skeleton3D skeleton, string name, float angle)
    {
        var bone = skeleton.FindBone(name);
        if (bone < 0)
        {
            return;
        }

        var parent = skeleton.GetBoneParent(bone);
        var parentBasis = parent < 0 ? Basis.Identity : skeleton.GetBoneGlobalPose(parent).Basis;
        var up = (parentBasis.Inverse() * (skeleton.GlobalBasis.Inverse() * Vector3.Up)).Normalized();
        skeleton.SetBonePoseRotation(bone, new Quaternion(up, angle) * skeleton.GetBonePoseRotation(bone));
    }
}
