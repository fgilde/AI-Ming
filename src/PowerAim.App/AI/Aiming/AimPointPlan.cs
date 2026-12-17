using PowerAim.Config;

namespace PowerAim.AI.Aiming;

/// <summary>
///     What decides the aim point of a profile with the loaded model, in the order <see cref="AimPoint.Compute"/>
///     applies it — for the profile editor, which says in words what happens.
/// </summary>
/// <param name="Pose">Body points decide: the aim region, random point, class anchors and dynamic offset are not used.</param>
/// <param name="PoseWithoutKeypoints">A pose target is chosen, but the model delivers no body points: the aim region decides.</param>
/// <param name="Random">A random point in the aim region instead of its middle.</param>
/// <param name="AnchorClasses">Classes whose class rule sets a fixed point that replaces the aim region.</param>
/// <param name="DynamicOffset">Small (far) boxes pull the point toward the box centre.</param>
/// <param name="HasAdditionalOffset">A fixed shift is added last.</param>
public readonly record struct AimPointPlan(bool Pose, bool PoseWithoutKeypoints, bool Random, IReadOnlyList<string> AnchorClasses,
    bool DynamicOffset, bool HasAdditionalOffset)
{
    public static AimPointPlan Of(AimProfile profile, int modelKeypoints)
    {
        bool poseChosen = profile.PoseTarget != PoseAimTarget.Off;
        bool pose = poseChosen && modelKeypoints >= AimPoint.PoseKeypoints;
        var anchors = pose
            ? []
            : profile.ClassSpecs.Where(s => s is { UseAnchor: true, Ignored: false })
                .Select(s => string.IsNullOrWhiteSpace(s.Name) ? s.ClassId.ToString() : s.Name).ToList();
        return new AimPointPlan(pose, poseChosen && !pose, !pose && profile.RandomAimPoint, anchors,
            !pose && profile.DynamicOffset, profile.AdditionalOffsetX != 0 || profile.AdditionalOffsetY != 0);
    }
}
