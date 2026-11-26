using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class TalkingGunVisual
    {
        internal Transform Point;
        private Transform gunRoot;
        private uint instance;
        private bool cleared;

        internal void Apply(TalkingGunWire.Frame frame, Transform anchor, bool visible)
        {
            if ((frame.Flags & TalkingGunWire.Present) == 0) { Clear(); return; }
            if (gunRoot != anchor || instance != frame.Instance) Clear();
            bool created = Point == null;
            if (created)
            {
                Point = new GameObject("EtgmTalkingGun_" + frame.Slot + "_" + frame.Instance).transform;
                Point.SetParent(anchor, false);
                gunRoot = anchor; instance = frame.Instance;
            }
            Point.localPosition = frame.Position;
            Point.rotation = Quaternion.identity;
            if (created)
                TextBoxManager.ShowTextBox(Point.TransformPoint(frame.BoxOffset), Point, -1f, frame.Text, string.Empty, false);
            if (!cleared && (frame.Flags & TalkingGunWire.Registered) == 0)
            {
                TextBoxManager.ClearTextBox(Point);
                cleared = true;
            }
            Point.gameObject.SetActive(visible);
        }

        internal void Clear()
        {
            if (Point != null)
            {
                TextBoxManager.ClearTextBoxImmediate(Point);
                Object.Destroy(Point.gameObject);
            }
            Point = null; gunRoot = null; instance = 0; cleared = false;
        }
    }
}
