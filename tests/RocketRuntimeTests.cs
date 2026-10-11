using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private IEnumerator TestNativeRocketCleanup()
    {
        GameObject effect = (GameObject)ResourceCache.Acquire("Global VFX/VFX_Item_Spawn_Poof");
        GameObject pooled = SpawnManager.SpawnVFX(effect, GameManager.Instance.PrimaryPlayer.CenterPosition,
            Quaternion.identity);
        if (pooled != null) SpawnManager.Despawn(pooled);
        // SpawnManager itself is deliberately unmodified: this is the native fault.
        bool nativeRejectsNull = false;
        try { SpawnManager.Despawn((GameObject)null); }
        catch (NullReferenceException) { nativeRejectsNull = true; }
        Check(nativeRejectsNull, "native pooled Despawn reproduces the missing rocket marker fault");

        AIActor spriteSource = EnemyDatabase.GetOrLoadByGuid(BulletKinGuid);
        GameObject impactPrefab = new GameObject("EtgmRocketImpactProbe");
        impactPrefab.AddComponent<RocketImpactProbe>();
        Vector3 position = GameManager.Instance.PrimaryPlayer.CenterPosition;
        for (int mode = 0; mode < 3; mode++)
        {
            GameObject marker = mode == 0 ? null : new GameObject("EtgmRocketMarker");
            if (mode == 1)
            {
                UnityEngine.Object.Destroy(marker);
                yield return null;
            }
            GameObject root = new GameObject("EtgmRocketCleanupTest");
            tk2dSprite.AddComponent(root, spriteSource.sprite.Collection, spriteSource.sprite.spriteId);
            root.transform.position = position;
            SkyRocket rocket = root.AddComponent<SkyRocket>();
            rocket.enabled = false;
            rocket.DoExplosion = false;
            rocket.SpawnVfx = new VFXPool();
            rocket.SpawnObject = impactPrefab;
            rocket.DescentCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            rocket.Start();
            SetRocketField(rocket, "m_state", SkyRocket.SkyRocketState.Descend);
            SetRocketField(rocket, "m_timer", -1f);
            SetRocketField(rocket, "m_targetLandPosition", position);
            SetRocketField(rocket, "m_landingTarget", marker);
            RocketImpactProbe.Impacts = 0;
            Exception failure = null;
            try { rocket.Update(); }
            catch (Exception e) { failure = e; }
            Check(failure == null, "rocket landing completes with marker mode " + mode
                + (failure == null ? "" : ": " + failure.GetType().Name));
            Check(RocketImpactProbe.Impacts == 1, "rocket native impact runs exactly once with marker mode " + mode);
            yield return null;
            Check(rocket == null, "rocket is destroyed after landing with marker mode " + mode);
            Check(marker == null, "rocket marker is absent after landing with marker mode " + mode);
            if (root != null) UnityEngine.Object.Destroy(root);
            foreach (RocketImpactProbe probe in UnityEngine.Object.FindObjectsOfType<RocketImpactProbe>())
                if (probe.gameObject != impactPrefab) UnityEngine.Object.Destroy(probe.gameObject);
        }
        UnityEngine.Object.Destroy(impactPrefab);
        yield return null;
    }

    private static void SetRocketField(SkyRocket rocket, string name, object value)
    {
        typeof(SkyRocket).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(rocket, value);
    }
}

public sealed class RocketImpactProbe : MonoBehaviour
{
    public static int Impacts;
    private void Awake() { Impacts++; }
}
