using System;
using FireCoop.Core.Interaction;
using FireCoop.Core.Networking;
using FireCoop.Core.Physics;
using FireCoop.Hose;
using FireCoop.Interaction;
using FireCoop.Ragdoll;
using UnityEngine;

namespace FireCoop.Networking
{
    [DisallowMultipleComponent]
    public sealed class CharacterPhysicsFacade : MonoBehaviour
    {
        [SerializeField]
        private RagdollLocomotionController locomotionController;

        [SerializeField]
        private ActiveRagdollPoseDriver ragdollController;

        [SerializeField]
        private HandGripController leftGripController;

        [SerializeField]
        private HandGripController rightGripController;

        [SerializeField]
        private HosePressureController hosePressureController;

        private IPhysicsAuthority authority;
        private bool hasAppliedCommand;

        public NetworkObjectId CharacterId { get; private set; }
        public ulong OwnerPeerId { get; private set; }
        public CharacterPhysicsCommand LastAppliedCommand { get; private set; }
        public uint LastAppliedSequence { get; private set; }
        public int AuthorityViolationCount { get; private set; }
        public int DisconnectCleanupCount { get; private set; }
        public bool IsConfigured => CharacterId.IsValid && OwnerPeerId != 0UL;
        public IPhysicsAuthority Authority => authority;
        public ActiveRagdollPoseDriver RagdollController => ragdollController;
        public HandGripController LeftGripController => leftGripController;
        public HandGripController RightGripController => rightGripController;
        public HosePressureController HosePressureController => hosePressureController;

        public event Action<CharacterPhysicsFacade> OwnedTransientCleanupRequested;

        public void Configure(
            in NetworkObjectId characterId,
            ulong ownerPeerId,
            IPhysicsAuthority physicsAuthority,
            RagdollLocomotionController locomotion,
            ActiveRagdollPoseDriver ragdoll,
            HandGripController leftGrip,
            HandGripController rightGrip,
            HosePressureController hosePressure)
        {
            if (!characterId.IsValid)
            {
                throw new ArgumentException("A valid network character ID is required.", nameof(characterId));
            }

            if (ownerPeerId == 0UL)
            {
                throw new ArgumentOutOfRangeException(nameof(ownerPeerId));
            }

            CharacterId = characterId;
            OwnerPeerId = ownerPeerId;
            authority = physicsAuthority;
            locomotionController = locomotion;
            ragdollController = ragdoll;
            leftGripController = leftGrip;
            rightGripController = rightGrip;
            hosePressureController = hosePressure;
            LastAppliedCommand = default;
            LastAppliedSequence = 0U;
            hasAppliedCommand = false;
            AuthorityViolationCount = 0;
            DisconnectCleanupCount = 0;
        }

        public bool TryApplyCommand(in CharacterPhysicsCommand command)
        {
            if (!IsConfigured || command.CharacterId != CharacterId)
            {
                return false;
            }

            if (!HasAuthority("NETWORK_CHARACTER_COMMAND_WITHOUT_AUTHORITY"))
            {
                return false;
            }

            if (hasAppliedCommand &&
                !NetworkProtocol.IsNewerSequence(command.Sequence, LastAppliedSequence))
            {
                return false;
            }

            // Pressure performs its own feature-level authority check. Run that check before
            // publishing movement/grip intents so a mismatched coordinator cannot partially
            // apply one command.
            if (hosePressureController != null &&
                !hosePressureController.TrySetTargetPressure(command.PressureTarget / 255f))
            {
                return false;
            }

            var move = command.GetMoveVector();
            locomotionController?.SetMoveIntent(new Vector3(move.x, 0f, move.y));

            ApplyGripIntent(
                leftGripController,
                command.InputFlags,
                CharacterInputFlags.LeftGripHeld,
                CharacterInputFlags.LeftGripPressed,
                CharacterInputFlags.LeftGripReleased,
                command.LeftGripEdgeSequence,
                hasAppliedCommand ? LastAppliedCommand.LeftGripEdgeSequence : 0U,
                hasAppliedCommand);
            ApplyGripIntent(
                rightGripController,
                command.InputFlags,
                CharacterInputFlags.RightGripHeld,
                CharacterInputFlags.RightGripPressed,
                CharacterInputFlags.RightGripReleased,
                command.RightGripEdgeSequence,
                hasAppliedCommand ? LastAppliedCommand.RightGripEdgeSequence : 0U,
                hasAppliedCommand);

            LastAppliedCommand = command;
            LastAppliedSequence = command.Sequence;
            hasAppliedCommand = true;
            return true;
        }

