using PowerAim.AI.Aiming;
using PowerAim.Config;

namespace PowerAim.App.Tests;

/// <summary>The editor's statement of what decides the aim point must match what <see cref="AimPoint.Compute"/> does.</summary>
public class AimPointPlanTests
{
    [Fact]
    public void Without_a_pose_target_the_region_decides_with_its_helpers()
    {
        var profile = new AimProfile { RandomAimPoint = true, DynamicOffset = true, AdditionalOffsetY = -4 };
        profile.ClassSpecs.Add(new ClassTargetSpec { ClassId = 1, Name = "head", UseAnchor = true });
        profile.ClassSpecs.Add(new ClassTargetSpec { ClassId = 2, Name = "mate", UseAnchor = true, Ignored = true });

        var plan = AimPointPlan.Of(profile, modelKeypoints: 17);

        Assert.False(plan.Pose);
        Assert.False(plan.PoseWithoutKeypoints);
        Assert.True(plan.Random);
        Assert.True(plan.DynamicOffset);
        Assert.True(plan.HasAdditionalOffset);
        Assert.Equal(["head"], plan.AnchorClasses);
    }

    [Fact]
    public void A_pose_target_on_a_pose_model_replaces_region_random_anchor_and_dynamic_offset()
    {
        var profile = new AimProfile { PoseTarget = PoseAimTarget.Head, RandomAimPoint = true, DynamicOffset = true };
        profile.ClassSpecs.Add(new ClassTargetSpec { ClassId = 1, UseAnchor = true });

        var plan = AimPointPlan.Of(profile, modelKeypoints: 17);

        Assert.True(plan.Pose);
        Assert.False(plan.Random);
        Assert.False(plan.DynamicOffset);
        Assert.Empty(plan.AnchorClasses);
    }

    [Fact]
    public void A_pose_target_without_body_points_falls_back_to_the_region()
    {
        var profile = new AimProfile { PoseTarget = PoseAimTarget.Chest, RandomAimPoint = true };

        var plan = AimPointPlan.Of(profile, modelKeypoints: 0);

        Assert.False(plan.Pose);
        Assert.True(plan.PoseWithoutKeypoints);
        Assert.True(plan.Random);
    }
}
