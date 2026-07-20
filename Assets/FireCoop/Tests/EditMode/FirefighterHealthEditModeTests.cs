using FireCoop.Game;
using NUnit.Framework;
using UnityEngine;

namespace FireCoop.Tests.EditMode
{
    public sealed class FirefighterHealthEditModeTests
    {
        [Test]
        public void AddComponent_StartsAtFullHealthAndResetRestoresRuntimeState()
        {
            var gameObject = new GameObject("Firefighter Health Test");
            try
            {
                var health = gameObject.AddComponent<FirefighterHealth>();

                Assert.That(health.MaxHealth, Is.EqualTo(100f));
                Assert.That(health.CurrentHealth, Is.EqualTo(health.MaxHealth));
                Assert.That(health.NormalizedHealth01, Is.EqualTo(1f));
                Assert.That(health.IsDowned, Is.False);
                Assert.That(health.DamagePulse01, Is.Zero);

                health.TickAccumulatedFireExposure(1f, 1f);
                health.ResetHealth();

                Assert.That(health.CurrentHealth, Is.EqualTo(health.MaxHealth));
                Assert.That(health.NormalizedHealth01, Is.EqualTo(1f));
                Assert.That(health.IsDowned, Is.False);
                Assert.That(health.DamagePulse01, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void FireExposure_DamageScalesWithActiveSourceCount()
        {
            var singleObject = new GameObject("Single Fire Health Test");
            var tripleObject = new GameObject("Triple Fire Health Test");
            try
            {
                var single = singleObject.AddComponent<FirefighterHealth>();
                var triple = tripleObject.AddComponent<FirefighterHealth>();

                var singleDamage = single.TickFireExposure(1, 0.5f, 1f);
                var tripleDamage = triple.TickFireExposure(3, 0.5f, 1f);

                Assert.That(
                    singleDamage,
                    Is.EqualTo(single.DamagePerSecond * 0.5f).Within(0.000001f));
                Assert.That(
                    tripleDamage,
                    Is.EqualTo(singleDamage * 3f).Within(0.000001f));
                Assert.That(
                    triple.CurrentHealth,
                    Is.EqualTo(triple.MaxHealth - tripleDamage).Within(0.000001f));
            }
            finally
            {
                Object.DestroyImmediate(singleObject);
                Object.DestroyImmediate(tripleObject);
            }
        }

        [Test]
        public void AccumulatedExposure_IsDeterministicAcrossTickPartitioning()
        {
            var wholeObject = new GameObject("Whole Tick Health Test");
            var splitObject = new GameObject("Split Tick Health Test");
            try
            {
                var whole = wholeObject.AddComponent<FirefighterHealth>();
                var split = splitObject.AddComponent<FirefighterHealth>();

                whole.TickAccumulatedFireExposure(1.75f, 1f);
                for (var tick = 0; tick < 10; tick++)
                {
                    split.TickAccumulatedFireExposure(1.75f, 0.1f);
                }

                Assert.That(
                    split.CurrentHealth,
                    Is.EqualTo(whole.CurrentHealth).Within(0.0001f));
            }
            finally
            {
                Object.DestroyImmediate(wholeObject);
                Object.DestroyImmediate(splitObject);
            }
        }

        [Test]
        public void LethalExposure_ClampsAtZeroAndMarksFirefighterDowned()
        {
            var gameObject = new GameObject("Downed Health Test");
            try
            {
                var health = gameObject.AddComponent<FirefighterHealth>();

                var appliedDamage = health.TickAccumulatedFireExposure(100f, 1f);

                Assert.That(appliedDamage, Is.EqualTo(health.MaxHealth));
                Assert.That(health.CurrentHealth, Is.Zero);
                Assert.That(health.NormalizedHealth01, Is.Zero);
                Assert.That(health.IsDowned, Is.True);
                Assert.That(
                    health.TickAccumulatedFireExposure(1f, 1f),
                    Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void LargeFiniteExposure_SaturatesAtRemainingHealth()
        {
            var gameObject = new GameObject("Large Exposure Health Test");
            try
            {
                var health = gameObject.AddComponent<FirefighterHealth>();

                var appliedDamage = health.TickAccumulatedFireExposure(
                    float.MaxValue,
                    float.MaxValue);

                Assert.That(appliedDamage, Is.EqualTo(health.MaxHealth));
                Assert.That(health.CurrentHealth, Is.Zero);
                Assert.That(health.IsDowned, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void DamagePulse_DecaysWithoutExposureAndRejectsNonFiniteTicks()
        {
            var gameObject = new GameObject("Damage Pulse Test");
            try
            {
                var health = gameObject.AddComponent<FirefighterHealth>();
                health.TickAccumulatedFireExposure(1f, 0.1f);
                Assert.That(health.DamagePulse01, Is.EqualTo(1f));

                health.TickAccumulatedFireExposure(0f, 0.1f);
                var expectedPulse = 1f -
                                    health.DamagePulseDecayPerSecond * 0.1f;
                Assert.That(
                    health.DamagePulse01,
                    Is.EqualTo(expectedPulse).Within(0.000001f));

                var currentHealth = health.CurrentHealth;
                var currentPulse = health.DamagePulse01;
                Assert.That(
                    health.TickAccumulatedFireExposure(float.NaN, 0.1f),
                    Is.Zero);
                Assert.That(
                    health.TickAccumulatedFireExposure(1f, float.PositiveInfinity),
                    Is.Zero);
                Assert.That(health.CurrentHealth, Is.EqualTo(currentHealth));
                Assert.That(health.DamagePulse01, Is.EqualTo(currentPulse));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }
    }
}