        public bool TryCleanupDisconnectedPeer(ulong peerId)
        {
            if (!IsConfigured || peerId == 0UL || peerId != OwnerPeerId)
            {
                return false;
            }

            if (!HasAuthority("NETWORK_CHARACTER_DISCONNECT_CLEANUP_WITHOUT_AUTHORITY"))
            {
                return false;
            }

            locomotionController?.SetMoveIntent(Vector3.zero);
            var leftClean = leftGripController == null ||
                            leftGripController.TryExecuteLifecycleTeardown(
                                GripReleaseReason.AuthorityLost);
            var rightClean = rightGripController == null ||
                             rightGripController.TryExecuteLifecycleTeardown(
                                 GripReleaseReason.AuthorityLost);
            var pressureClean = true;
            if (hosePressureController != null)
            {
                hosePressureController.QueueAuthorityLossCleanup();
                var cleanupContext = new PhysicsTickContext(
                    authority.SimulationTick,
                    Time.fixedDeltaTime,
                    true);
                hosePressureController.ExecuteAuthorityLossCleanup(in cleanupContext);
                pressureClean = hosePressureController.IsAuthorityStateClean;
            }

            var transientsClean = InvokeTransientCleanupSafely();
            DisconnectCleanupCount++;
            LastAppliedCommand = default;
            LastAppliedSequence = 0U;
            hasAppliedCommand = false;
            return leftClean && rightClean && pressureClean && transientsClean;
        }

        private bool InvokeTransientCleanupSafely()
        {
            var handlers = OwnedTransientCleanupRequested;
            if (handlers == null)
            {
                return true;
            }

            var clean = true;
            var invocationList = handlers.GetInvocationList();
            for (var i = 0; i < invocationList.Length; i++)
            {
                try
                {
                    ((Action<CharacterPhysicsFacade>)invocationList[i]).Invoke(this);
                }
                catch (Exception exception)
                {
                    clean = false;
                    Debug.LogException(exception, this);
                }
            }

            return clean;
        }

        private static void ApplyGripIntent(
            HandGripController controller,
            CharacterInputFlags flags,
            CharacterInputFlags heldFlag,
            CharacterInputFlags pressedFlag,
            CharacterInputFlags releasedFlag,
            uint edgeSequence,
            uint previousEdgeSequence,
            bool hasPreviousCommand)
        {
            if (controller == null)
            {
                return;
            }

            var held = (flags & heldFlag) != 0;
            var edgeAdvanced = hasPreviousCommand
                ? NetworkProtocol.IsNewerSequence(edgeSequence, previousEdgeSequence)
                : edgeSequence != 0U;

            // Held state is repeated in every command while edge flags are one-shot. If the
            // press/release packet is lost, recover the latest edge from its newer edge sequence
            // and final held state instead of leaving the server permanently divergent.
            var pressed = (flags & pressedFlag) != 0 || (edgeAdvanced && held);
            var released = (flags & releasedFlag) != 0 || (edgeAdvanced && !held);
            var intent = new GripIntent(
                held,
                pressed,
                released,
                edgeSequence);
            controller.SetIntent(in intent);
        }

        private bool HasAuthority(string assertionMessage)
        {
            if (authority != null && authority.HasSimulationAuthority)
            {
                return true;
            }

            AuthorityViolationCount++;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Debug.LogAssertion(assertionMessage, this);
#endif
            return false;
        }
    }
}
