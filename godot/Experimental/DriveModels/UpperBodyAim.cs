using Godot;

namespace RollForHonor.Godot.Experimental.DriveModels;

/// <summary>Distributes the aim-versus-locomotion yaw over the torso after both animation layers evaluate.</summary>
public partial class UpperBodyAim : SkeletonModifier3D
{
    internal float Yaw { get; set; }
    internal Quaternion AuthoredBodyRotation { get; set; } = Quaternion.Identity;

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
