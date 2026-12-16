using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class ReplaySpriteMesh
    {
        private tk2dBaseSprite owner;
        private Quaternion rotation;
        private Vector3 scale;

        internal void Reset()
        {
            owner = null;
            rotation = default(Quaternion);
            scale = Vector3.zero;
        }

        public static ReplaySpriteMesh For<TKey>(Dictionary<TKey, ReplaySpriteMesh> meshes, TKey key)
        {
            ReplaySpriteMesh mesh;
            if (!meshes.TryGetValue(key, out mesh)) meshes.Add(key, mesh = new ReplaySpriteMesh());
            return mesh;
        }

        public void Apply(tk2dBaseSprite sprite, bool perpendicular)
        {
            bool actual = sprite.IsPerpendicular;
            Transform transform = sprite.transform;
            Quaternion currentRotation = transform.rotation;
            Vector3 currentScale = transform.lossyScale;
            if (actual != perpendicular || owner != sprite || rotation.x != currentRotation.x
                || rotation.y != currentRotation.y || rotation.z != currentRotation.z || rotation.w != currentRotation.w
                || scale.x != currentScale.x || scale.y != currentScale.y || scale.z != currentScale.z)
            {
                sprite.IsPerpendicular = perpendicular;
                owner = sprite;
                rotation = currentRotation;
                scale = currentScale;
            }
        }
    }
}
