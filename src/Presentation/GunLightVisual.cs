using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class GunLightVisual
    {
        internal Light Light;
        private Transform anchor;
        private ushort gunId, equipmentRevision;

        internal void Apply(GunLightWire.Frame frame, Transform finalAnchor, bool anchorVisible = true)
        {
            if (anchor != finalAnchor || gunId != frame.GunId || equipmentRevision != frame.EquipmentRevision) Clear();
            if (Light == null)
            {
                Gun template = PickupObjectDatabase.GetById(frame.GunId) as Gun;
                if (template == null || template.light == null) return;
                GameObject root = new GameObject("EtgmGunLight_" + frame.Slot + "_" + ((frame.Flags & GunLightWire.Secondary) != 0 ? "secondary" : "primary"));
                Light = root.AddComponent<Light>();
                Light.enabled = false;
                Light.cookie = template.light.cookie; Light.cookieSize = template.light.cookieSize;
                Light.flare = template.light.flare;
                Light.shadowBias = template.light.shadowBias; Light.shadowNormalBias = template.light.shadowNormalBias;
                Light.shadowNearPlane = template.light.shadowNearPlane; Light.shadowStrength = template.light.shadowStrength;
                Light.shadowResolution = template.light.shadowResolution;
                anchor = finalAnchor; gunId = frame.GunId; equipmentRevision = frame.EquipmentRevision;
                root.transform.SetParent(finalAnchor, false);
            }
            Light.gameObject.layer = frame.Layer;
            Light.type = frame.Type; Light.shadows = frame.Shadows; Light.renderMode = frame.RenderMode;
            Light.cullingMask = frame.CullingMask; Light.color = frame.Color;
            Light.intensity = frame.Intensity; Light.range = frame.Range;
            Light.spotAngle = frame.SpotAngle; Light.bounceIntensity = frame.BounceIntensity;
            Transform transform = Light.transform;
            transform.localPosition = frame.Position;
            transform.localRotation = frame.Rotation;
            transform.localScale = frame.Scale;
            Vector3 position = transform.position;
            position.z = position.y + frame.Depth;
            transform.position = position;
            Light.enabled = anchorVisible && (frame.Flags & GunLightWire.Visible) != 0;
        }

        internal void Clear()
        {
            if (Light != null)
            {
                Light.enabled = false;
                Object.Destroy(Light.gameObject);
            }
            Light = null; anchor = null;
        }
    }
}
