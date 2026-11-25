using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class EnemyVfxPoolReference : MonoBehaviour
    {
        internal static readonly FieldInfo SpawnedObjects = AccessTools.Field(typeof(VFXComplex), "m_spawnedObjects");
        internal List<GameObject> references;

        private void OnDespawned()
        {
            if (references == null) return;
            for (int index = 0; index < references.Count; index++)
                if (ReferenceEquals(references[index], gameObject)) references[index] = null;
            references = null;
        }
    }
}
