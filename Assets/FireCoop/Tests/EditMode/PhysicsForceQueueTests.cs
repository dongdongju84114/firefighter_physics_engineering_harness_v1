using FireCoop.Core.Physics;
using FireCoop.Physics;
using NUnit.Framework;
using UnityEngine;

namespace FireCoop.Tests.EditMode
{
    public sealed class PhysicsForceQueueTests
    {
        private sealed class FakeAuthority : IPhysicsAuthority
        {
            public bool HasSimulationAuthority { get; set; } = true;
            public uint SimulationTick { get; set; } = 10;
        }

        private GameObject queueObject;
        private GameObject bodyObject;
        private PhysicsForceQueue queue;
        private Rigidbody body;
        private FakeAuthority authority;

        [SetUp]
        public void SetUp()
        {
            queueObject = new GameObject("ForceQueue");
            bodyObject = new GameObject("Body");
            body = bodyObject.AddComponent<Rigidbody>();
            body.useGravity = false;
            queue = queueObject.AddComponent<PhysicsForceQueue>();
            authority = new FakeAuthority();
            queue.Initialize(authority, 8);
            Assert.That(queue.RegisterBody(100, body), Is.True);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(queueObject);
            Object.DestroyImmediate(bodyObject);
        }

        [Test]
        public void RejectsRequestsWithoutAuthority()
        {
            authority.HasSimulationAuthority = false;
            var request = CreateRequest(Vector3.right, 10f, 1);

            Assert.That(queue.TryQueueForce(in request), Is.False);
            Assert.That(queue.PendingCount, Is.Zero);
        }

        [Test]
        public void RejectsNonFiniteForceAndMagnitudeCapViolation()
        {
            var previousSimulationMode = UnityEngine.Physics.simulationMode;
            try
            {
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var nonFinite = CreateRequest(
                    new Vector3(float.NaN, 0f, 0f),
                    10f,
                    1);
                var aboveCap = CreateRequest(Vector3.right * 11f, 10f, 2);
                var floatingPointOvershoot = CreateRequest(
                    Vector3.right * 10.000005f,
                    10f,
                    3);

                Assert.That(queue.TryQueueForce(in nonFinite), Is.False);
                Assert.That(queue.TryQueueForce(in aboveCap), Is.False);
                Assert.That(queue.TryQueueForce(in floatingPointOvershoot), Is.True);
                Assert.That(queue.PendingCount, Is.EqualTo(1));

                var context = new PhysicsTickContext(
                    authority.SimulationTick,
                    1f / 60f,
                    true);
                queue.PhysicsTick(in context);
                UnityEngine.Physics.Simulate(1f / 60f);
                Assert.That(body.linearVelocity.magnitude, Is.LessThanOrEqualTo(10f));
            }
            finally
            {
                UnityEngine.Physics.simulationMode = previousSimulationMode;
            }
        }

        [Test]
        public void RejectsUnknownBodyAndStaleTick()
        {
            var unknown = new PhysicsForceRequest(
                999,
                5,
                authority.SimulationTick,
                ForceMode.Force,
                PhysicsForceCategory.Scripted,
                Vector3.right,
                10f,
                1);
            var stale = new PhysicsForceRequest(
                100,
                5,
                authority.SimulationTick - 3,
                ForceMode.Force,
                PhysicsForceCategory.Scripted,
                Vector3.right,
                10f,
                2);

            Assert.That(queue.TryQueueForce(in unknown), Is.False);
            Assert.That(queue.TryQueueForce(in stale), Is.False);
        }

        [Test]
        public void DeduplicatesSourceTickBodyAndCommandKey()
        {
            var request = CreateRequest(Vector3.right, 10f, 42);

            Assert.That(queue.TryQueueForce(in request), Is.True);
            Assert.That(queue.TryQueueForce(in request), Is.False);
            Assert.That(queue.PendingCount, Is.EqualTo(1));

            var context = new PhysicsTickContext(authority.SimulationTick, 1f / 60f, true);
            queue.PhysicsTick(in context);
            Assert.That(queue.PendingCount, Is.Zero);
        }

        [Test]
        public void RecoilRejectsStaleAndFutureTicksBeforeSourceDeduplication()
        {
            var stale = new PhysicsForceRequest(
                100,
                77,
                authority.SimulationTick - 1U,
                ForceMode.Force,
                PhysicsForceCategory.Recoil,
                Vector3.back,
                10f,
                1);
            var current = new PhysicsForceRequest(
                100,
                77,
                authority.SimulationTick,
                ForceMode.Force,
                PhysicsForceCategory.Recoil,
                Vector3.back,
                10f,
                1);
            var future = new PhysicsForceRequest(
                100,
                78,
                authority.SimulationTick + 1U,
                ForceMode.Force,
                PhysicsForceCategory.Recoil,
                Vector3.back,
                10f,
                2);

            Assert.That(queue.TryQueueForce(in stale), Is.False);
            Assert.That(queue.TryQueueForce(in future), Is.False);
            Assert.That(queue.TryQueueForce(in current), Is.True);
            Assert.That(queue.PendingCount, Is.EqualTo(1));
        }

        private PhysicsForceRequest CreateRequest(Vector3 force, float cap, int key)
        {
            return new PhysicsForceRequest(
                100,
                5,
                authority.SimulationTick,
                ForceMode.Impulse,
                PhysicsForceCategory.Impact,
                force,
                cap,
                key);
        }
    }
}
