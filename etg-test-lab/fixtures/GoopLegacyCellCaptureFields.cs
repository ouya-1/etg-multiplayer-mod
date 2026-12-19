using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private long goopCellAddDedup, goopCellAddDedupOverflow;
        private readonly Dictionary<IntVector2, int> goopCellAddFrame = new Dictionary<IntVector2, int>();
        private int goopCellAddFrameStamp = -1;
        private const int GoopCellAddDedupeCapacity = 512;
    }
}
