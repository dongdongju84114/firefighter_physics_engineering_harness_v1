using FireCoop.Core.Networking;
using UnityEngine;

namespace FireCoop.Networking
{
    public sealed class ServerCommandValidator : IServerCommandValidator
    {
        private const CharacterInputFlags KnownInputFlags =
            CharacterInputFlags.JumpPressed |
            CharacterInputFlags.LeftGripHeld |
            CharacterInputFlags.LeftGripPressed |
            CharacterInputFlags.LeftGripReleased |
            CharacterInputFlags.RightGripHeld |
            CharacterInputFlags.RightGripPressed |
            CharacterInputFlags.RightGripReleased;

        private readonly int maximumPitchMagnitude;

        public ServerCommandValidator(
            int maximumPitchMagnitude = NetworkPhysicsProfile.DefaultMaximumPitchMagnitude)
        {
            this.maximumPitchMagnitude = Mathf.Clamp(
                maximumPitchMagnitude,
                1,
                short.MaxValue);
        }

        public ServerCommandValidator(NetworkPhysicsProfile profile)
            : this(profile != null
                ? profile.MaximumPitchMagnitude
                : NetworkPhysicsProfile.DefaultMaximumPitchMagnitude)
        {
        }

        public bool TryValidate(
            in CharacterPhysicsCommand command,
            in CommandValidationContext context,
            out CharacterPhysicsCommand sanitizedCommand,
            out CommandValidationFailure failure)
        {
            sanitizedCommand = default;
            failure = CommandValidationFailure.None;

            if (!command.Header.IsValid ||
                !command.CharacterId.IsValid ||
                (command.InputFlags & ~KnownInputFlags) != 0)
            {
                failure = CommandValidationFailure.Malformed;
                return false;
            }

            if (command.Header.ProtocolVersion != NetworkProtocol.CurrentVersion)
            {
                failure = CommandValidationFailure.ProtocolMismatch;
                return false;
            }

            if (context.SessionEpoch == 0UL ||
                command.Header.SessionEpoch != context.SessionEpoch ||
                command.CharacterId.SessionEpoch != context.SessionEpoch)
            {
                failure = CommandValidationFailure.SessionMismatch;
                return false;
            }

            if (context.SourcePeerId == 0UL ||
                context.SourcePeerId != context.CharacterOwnerPeerId)
            {
                failure = CommandValidationFailure.OwnerMismatch;
                return false;
            }

            if (!context.ExpectedCharacterId.IsValid ||
                command.CharacterId != context.ExpectedCharacterId)
            {
                failure = CommandValidationFailure.UnknownCharacter;
                return false;
            }

            if (context.HasAcceptedSequence)
            {
                if (command.Sequence == context.LastAcceptedSequence)
                {
                    failure = CommandValidationFailure.DuplicateSequence;
                    return false;
                }

                if (!NetworkProtocol.IsNewerSequence(
                        command.Sequence,
                        context.LastAcceptedSequence))
                {
                    failure = CommandValidationFailure.StaleSequence;
                    return false;
                }
            }

            if (!ValidateTick(command.ClientTick, context, out failure))
            {
                return false;
            }

            if (!ValidateGripEdges(command.InputFlags))
            {
                failure = CommandValidationFailure.InvalidInput;
                return false;
            }

            if (!ValidateCandidate(command.CandidateHintId, context.SessionEpoch))
            {
                failure = CommandValidationFailure.CandidateHintInvalid;
                return false;
            }

            var clampedPitch = (short)Mathf.Clamp(
                command.LookPitch,
                -maximumPitchMagnitude,
                maximumPitchMagnitude);
            var moveX = command.MoveX == sbyte.MinValue ? (sbyte)-127 : command.MoveX;
            var moveY = command.MoveY == sbyte.MinValue ? (sbyte)-127 : command.MoveY;
            sanitizedCommand = new CharacterPhysicsCommand(
                command.Header,
                command.CharacterId,
                moveX,
                moveY,
                command.LookYaw,
                clampedPitch,
                command.InputFlags,
                command.LeftGripEdgeSequence,
                command.RightGripEdgeSequence,
                command.PressureTarget,
                command.CandidateHintId);
            return true;
        }

        private static bool ValidateTick(
            uint clientTick,
            in CommandValidationContext context,
            out CommandValidationFailure failure)
        {
            failure = CommandValidationFailure.None;
            if (NetworkProtocol.IsNewerSequence(clientTick, context.ServerTick))
            {
                var futureTicks = unchecked(clientTick - context.ServerTick);
                if (futureTicks > context.MaximumFutureTicks)
                {
                    failure = CommandValidationFailure.FutureTick;
                    return false;
                }
            }
            else
            {
                var ageTicks = unchecked(context.ServerTick - clientTick);
                if (ageTicks > context.MaximumCommandAgeTicks)
                {
                    failure = CommandValidationFailure.ExpiredTick;
                    return false;
                }
            }

            if (!context.HasAcceptedSequence || context.MinimumTicksBetweenCommands == 0U)
            {
                return true;
            }

            if (!NetworkProtocol.IsNewerSequence(
                    clientTick,
                    context.LastAcceptedClientTick))
            {
                failure = CommandValidationFailure.RateExceeded;
                return false;
            }

            var elapsedTicks = unchecked(clientTick - context.LastAcceptedClientTick);
            if (elapsedTicks < context.MinimumTicksBetweenCommands)
            {
                failure = CommandValidationFailure.RateExceeded;
                return false;
            }

            return true;
        }

        private static bool ValidateGripEdges(CharacterInputFlags flags)
        {
            return ValidateGripEdge(
                       flags,
                       CharacterInputFlags.LeftGripHeld,
                       CharacterInputFlags.LeftGripPressed,
                       CharacterInputFlags.LeftGripReleased) &&
                   ValidateGripEdge(
                       flags,
                       CharacterInputFlags.RightGripHeld,
                       CharacterInputFlags.RightGripPressed,
                       CharacterInputFlags.RightGripReleased);
        }

        private static bool ValidateGripEdge(
            CharacterInputFlags flags,
            CharacterInputFlags heldFlag,
            CharacterInputFlags pressedFlag,
            CharacterInputFlags releasedFlag)
        {
            var held = (flags & heldFlag) != 0;
            var pressed = (flags & pressedFlag) != 0;
            var released = (flags & releasedFlag) != 0;
            return !(pressed && released) &&
                   (!pressed || held) &&
                   (!released || !held);
        }

        private static bool ValidateCandidate(
            in NetworkObjectId candidate,
            ulong sessionEpoch)
        {
            if (NetworkByteCodec.IsDefaultObjectId(candidate))
            {
                return true;
            }

            return candidate.IsValid && candidate.SessionEpoch == sessionEpoch;
        }
    }
}
