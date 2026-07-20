using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public static class RagdollSelfCollisionUtility
    {
        public readonly struct IgnoredPair
        {
            public Collider First { get; }
            public Collider Second { get; }

            public IgnoredPair(Collider first, Collider second)
            {
                First = first;
                Second = second;
            }
        }

        public static IgnoredPair[] IgnoreWithinAvatar(Collider[] colliders)
        {
            if (colliders == null)
            {
                throw new ArgumentNullException(nameof(colliders));
            }

            var pairs = new List<IgnoredPair>();
            for (var i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null)
                {
                    continue;
                }

                for (var j = i + 1; j < colliders.Length; j++)
                {
                    if (colliders[j] == null)
                    {
                        continue;
                    }

                    UnityEngine.Physics.IgnoreCollision(colliders[i], colliders[j], true);
                    pairs.Add(new IgnoredPair(colliders[i], colliders[j]));
                }
            }

            return pairs.ToArray();
        }

        public static void Restore(IgnoredPair[] pairs)
        {
            if (pairs == null)
            {
                return;
            }

            for (var i = 0; i < pairs.Length; i++)
            {
                var pair = pairs[i];
                if (pair.First != null && pair.Second != null)
                {
                    UnityEngine.Physics.IgnoreCollision(pair.First, pair.Second, false);
                }
            }
        }
    }
}
