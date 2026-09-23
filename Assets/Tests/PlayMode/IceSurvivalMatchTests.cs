using NUnit.Framework;
using UnityEngine;

public sealed class IceSurvivalMatchTests
{
    [Test]
    public void ContainedBlastHasStableBroadcastFriendlySpeed()
    {
        Vector3 center = new Vector3(10f, 0f, -3f);
        Vector3 velocity = IceSurvivalManager.CalculateContainedBlastVelocity(center + new Vector3(-4f, 20f, 5f), center);
        Vector3 horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
        Vector3 directionToArena = Vector3.ProjectOnPlane(center - (center + new Vector3(-4f, 20f, 5f)), Vector3.up).normalized;
        Assert.That(Vector3.Dot(horizontal.normalized, directionToArena), Is.GreaterThan(0.999f));
        Assert.That(velocity.magnitude, Is.LessThan(3.1f));
    }
}
