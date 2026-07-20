using System;
using System.Collections.Generic;
using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Physics
{
    [DefaultExecutionOrder(-10000)]
    public sealed class PhysicsTickCoordinator : MonoBehaviour, IPhysicsAuthority
    {
        private struct Registration
        {
            public int StableId;
            public IPhysicsTickable Tickable;

            public Registration(int stableId, IPhysicsTickable tickable)
            {
                StableId = stableId;
                Tickable = tickable;
            }
        }

        private static PhysicsTickCoordinator instance;

        [SerializeField]
        private bool hasSimulationAuthority = true;

        private readonly List<Registration> registrations = new List<Registration>(32);
        private uint simulationTick;

        public static PhysicsTickCoordinator Instance => instance;
        public bool HasSimulationAuthority => hasSimulationAuthority;
        public uint SimulationTick => simulationTick;
        public int RegistrationCount => registrations.Count;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogError("[PhysicsTickCoordinator] Only one coordinator may exist per world.", this);
                enabled = false;
                return;
            }

            instance = this;
        }

        private void OnDestroy()
        {
            registrations.Clear();
            if (instance == this)
            {
                instance = null;
            }
        }

        private void FixedUpdate()
        {
            RunSingleTick(Time.fixedDeltaTime);
        }

        public bool SetSimulationAuthority(bool value)
        {
            if (hasSimulationAuthority == value)
            {
                return true;
            }

            if (value)
            {
                hasSimulationAuthority = true;
                CancelAuthorityLossPreparation();
                return true;
            }

            var requiresCleanupTick = false;
            for (var i = 0; i < registrations.Count; i++)
            {
                var tickable = registrations[i].Tickable;
                if (tickable is UnityEngine.Object unityObject && unityObject == null)
                {
                    continue;
                }

                if (tickable is not IPhysicsAuthorityTransitionListener listener)
                {
                    continue;
                }

                requiresCleanupTick |= listener.RequiresAuthorityLossTick;
                listener.QueueAuthorityLossCleanup();
            }

            if (requiresCleanupTick)
            {
                try
                {
                    RunAuthorityLossCleanupTick(Time.fixedDeltaTime);
                }
                catch
                {
                    CancelAuthorityLossPreparation();
                    throw;
                }
            }

            for (var i = 0; i < registrations.Count; i++)
            {
                var tickable = registrations[i].Tickable;
                if (tickable is UnityEngine.Object unityObject && unityObject == null)
                {
                    continue;
                }

                if (tickable is IPhysicsAuthorityTransitionListener listener &&
                    !listener.IsAuthorityStateClean)
                {
                    Debug.LogError(
                        "[PhysicsTickCoordinator] Authority loss was refused because " +
                        "authoritative state cleanup did not complete.",
                        this);
                    CancelAuthorityLossPreparation();
                    return false;
                }
            }

            hasSimulationAuthority = value;
            return true;
        }

        private void CancelAuthorityLossPreparation()
        {
            for (var i = 0; i < registrations.Count; i++)
            {
                var tickable = registrations[i].Tickable;
                if (tickable is UnityEngine.Object unityObject && unityObject == null)
                {
                    continue;
                }

                if (tickable is IPhysicsAuthorityTransitionListener listener)
                {
                    listener.CancelAuthorityLossCleanup();
                }
            }
        }

        private void RunAuthorityLossCleanupTick(float deltaTime)
        {
            simulationTick++;
            var context = new PhysicsTickContext(simulationTick, deltaTime, true);
            for (var i = 0; i < registrations.Count; i++)
            {
                var tickable = registrations[i].Tickable;
                if (tickable is UnityEngine.Object unityObject && unityObject == null)
                {
                    continue;
                }

                if (tickable is IPhysicsAuthorityTransitionListener listener)
                {
                    listener.ExecuteAuthorityLossCleanup(in context);
                }
            }
        }

        public bool Register(IPhysicsTickable tickable, int stableRegistrationId)
        {
            if (tickable == null || stableRegistrationId == 0)
            {
                return false;
            }

            for (var i = 0; i < registrations.Count; i++)
            {
                var current = registrations[i];
                if (ReferenceEquals(current.Tickable, tickable) || current.StableId == stableRegistrationId)
                {
                    return false;
                }
            }

            registrations.Add(new Registration(stableRegistrationId, tickable));
            registrations.Sort(CompareRegistrations);
            return true;
        }

        public bool Unregister(IPhysicsTickable tickable)
        {
            if (tickable == null)
            {
                return false;
            }

            for (var i = registrations.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(registrations[i].Tickable, tickable))
                {
                    continue;
                }

                registrations.RemoveAt(i);
                return true;
            }

            return false;
        }

        public void RunSingleTick(float deltaTime)
        {
            if (!PhysicsMath.IsFinite(deltaTime) || deltaTime <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            }

            simulationTick++;
            var context = new PhysicsTickContext(simulationTick, deltaTime, hasSimulationAuthority);

            for (var i = 0; i < registrations.Count; i++)
            {
                var tickable = registrations[i].Tickable;
                if (tickable is UnityEngine.Object unityObject && unityObject == null)
                {
                    continue;
                }

                tickable.PhysicsTick(in context);
            }
        }

        private static int CompareRegistrations(Registration left, Registration right)
        {
            var order = left.Tickable.TickOrder.CompareTo(right.Tickable.TickOrder);
            return order != 0 ? order : left.StableId.CompareTo(right.StableId);
        }
    }
}
