using FireCoop.Core.Ragdoll;
using FireCoop.Ragdoll;
using NUnit.Framework;
using UnityEngine;

namespace FireCoop.Tests.EditMode
{
    public sealed class JointSpaceAndModeTests
    {
        [Test]
        public void BindRotation_ProducesIdentityEquivalentTarget()
        {
            var bind = Quaternion.AngleAxis(23f, new Vector3(0.3f, 0.8f, 0.2f).normalized);

            Assert.That(
                JointSpaceUtility.TryCreateCache(bind, Vector3.right, Vector3.up, out var cache),
                Is.True);
            Assert.That(
                JointSpaceUtility.TryGetTargetRotation(in cache, bind, out var target),
                Is.True);
            Assert.That(Quaternion.Angle(Quaternion.identity, target), Is.LessThan(0.001f));
        }

        [TestCase(1f, 0f, 0f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(0f, 0f, 1f)]
        public void ThirtyDegreeLocalRotation_ProducesThirtyDegreeDriveError(float x, float y, float z)
        {
            var axis = new Vector3(x, y, z);
            var bind = Quaternion.AngleAxis(41f, new Vector3(0.2f, 0.5f, 0.7f).normalized);
            var targetLocal = bind * Quaternion.AngleAxis(30f, axis);

            Assert.That(
                JointSpaceUtility.TryCreateCache(bind, Vector3.right, Vector3.up, out var cache),
                Is.True);
            Assert.That(
                JointSpaceUtility.TryGetTargetRotation(in cache, targetLocal, out var target),
                Is.True);
            Assert.That(Quaternion.Angle(Quaternion.identity, target), Is.EqualTo(30f).Within(0.01f));
        }

        [Test]
        public void ParentWorldRotation_DoesNotChangeLocalJointConversion()
        {
            var bind = Quaternion.AngleAxis(15f, Vector3.forward);
            var targetLocal = bind * Quaternion.AngleAxis(30f, Vector3.up);

            JointSpaceUtility.TryCreateCache(bind, Vector3.right, Vector3.up, out var cache);
            JointSpaceUtility.TryGetTargetRotation(in cache, targetLocal, out var beforeParentRotation);

            var parentWorldRotation = Quaternion.AngleAxis(90f, Vector3.up);
            var worldBind = parentWorldRotation * bind;
            var worldTarget = parentWorldRotation * targetLocal;
            var localAfterParentRotation = Quaternion.Inverse(parentWorldRotation) * worldTarget;

            Assert.That(Quaternion.Angle(worldBind, parentWorldRotation * bind), Is.LessThan(0.001f));
            JointSpaceUtility.TryGetTargetRotation(in cache, localAfterParentRotation, out var afterParentRotation);
            Assert.That(Quaternion.Angle(beforeParentRotation, afterParentRotation), Is.LessThan(0.001f));
        }

        [Test]
        public void ArbitraryAxes_AreAcceptedWhenFiniteAndNonCollinear()
        {
            var axis = new Vector3(1f, 2f, 3f).normalized;
            var secondary = Vector3.Cross(axis, new Vector3(0.2f, 1f, -0.3f)).normalized;

            Assert.That(
                JointSpaceUtility.TryCreateCache(Quaternion.identity, axis, secondary, out var cache),
                Is.True);
            Assert.That(
                JointSpaceUtility.TryGetTargetRotation(
                    in cache,
                    Quaternion.AngleAxis(30f, axis),
                    out var target),
                Is.True);
            Assert.That(Quaternion.Angle(Quaternion.identity, target), Is.EqualTo(30f).Within(0.01f));
        }

        [Test]
        public void InvalidQuaternionAndAxes_AreRejected()
        {
            var invalid = new Quaternion(float.NaN, 0f, 0f, 1f);

            Assert.That(
                JointSpaceUtility.TryCreateCache(invalid, Vector3.right, Vector3.up, out _),
                Is.False);
            Assert.That(
                JointSpaceUtility.TryCreateCache(Quaternion.identity, Vector3.zero, Vector3.up, out _),
                Is.False);
            Assert.That(
                JointSpaceUtility.TryCreateCache(Quaternion.identity, Vector3.right, Vector3.right, out _),
                Is.False);
        }

        [Test]
        public void MuscleMath_UsesNaturalFrequencyAndDampingRatio()
        {
            MuscleMath.CalculateDrive(5f, 1f, out var spring, out var damper);
            var angularFrequency = 2f * Mathf.PI * 5f;

            Assert.That(spring, Is.EqualTo(angularFrequency * angularFrequency).Within(0.001f));
            Assert.That(damper, Is.EqualTo(2f * angularFrequency).Within(0.001f));
        }

        [Test]
        public void LimpToActive_RampsThroughRecovering()
        {
            var machine = new RagdollModeMachine();
            machine.SetRecoveryDuration(1f);
            machine.Request(RagdollMode.Limp);
            machine.Request(RagdollMode.Active);

            Assert.That(machine.Mode, Is.EqualTo(RagdollMode.Recovering));
            Assert.That(machine.DriveMultiplier, Is.Zero);

            machine.Tick(0.5f);
            Assert.That(machine.Mode, Is.EqualTo(RagdollMode.Recovering));
            Assert.That(machine.DriveMultiplier, Is.EqualTo(0.5f).Within(0.001f));

            machine.Tick(0.5f);
            Assert.That(machine.Mode, Is.EqualTo(RagdollMode.Active));
            Assert.That(machine.DriveMultiplier, Is.EqualTo(1f).Within(0.001f));
        }
    }
}
