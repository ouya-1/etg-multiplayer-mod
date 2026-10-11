using System;
using UnityEngine;

public class AIBulletBank
{
    public class Entry { public VFXPool MuzzleFlashEffects; }
    public Entry bullet;
    public Entry GetBullet() { return bullet; }
}
public partial class AIActor { public AIBulletBank bulletBank; }
public static class SpawnManager
{
    public static int SpawnCalls;
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation, bool ignorePools)
    { SpawnCalls++; return null; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin MeduziPlugin(bool client)
        {
            var plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client };
            Time.unscaledTime = 10; Instance = plugin; meduziMuzzleScope = null;
            AIActor actor = new GameObject("Meduzi").AddComponent<AIActor>();
            actor.EnemyGuid = MeduziMuzzleGuid;
            actor.bulletBank = new AIBulletBank { bullet = new AIBulletBank.Entry {
                MuzzleFlashEffects = Pool("magnum-muzzle") } };
            plugin.enemyStates[0] = new EnemyState { actor = actor };
            return plugin;
        }
        private static tk2dSprite MuzzleClone(VFXPool pool)
        {
            tk2dSprite sprite = NativeSprite(pool);
            pool.live.Clear(); // Native SpinAttackBehavior does not request retained pool references.
            return sprite;
        }
        private static void ObserveMuzzle(AIActor actor, tk2dSprite sprite)
        {
            VFXPool pool = MeduziMuzzlePool(actor);
            MeduziMuzzleCapture prior;
            MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
            MeduziMuzzleSpawned(SingleChargePrefab(pool), sprite.gameObject);
            MeduziMuzzlePoolFinalizer(null, prior);
        }
        private static void MeduziCases()
        {
            var host = MeduziPlugin(false);
            AIActor actor = host.enemyStates[0].actor;
            VFXPool pool = MeduziMuzzlePool(actor);
            var harmony = new HarmonyLib.Harmony(); host.InstallMeduziMuzzleHooks(harmony);
            Check(harmony.Patched.Count == 2 && harmony.Patched[0] == "SpawnAtLocalPosition:not-postfix"
                && harmony.Patched[1] == "SpawnVFX:postfix", "muzzle native hook signatures resolve");
            Check(harmony.Finalizers.Contains("SpawnAtLocalPosition"), "muzzle finalizer installed");
            var muzzle = MuzzleClone(pool);
            MeduziMuzzleCapture prior;
            Transform shootPoint = new GameObject("shoot-point").transform;
            shootPoint.parent = actor.transform;
            MeduziMuzzlePoolPrefix(pool, shootPoint, out prior);
            Check(meduziMuzzleScope != null && prior == null, "muzzle exact owner and pool admitted");
            MeduziMuzzleSpawned(SingleChargePrefab(pool), muzzle.gameObject);
            uint leaseAfterFirstObservation = host.chargeOwners[0].nextId;
            // A duplicate hook observation belongs to this SAME native spawn scope.
            // A later successful SpawnVFX scope is a fresh pool lease even if Unity
            // reuses the same GameObject before the next sample observes it inactive.
            MeduziMuzzleSpawned(SingleChargePrefab(pool), muzzle.gameObject);
            Check(host.sent.Count == 0, "muzzle waits for outer native pose finalization");
            muzzle.transform.position = new Vector3(14, 15, 16);
            muzzle.transform.eulerAngles = new Vector3(0, 0, 135);
            muzzle.HeightOffGround = -2; muzzle.SetSprite(muzzle.Collection, 2);
            Check(MeduziMuzzlePoolFinalizer(null, prior) == null && meduziMuzzleScope == null,
                "muzzle scope restored after native call");
            var captured = Last(host);
            Check(captured != null && captured.Sprites.Length == 1
                && captured.Sprites[0].Kind == BeholsterChargeWire.MeduziMuzzle
                && captured.Sprites[0].X == 14 && captured.Sprites[0].Z == 16
                && captured.Sprites[0].Angle == 135 && captured.Sprites[0].Frame == 2
                && captured.Sprites[0].Height == -2, "muzzle captures finalized native pose and frame");
            Check(pool.live.Count == 0 && pool.Observations == 0 && pool.SpawnCalls == 0
                && SpawnManager.SpawnCalls == 0, "muzzle observation neither retains pools nor spawns effects");
            uint id = captured != null && captured.Sprites.Length == 1 ? captured.Sprites[0].Id : 0;
            Time.unscaledTime += .06f; muzzle.SetSprite(muzzle.Collection, 1);
            host.TickBeholsterCharge(.06f);
            captured = Last(host);
            Check(captured != null && captured.Sprites.Length == 1
                && captured.Sprites[0].Frame == 1 && captured.Sprites[0].Id == id,
                "muzzle native animation sampled with stable identity");
            Check(Last(host) != null && Last(host).Sprites.Length == 1
                && id == leaseAfterFirstObservation, "muzzle duplicate spawn observation deduplicated");
            byte[] packet = host.sent.Count > 0 ? host.sent[host.sent.Count - 1] : null;
            float capturedAt = Time.unscaledTime;
            var client = MeduziPlugin(true);
            Time.unscaledTime = capturedAt;
            client.HandleBeholsterCharge(packet); client.TickBeholsterCharge(.06f);
            Check(client.chargeViews.ContainsKey(0) && client.chargeViews[0].sprites.Count == 1,
                "muzzle actual capture wire replay draws pure view");
            ChargeView view;
            tk2dSprite replica = null;
            if (client.chargeViews.TryGetValue(0, out view)) view.sprites.TryGetValue(id, out replica);
            Check(replica != null && replica.spriteId == 1 && replica.transform.position.x == 14
                && replica.HeightOffGround == -2 && !replica.ignoresTiltworldDepth
                && replica.transform.parent == null, "muzzle native frame pose tilt and independent view");
            Check(replica != null && replica.GetComponent<tk2dSpriteAnimator>() == null
                && replica.GetComponent<AIActor>() == null && replica.GetComponent<BoxCollider>() == null,
                "muzzle replica has no animator combat actor or collider");
            int clientSources = client.chargeOwners.Count;
            client.hosting = true;
            ObserveMuzzle(client.enemyStates[0].actor, MuzzleClone(MeduziMuzzlePool(client.enemyStates[0].actor)));
            Check(client.chargeOwners.Count == clientSources && client.sent.Count == 0, "muzzle client cannot capture");
            client.hosting = false;
            Instance = host; muzzle.gameObject.activeInHierarchy = false;
            Time.unscaledTime += .06f; host.TickBeholsterCharge(.06f);
            Check(Last(host) != null && Last(host).Sprites.Length == 0, "muzzle native disappearance publishes empty set");
            client.HandleBeholsterCharge(host.sent.Count > 0 ? host.sent[host.sent.Count - 1] : null);
            client.TickBeholsterCharge(.06f);
            Check(client.chargeViews.TryGetValue(0, out view) && view.sprites.Count == 0
                && replica != null && replica.gameObject.destroyed, "muzzle end destroys owned sprite");
            muzzle.gameObject.activeInHierarchy = true; ObserveMuzzle(actor, muzzle);
            Check(Last(host) != null && Last(host).Sprites.Length == 1 && Last(host).Sprites[0].Id != id,
                "muzzle pooled reuse after disappearance gets fresh identity");

            // A nested, unrelated VFX call must not inherit Meduzi's observation scope.
            MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
            MeduziMuzzleCapture outer = meduziMuzzleScope, nested;
            VFXPool unrelated = Pool("unrelated");
            MeduziMuzzlePoolPrefix(unrelated, actor.transform, out nested);
            Check(meduziMuzzleScope == null && object.ReferenceEquals(nested, outer), "muzzle nested unrelated scope suspended");
            int sourceCount = host.chargeOwners[0].sources.Count, sentCount = host.sent.Count;
            MeduziMuzzleSpawned(SingleChargePrefab(pool), MuzzleClone(pool).gameObject);
            var nativeError = new InvalidOperationException("native-error");
            Check(object.ReferenceEquals(MeduziMuzzlePoolFinalizer(nativeError, nested), nativeError)
                && object.ReferenceEquals(meduziMuzzleScope, outer)
                && host.chargeOwners[0].sources.Count == sourceCount, "muzzle native exception and outer scope preserved");
            Check(object.ReferenceEquals(MeduziMuzzlePoolFinalizer(nativeError, prior), nativeError)
                && meduziMuzzleScope == null && host.sent.Count == sentCount, "muzzle failed native call does not publish");

            MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
            MeduziMuzzleSpawned(SingleChargePrefab(unrelated), MuzzleClone(unrelated).gameObject);
            MeduziMuzzleSpawned(SingleChargePrefab(pool), SingleChargePrefab(pool));
            MeduziMuzzlePoolFinalizer(null, prior);
            Check(host.chargeOwners[0].sources.Count == sourceCount, "muzzle wrong prefab and uninstantiated asset rejected");
            var invalid = MuzzleClone(pool);
            ChargeComponentExtensions.Children[invalid.gameObject] = new System.Collections.Generic.List<GameObject> {
                MuzzleClone(pool).gameObject };
            MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
            MeduziMuzzleSpawned(SingleChargePrefab(pool), invalid.gameObject);
            MeduziMuzzlePoolFinalizer(null, prior);
            Check(host.chargeOwners[0].sources.Count == sourceCount && host.chargeErrors != 0,
                "muzzle unsupported sprite tree rejected visibly");

            Action[] disable = {
                () => actor.EnemyGuid = "wrong", () => actor.CompanionOwner = new object(),
                () => actor.healthHaver.IsDead = true, () => actor.IsGone = true,
                () => host.ready = false, () => host.hosting = false, () => host.sessionStarted = false,
                () => host.enemyStates[0].floor = 6, () => host.tombstones.Add(0),
                () => actor.bulletBank = null
            };
            for (int n = 0; n < disable.Length; n++)
            {
                actor.EnemyGuid = MeduziMuzzleGuid; actor.CompanionOwner = null;
                actor.healthHaver.IsDead = false; actor.IsGone = false;
                actor.bulletBank = new AIBulletBank { bullet = new AIBulletBank.Entry { MuzzleFlashEffects = pool } };
                host.ready = true; host.hosting = true; host.sessionStarted = true;
                host.enemyStates[0].floor = 7; host.tombstones.Clear();
                disable[n](); MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
                Check(meduziMuzzleScope == null, "muzzle owner admission guard " + n);
                MeduziMuzzlePoolFinalizer(null, prior);
            }
            host = MeduziPlugin(false); actor = host.enemyStates[0].actor; pool = MeduziMuzzlePool(actor);
            for (int n = 0; n < BeholsterChargeWire.MaxSprites; n++) ObserveMuzzle(actor, MuzzleClone(pool));
            Check(Last(host) != null && Last(host).Sprites.Length == BeholsterChargeWire.MaxSprites, "muzzle complete set at capacity");
            ObserveMuzzle(actor, MuzzleClone(pool));
            Check(host.chargeOwners[0].sources.Count == BeholsterChargeWire.MaxSprites && host.chargeErrors != 0,
                "muzzle source capacity bounded and reported");
            for (int n = 1; n < BeholsterChargeWire.MaxOwners; n++) host.chargeOwners[n] = new ChargeOwner();
            host.enemyStates[32] = host.enemyStates[0]; host.enemyStates.Remove(0);
            MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
            Check(meduziMuzzleScope == null && host.chargeOwners.Count == BeholsterChargeWire.MaxOwners,
                "muzzle owner capacity bounded");
            MeduziMuzzlePoolFinalizer(null, prior);
            host.ClearBeholsterCharge();
            host.enemyStates[0] = host.enemyStates[32]; host.enemyStates.Remove(32);
            MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
            Check(meduziMuzzleScope != null, "muzzle world reset permits fresh owner");
            host.ClearBeholsterCharge(); sentCount = host.sent.Count;
            MeduziMuzzlePoolFinalizer(null, prior);
            Check(meduziMuzzleScope == null && host.sent.Count == sentCount && host.chargeOwners.Count == 0,
                "muzzle reset during native spawn cannot republish old owner");
            MeduziMuzzlePoolPrefix(unrelated, actor.transform, out prior);
            Check(meduziMuzzleScope == null && host.chargeOwners.Count == 0,
                "muzzle native pool identity required before owner allocation");
            MeduziMuzzlePoolFinalizer(null, prior);
            MeduziMuzzlePoolPrefix(pool, new GameObject("orphan-shoot-point").transform, out prior);
            Check(meduziMuzzleScope == null && host.chargeOwners.Count == 0, "muzzle orphan attachment cannot invent owner");
            MeduziMuzzlePoolFinalizer(null, prior);
            pool.effects = new[] { pool.effects[0], pool.effects[0] };
            MeduziMuzzlePoolPrefix(pool, actor.transform, out prior);
            Check(meduziMuzzleScope == null && host.chargeOwners.Count == 0,
                "muzzle ambiguous authored pool rejected");
            MeduziMuzzlePoolFinalizer(null, prior);
            pool.effects = new[] { pool.effects[0] };
            ObserveMuzzle(actor, MuzzleClone(pool));
            ChargeOwner oldOwner = host.chargeOwners[0];
            AIActor replacement = new GameObject("replacement-meduzi").AddComponent<AIActor>();
            replacement.EnemyGuid = MeduziMuzzleGuid; replacement.bulletBank = actor.bulletBank;
            host.enemyStates[0].actor = replacement;
            ObserveMuzzle(replacement, MuzzleClone(pool));
            Check(!object.ReferenceEquals(host.chargeOwners[0], oldOwner)
                && host.chargeOwners[0].actor == replacement
                && Last(host) != null && Last(host).Sprites.Length == 1, "muzzle replacement actor does not inherit stale sources");
            host.ClearBeholsterCharge();
            client.ClearBeholsterCharge();
        }
    }
}
