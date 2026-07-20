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
        private readonly List<Registration> pendingRegistrations = new List<Registration>(8);
        private readonly List<IPhysicsTickable> pendingUnregistrations =
            new List<IPhysicsTickable>(8);
        private uint simulationTick;
        private bool isRunningTick;
        private bool isChangingAuthority;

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
            pendingRegistrations.Clear();
            pendingUnregistrations.Clear();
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

            if (isRunningTick || isChangingAuthority)
            {
                Debug.LogError(
                    "[PhysicsTickCoordinator] Authority cannot change during a physics tick " +
                    "or another authority transition.",
                    this);
                return false;
            }

            isChangingAuthority = true;
            try
            {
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
                    if (IsPendingUnregistration(tickable) ||
                        (tickable is UnityEngine.Object unityObject && unityObject == null))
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
                    RunAuthorityLossCleanupTick(Time.fixedDeltaTime);
                }

                for (var i = 0; i < registrations.Count; i++)
                {
                    var tickable = registrations[i].Tickable;
                    if (IsPendingUnregistration(tickable) ||
                        (tickable is UnityEngine.Object unityObject && unityObject == null))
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

                hasSimulationAuthority = false;
                return true;
            }
            catch
            {
                CancelAuthorityLossPreparation();
                throw;
            }
            finally
            {
                isChangingAuthority = false;
                ApplyPendingRegistrationChanges();
            }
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
            isRunningTick = true;
            try
            {
                for (var i = 0; i < registrations.Count; i++)
                {
                    var tickable = registrations[i].Tickable;
                    if (IsPendingUnregistration(tickable) ||
                        (tickable is UnityEngine.Object unityObject && unityObject == null))
                    {
                        continue;
                    }

                    if (tickable is IPhysicsAuthorityTransitionListener listener)
                    {
                        listener.ExecuteAuthorityLossCleanup(in context);
                    }
                }
            }
            finally
            {
                isRunningTick = false;
                ApplyPendingRegistrationChanges();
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
                if (ReferenceEquals(current.Tickable, tickable))
                {
                    if ((isRunningTick || isChangingAuthority) &&
                        RemovePendingUnregistration(tickable))
                    {
                        return true;
                    }

                    return false;
                }

                if (current.StableId == stableRegistrationId)
                {
                    return false;
                }
            }

            for (var i = 0; i < pendingRegistrations.Count; i++)
            {
                var pending = pendingRegistrations[i];
                if (ReferenceEquals(pending.Tickable, tickable) ||
                    pending.StableId == stableRegistrationId)
                {
                    return false;
                }
            }

            if (isChangingAuthority)
            {
                return false;
            }

            var registration = new Registration(stableRegistrationId, tickable);
            if (isRunningTick)
            {
                pendingRegistrations.Add(registration);
                return true;
            }

            registrations.Add(registration);
            registrations.Sort(CompareRegistrations);
            return true;
        }

        public bool Unregister(IPhysicsTickable tickable)
        {
            if (tickable == null)
            {
                return false;
            }

            for (var i = pendingRegistrations.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(pendingRegistrations[i].Tickable, tickable))
                {
                    pendingRegistrations.RemoveAt(i);
                    return true;
                }
            }

            for (var i = registrations.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(registrations[i].Tickable, tickable))
                {
                    continue;
                }

                if (isRunningTick || isChangingAuthority)
                {
                    if (!IsPendingUnregistration(tickable))
                    {
                        pendingUnregistrations.Add(tickable);
                    }
                }
                else
                {
                    registrations.RemoveAt(i);
                }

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

            if (isRunningTick || isChangingAuthority)
            {
                throw new InvalidOperationException(
                    "Physics ticks cannot be run reentrantly or during an authority transition.");
            }

            simulationTick++;
            var context = new PhysicsTickContext(simulationTick, deltaTime, hasSimulationAuthority);
            isRunningTick = true;
            try
            {
                for (var i = 0; i < registrations.Count; i++)
                {
                    var tickable = registrations[i].Tickable;
                    if (IsPendingUnregistration(tickable) ||
                        (tickable is UnityEngine.Object unityObject && unityObject == null))
                    {
                        continue;
                    }

                    tickable.PhysicsTick(in context);
                }
            }
            finally
            {
                isRunningTick = false;
                ApplyPendingRegistrationChanges();
            }
        }

        private bool IsPendingUnregistration(IPhysicsTickable tickable)
        {
            for (var i = 0; i < pendingUnregistrations.Count; i++)
            {
                if (ReferenceEquals(pendingUnregistrations[i], tickable))
                {
                    return true;
                }
            }

            return false;
        }

        private bool RemovePendingUnregistration(IPhysicsTickable tickable)
        {
            for (var i = pendingUnregistrations.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(pendingUnregistrations[i], tickable))
                {
                    continue;
                }

                pendingUnregistrations.RemoveAt(i);
                return true;
            }

            return false;
        }

        private void ApplyPendingRegistrationChanges()
        {
            for (var pendingIndex = 0;
                 pendingIndex < pendingUnregistrations.Count;
                 pendingIndex++)
            {
                var tickable = pendingUnregistrations[pendingIndex];
                for (var registrationIndex = registrations.Count - 1;
                     registrationIndex >= 0;
                     registrationIndex--)
                {
                    if (ReferenceEquals(registrations[registrationIndex].Tickable, tickable))
                    {
                        registrations.RemoveAt(registrationIndex);
                        break;
                    }
                }
            }

            pendingUnregistrations.Clear();
            if (pendingRegistrations.Count == 0)
            {
                return;
            }

            for (var i = 0; i < pendingRegistrations.Count; i++)
            {
                registrations.Add(pendingRegistrations[i]);
            }

            pendingRegistrations.Clear();
            registrations.Sort(CompareRegistrations);
        }

        private static int CompareRegistrations(Registration left, Registration right)
        {
            var order = left.Tickable.TickOrder.CompareTo(right.Tickable.TickOrder);
            return order != 0 ? order : left.StableId.CompareTo(right.StableId);
        }
    }
}
