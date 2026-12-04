namespace EtgMultiplayer
{
    using System.Collections.Generic;
    using Dungeonator;
    using UnityEngine;

    internal struct FloorScenes
    {
        private readonly Dungeon dungeon;
        private readonly GameObject roomsHost;

        internal FloorScenes(Dungeon dungeon)
        {
            this.dungeon = dungeon;
            roomsHost = GameObject.Find("_Rooms");
            if (roomsHost == null || roomsHost.scene == dungeon.gameObject.scene)
                roomsHost = GameObject.Find("_Doors");
            if (roomsHost != null && roomsHost.scene == dungeon.gameObject.scene) roomsHost = null;
        }

        internal bool Contains(GameObject target)
        {
            return target.scene == dungeon.gameObject.scene || (roomsHost != null && target.scene == roomsHost.scene);
        }

        internal bool ReadRoots(int pass, List<GameObject> roots)
        {
            roots.Clear();
            if (pass == 0) dungeon.gameObject.scene.GetRootGameObjects(roots);
            else if (pass == 1 && roomsHost != null) roomsHost.scene.GetRootGameObjects(roots);
            else return false;
            return true;
        }
    }
}
