using System;
using System.Collections.Generic;

// R6-P13 legacy reference (plan 9.4 step 6: "reverse index replaces the hot-path
// full-table lookup").  This is the *pre-R6-P13* shape of two removals in its
// smallest honest form:
//
//   * the pickup object table was searched by value on every removal (walk the
//     whole table, compare each entry, collect the keys that point at the entry),
//   * detaching a pickup's interaction asked *every* room whether it held the
//     interactable, and each of those questions is itself a registry scan inside
//     the room.
//
// Both are correct - the point is the cost.  The offline case drives this
// reference and the shipped shape with the same table sizes and requires them to
// disagree: the reference must visit a table-sized number of entries per removal,
// the shipped rule must visit one key and one room.
public static class R6LegacyIndexReference
{
    public sealed class LegacyPickupTable
    {
        private readonly Dictionary<int, int> byObject = new Dictionary<int, int>();
        public long entriesScanned;
        public long removals;

        public void Add(int objectId, int netId)
        {
            byObject[objectId] = netId;
        }

        // The legacy removal: find every key whose value is this net id.
        public void Remove(int netId)
        {
            removals++;
            List<int> stale = new List<int>();
            foreach (KeyValuePair<int, int> item in byObject)
            {
                entriesScanned++;
                if (item.Value == netId) stale.Add(item.Key);
            }
            for (int i = 0; i < stale.Count; i++)
            {
                byObject.Remove(stale[i]);
                entriesScanned++;
            }
        }

        public int Count { get { return byObject.Count; } }
    }

    // The legacy detach: ask every room in the dungeon.
    public sealed class LegacyRoomRegistry
    {
        private readonly List<HashSet<int>> rooms = new List<HashSet<int>>();
        public long roomsVisited;

        public LegacyRoomRegistry(int roomCount)
        {
            for (int i = 0; i < roomCount; i++) rooms.Add(new HashSet<int>());
        }

        public void Register(int room, int interactable)
        {
            rooms[room].Add(interactable);
        }

        public void DetachEveryRoom(int interactable)
        {
            for (int i = 0; i < rooms.Count; i++)
            {
                roomsVisited++;
                rooms[i].Remove(interactable);
            }
        }

        public int RoomCount { get { return rooms.Count; } }
    }

    // The shipped shape reduced to the same operations: one key on the entry, one
    // room resolved from the object's own position.
    public sealed class IndexedPickupTable
    {
        private readonly Dictionary<int, int> byObject = new Dictionary<int, int>();
        private readonly Dictionary<int, int> objectOfNetId = new Dictionary<int, int>();
        public long entriesVisited;
        public long removals;

        public void Add(int objectId, int netId)
        {
            byObject[objectId] = netId;
            objectOfNetId[netId] = objectId;
        }

        public void Remove(int netId)
        {
            removals++;
            int objectId;
            if (!objectOfNetId.TryGetValue(netId, out objectId)) return;
            objectOfNetId.Remove(netId);
            entriesVisited++;
            byObject.Remove(objectId);
        }

        public int Count { get { return byObject.Count; } }
    }

    public sealed class IndexedRoomRegistry
    {
        private readonly List<HashSet<int>> rooms = new List<HashSet<int>>();
        private readonly Dictionary<int, int> roomOfInteractable = new Dictionary<int, int>();
        public long roomsVisited;
        public long fallbacks;

        public IndexedRoomRegistry(int roomCount)
        {
            for (int i = 0; i < roomCount; i++) rooms.Add(new HashSet<int>());
        }

        public void Register(int room, int interactable)
        {
            rooms[room].Add(interactable);
            roomOfInteractable[interactable] = room;
        }

        public void Detach(int interactable)
        {
            int room;
            if (roomOfInteractable.TryGetValue(interactable, out room))
            {
                roomOfInteractable.Remove(interactable);
                roomsVisited++;
                rooms[room].Remove(interactable);
                return;
            }
            // Unknown owner: the full walk is the fallback, and it is counted.
            fallbacks++;
            for (int i = 0; i < rooms.Count; i++)
            {
                roomsVisited++;
                rooms[i].Remove(interactable);
            }
        }

        public int RoomCount { get { return rooms.Count; } }
    }

    public static string Describe(long legacyScan, long indexedScan, long legacyRooms, long indexedRooms,
        long fallbacks)
    {
        return "legacyScanVisits=" + legacyScan + " indexedScanVisits=" + indexedScan
            + " legacyDetachRooms=" + legacyRooms + " indexedDetachRooms=" + indexedRooms
            + " fallbacks=" + fallbacks;
    }

    // R6-P14 legacy reference (plan 9.4 step 6 "index updated by dirty marks, not full
    // walks"): the pre-P14 environment lookup answered an id by walking the whole per-kind
    // list and recomputing the object's id - each of those computations does a room lookup -
    // and a moved object was only findable under its new id after the next scene rebuild,
    // because the list is only refreshed by a rebuild.
    public sealed class LegacyEnvironmentIndex
    {
        private readonly List<int> ids = new List<int>();
        public long idComputations;
        public long rebuilds;
        public long lookups;

        public void Seed(IEnumerable<int> objectIds)
        {
            rebuilds++;
            ids.Clear();
            foreach (int id in objectIds) ids.Add(id);
        }

        public bool Lookup(int id)
        {
            lookups++;
            for (int i = 0; i < ids.Count; i++)
            {
                idComputations++;
                if (ids[i] == id) return true;
            }
            return false;
        }

        public int Size { get { return ids.Count; } }
    }

    // The shipped shape: the id index is seeded by the same walk that fills the list, and an
    // object our own code moved is re-indexed on the spot (one entry out, one in).
    public sealed class SeededEnvironmentIndex
    {
        private readonly Dictionary<int, int> index = new Dictionary<int, int>();
        private readonly Dictionary<int, int> idOfSlot = new Dictionary<int, int>();
        public long idComputations;
        public long rebuilds;
        public long lookups;
        public long invalidations;
        public long movedWithoutRebuild;

        public void Seed(IEnumerable<int> objectIds)
        {
            rebuilds++;
            index.Clear();
            idOfSlot.Clear();
            int slot = 0;
            foreach (int id in objectIds)
            {
                index[id] = slot;
                idOfSlot[slot] = id;
                slot++;
            }
        }

        public void Move(int slot, int newId)
        {
            int oldId;
            if (idOfSlot.TryGetValue(slot, out oldId))
            {
                int holder;
                if (index.TryGetValue(oldId, out holder) && holder == slot)
                {
                    index.Remove(oldId);
                    invalidations++;
                }
                idOfSlot.Remove(slot);
            }
            index[newId] = slot;
            idOfSlot[slot] = newId;
            movedWithoutRebuild++;
        }

        public bool Lookup(int id)
        {
            lookups++;
            idComputations++;
            int slot;
            return index.TryGetValue(id, out slot);
        }

        public int Size { get { return index.Count; } }
    }
}
