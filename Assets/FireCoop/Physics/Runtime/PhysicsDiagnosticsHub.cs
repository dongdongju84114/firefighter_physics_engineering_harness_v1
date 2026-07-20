using System.Collections.Generic;
using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Physics
{
    public sealed class PhysicsDiagnosticsHub : MonoBehaviour, IPhysicsDiagnosticsSink
    {
        private readonly HashSet<int> emittedKeys = new HashSet<int>();

        public void Report(in PhysicsDiagnosticSample sample)
        {
            var key = ComputeKey(sample.SourceId, sample.Code);
            if (!emittedKeys.Add(key))
            {
                return;
            }

            var message = $"[Physics:{sample.Code}] source={sample.SourceId} tick={sample.Tick} value={sample.Value}";
            switch (sample.Severity)
            {
                case PhysicsDiagnosticSeverity.Info:
                    Debug.Log(message, this);
                    break;
                case PhysicsDiagnosticSeverity.Warning:
                    Debug.LogWarning(message, this);
                    break;
                default:
                    Debug.LogError(message, this);
                    break;
            }
        }

        public void ClearRateLimit()
        {
            emittedKeys.Clear();
        }

        private static int ComputeKey(int sourceId, string code)
        {
            unchecked
            {
                return (sourceId * 397) ^ (code != null ? code.GetHashCode() : 0);
            }
        }
    }
}
