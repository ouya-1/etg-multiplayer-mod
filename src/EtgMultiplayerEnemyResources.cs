using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public sealed partial class EtgMultiplayerPlugin
    {
        private const string StatueResourcePrefix = "etgm-statue:";
        private const string StatueDatabaseGuid = "3f11bbbc439c4086a180eb0fb9990cb4";

        private static bool IsStatuePartName(string name)
        {
            return name == "AK47" || name == "Shotgun" || name == "Uzi" || name == "DesertEagle";
        }

        private static AIActor FindStatueResourcePart(GameObject root, string partName)
        {
            if (root == null || root.GetComponent<BossStatuesController>() == null
                || !IsStatuePartName(partName) || root.transform.childCount > 64) return null;
            AIActor found = null;
            for (int i = 0; i < root.transform.childCount; i++)
            {
                Transform child = root.transform.GetChild(i);
                if (child.name != partName) continue;
                AIActor actor = child.GetComponent<AIActor>();
                if (actor == null || child.GetComponent<BossStatueController>() == null) return null;
                if (found != null) return null;
                found = actor;
            }
            return found;
        }

        private static string EnemyResourceIdentity(AIActor actor)
        {
            if (actor == null) return null;
            if (!string.IsNullOrEmpty(actor.EnemyGuid)) return actor.EnemyGuid;
            // Native Kill Pillars children have no EnemyGuid. Keep gameplay identity untouched.
            Transform parent = actor.transform.parent;
            if (parent == null || FindStatueResourcePart(parent.gameObject, actor.name) != actor) return null;
            return StatueResourcePrefix + actor.name;
        }

        private static AIActor ResolveEnemyResourcePrefab(string identity)
        {
            if (string.IsNullOrEmpty(identity)) return null;
            if (!identity.StartsWith(StatueResourcePrefix, StringComparison.Ordinal))
                return EnemyDatabase.GetOrLoadByGuid(identity);
            string partName = identity.Substring(StatueResourcePrefix.Length);
            if (!IsStatuePartName(partName)) return null;
            AIActorDummy dummy = EnemyDatabase.GetOrLoadByGuid(StatueDatabaseGuid) as AIActorDummy;
            return dummy == null ? null : FindStatueResourcePart(dummy.realPrefab, partName);
        }
    }
}
