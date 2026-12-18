using UnityEngine;

namespace EtgMultiplayer
{
    internal static class GunEffectAnchor
    {
        internal static bool TrySelectVisual(GameObject root, tk2dBaseSprite sprite, bool drawReady,
            ushort visualGunId, ushort gunId, out Transform anchor)
        {
            anchor = null;
            if (root == null || sprite == null || !drawReady || visualGunId != gunId) return false;
            anchor = root.transform;
            return true;
        }

        internal static bool TryResolveVisibility(bool secondary, ushort gunId, ushort equipmentRevision,
            ushort descriptorRevision, ushort primaryGunId, byte secondaryFlags, ushort secondaryGunId,
            GameObject root, tk2dBaseSprite sprite, out bool visible)
        {
            visible = false;
            if (descriptorRevision != equipmentRevision
                || (secondary ? (secondaryFlags & 1) == 0 || secondaryGunId != gunId
                    : primaryGunId != gunId)) return false;
            visible = root.activeInHierarchy && sprite.renderer.enabled;
            return true;
        }
    }
}
