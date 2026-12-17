using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool TryGetRemoteGunEffectAnchor(int slot, bool secondary, ushort gunId,
            ushort equipmentRevision, out Transform anchor, out bool visible)
        {
            anchor = null;
            visible = false;
            RemoteGunVisual visual;
            var visuals = secondary ? weaponsState.remoteSecondaryGunVisuals : weaponsState.remoteGunVisuals;
            if (!visuals.TryGetValue(slot, out visual) || visual.go == null || visual.sprite == null
                || !visual.drawReady || visual.gunId != gunId) return false;
            anchor = visual.go.transform;
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            if (descriptor == null || descriptor.equipmentRevision != equipmentRevision
                || (secondary ? (descriptor.secondaryFlags & 1) == 0 || descriptor.secondaryGunId != gunId
                    : descriptor.gunId != gunId)) return false;
            visible = visual.go.activeInHierarchy && visual.sprite.renderer.enabled;
            return true;
        }
    }
}
