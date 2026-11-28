using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        private bool destroyed;

        public static void Destroy(Object obj)
        {
            if (!object.ReferenceEquals(obj, null)) obj.destroyed = true;
        }

        public static bool operator ==(Object a, Object b)
        {
            bool aNull = object.ReferenceEquals(a, null) || a.destroyed;
            bool bNull = object.ReferenceEquals(b, null) || b.destroyed;
            if (aNull && bNull) return true;
            if (aNull || bNull) return false;
            return object.ReferenceEquals(a, b);
        }

        public static bool operator !=(Object a, Object b)
        {
            return !(a == b);
        }

        public override bool Equals(object other)
        {
            Object obj = other as Object;
            if (object.ReferenceEquals(obj, null) && !object.ReferenceEquals(other, null)) return false;
            return this == obj;
        }

        public override int GetHashCode()
        {
            return base.GetHashCode();
        }
    }

    public class GameObject : Object
    {
        public GameObject(string objectName)
        {
            name = objectName;
        }
    }

    public class Material : Object
    {
        public Material(string objectName)
        {
            name = objectName;
        }
    }
}

public static class ResourceCache
{
    public static readonly Dictionary<string, UnityEngine.Object> Assets
        = new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal);
    public static readonly List<string> AcquireLog = new List<string>();

    public static UnityEngine.Object Acquire(string path)
    {
        AcquireLog.Add(path);
        UnityEngine.Object found;
        return Assets.TryGetValue(path, out found) ? found : null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static GameObject TestResolveTransmogrifyVfxPrefab(string vfxName)
        {
            return ResolveTransmogrifyVfxPrefab(vfxName);
        }
    }
}

internal static class CompatVisualAssetsTests
{
    private static int checks;
    private static int failures;

    private static void Check(bool pass, string name)
    {
        ++checks;
        if (!pass)
        {
            ++failures;
            Console.WriteLine("FAIL " + name);
        }
    }

    private static void RejectField(CompatVisualAssetRegistry reg, byte[] bytes, int offset, int length, string name)
    {
        UnityEngine.Object asset;
        Check(!reg.TryResolveField(bytes, offset, length, out asset) && asset == null, name);
    }

    private static void RejectConsumerToken(string token, string name)
    {
        int before = ResourceCache.AcquireLog.Count;
        GameObject resolved = EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab(token);
        Check(resolved == null && ResourceCache.AcquireLog.Count == before, name);
    }

    private static int Main()
    {
        // Seed ResourceCache with vanilla VFX and honeypot paths to catch baseline direct-path loads.
        GameObject vanillaPoof = new GameObject("VFX_Item_Spawn_Poof");
        GameObject honeypotCorpse = new GameObject("PlayerCorpse");
        GameObject honeypotTraversal = new GameObject("TraversalTarget");
        GameObject honeypotType = new GameObject("TypeTarget");
        ResourceCache.Assets["Global VFX/VFX_Item_Spawn_Poof"] = vanillaPoof;
        ResourceCache.Assets["Global Prefabs/PlayerCorpse"] = honeypotCorpse;
        ResourceCache.Assets["../Global Prefabs/PlayerCorpse"] = honeypotTraversal;
        ResourceCache.Assets["UnityEngine.GameObject, UnityEngine"] = honeypotType;

        // 1. Positive controls: normalization, registration, idempotency, resolution, reverse lookup, digest.
        string norm;
        const string mixedKey = "MyMod.Visuals:Poof_VFX-1";
        const string canonicalKey = "mymod.visuals:poof_vfx-1";
        Check(CompatApi.TryNormalizeVisualAssetKey(mixedKey, out norm) && norm == canonicalKey,
            "normalize-mixed-case");
        string normSame;
        Check(CompatApi.TryNormalizeVisualAssetKey(canonicalKey, out normSame)
            && object.ReferenceEquals(normSame, canonicalKey),
            "normalize-canonical-zero-alloc-same-ref");

        GameObject customPoof = new GameObject("CustomModPoofPrefab");
        Material customMat = new Material("CustomGlowMat");
        Check(CompatApi.RegisterVisualAsset(mixedKey, customPoof), "register-custom-poof");
        Check(CompatApi.RegisterVisualAsset(mixedKey, customPoof), "register-idempotent-same-case");
        Check(CompatApi.RegisterVisualAsset(canonicalKey, customPoof), "register-idempotent-normalized");
        Check(CompatApi.RegisterVisualAsset("mymod.visuals:glow_mat", customMat), "register-second-asset-material");

        UnityEngine.Object resolvedObj;
        GameObject resolvedGo;
        Material resolvedMat;
        Check(CompatApi.TryResolveVisualAsset(canonicalKey, out resolvedObj)
            && object.ReferenceEquals(resolvedObj, customPoof), "resolve-untyped-canonical");
        Check(CompatApi.TryResolveVisualAsset(mixedKey, out resolvedObj)
            && object.ReferenceEquals(resolvedObj, customPoof), "resolve-untyped-mixed-case");
        Check(CompatApi.TryResolveVisualAsset<GameObject>(canonicalKey, out resolvedGo)
            && object.ReferenceEquals(resolvedGo, customPoof), "resolve-typed-gameobject");
        Check(!CompatApi.TryResolveVisualAsset<Material>(canonicalKey, out resolvedMat)
            && resolvedMat == null, "resolve-wrong-type-rejected");
        Check(CompatApi.TryResolveVisualAsset<Material>("mymod.visuals:glow_mat", out resolvedMat)
            && object.ReferenceEquals(resolvedMat, customMat), "resolve-typed-material");

        string reverseKey;
        Check(CompatApi.TryGetVisualAssetKey(customPoof, out reverseKey) && reverseKey == canonicalKey,
            "reverse-lookup-key");

        ulong digest;
        Check(CompatApi.TryGetVisualAssetDigest(mixedKey, out digest) && digest != 0UL, "digest-from-registered-key");
        Check(CompatApi.TryResolveVisualAssetDigest(digest, out resolvedObj)
            && object.ReferenceEquals(resolvedObj, customPoof), "resolve-by-digest-untyped");
        Check(CompatApi.TryResolveVisualAssetDigest<GameObject>(digest, out resolvedGo)
            && object.ReferenceEquals(resolvedGo, customPoof), "resolve-by-digest-typed");
        Check(!CompatApi.TryResolveVisualAssetDigest<Material>(digest, out resolvedMat)
            && resolvedMat == null, "resolve-by-digest-wrong-type");
        ulong missingDigest;
        Check(!CompatApi.TryGetVisualAssetDigest("mymod.visuals:not_registered", out missingDigest)
            && missingDigest == 0UL, "digest-rejects-unregistered");
        Check(!CompatApi.TryResolveVisualAssetDigest(digest ^ 1UL, out resolvedObj)
            && resolvedObj == null, "resolve-unknown-digest-rejected");

        // Field resolution via counted ASCII bytes.
        byte[] wireField = Encoding.ASCII.GetBytes("!" + canonicalKey + "!");
        Check(CompatApi.VisualAssets.TryResolveField(wireField, 1, canonicalKey.Length, out resolvedObj)
            && object.ReferenceEquals(resolvedObj, customPoof), "resolve-ascii-field");

        // Exact length boundary (128 accepted, 129 rejected).
        GameObject maxLenAsset = new GameObject("MaxLenVfx");
        GameObject overLenAsset = new GameObject("OverLenVfx");
        string maxLenKey = "a:" + new string('z', CompatVisualAssetRegistry.MaxKeyBytes - 2);
        Check(CompatApi.RegisterVisualAsset(maxLenKey, maxLenAsset), "register-max-length-128");
        Check(!CompatApi.RegisterVisualAsset(maxLenKey + "z", overLenAsset), "reject-over-length-129");
        Check(CompatApi.TryResolveVisualAsset<GameObject>(maxLenKey, out resolvedGo)
            && object.ReferenceEquals(resolvedGo, maxLenAsset), "resolve-max-length-128");

        // The registry permits 128 bytes; the existing transform packet permits 96. A cosmetic
        // reference must not cancel the enemy swap, nor resolve to a similarly named other asset.
        string longToken = EtgMultiplayerPlugin.TestTransmogrifyWireToken(maxLenAsset);
        byte[] transformed;
        var tracker = new EnemyTransmogrifyTracker();
        bool built = tracker.TryBuildHostPacket(7, 9, "known-enemy", "Chicken", 3f, 4f,
            longToken, WireProtocol.Revision, out transformed);
        EnemyTransmogrifyFrame longFrame = null;
        Check(built && EnemyTransmogrifyWire.TryRead(transformed, WireProtocol.Revision, out longFrame)
            && longFrame.EntityId == 7 && longFrame.NewEntityId == 9 && longFrame.HasVfx,
            "long-registered-key-still-delivers-enemy-swap");
        Check(longFrame != null && object.ReferenceEquals(maxLenAsset,
            EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab(longFrame.VfxName)),
            "long-registered-key-restores-correct-effect");
        string pending = EtgMultiplayerPlugin.TestTransmogrifyWireToken(new GameObject(new string('v', 130)));
        EnemyTransmogrifyFrame optional = null;
        Check(tracker.TryBuildHostPacket(9, 13, "next-enemy", "Chicken", 3f, 4f,
            pending, WireProtocol.Revision, out transformed) && EnemyTransmogrifyWire.TryRead(transformed,
            WireProtocol.Revision, out optional) && !optional.HasVfx && optional.NewEntityId == 13,
            "unrepresentable-unregistered-effect-keeps-enemy-swap");

        // 2. Real consumer (EnemyTransmogrify) positive controls: host token + wire round-trip + client resolve.
        string hostToken = EtgMultiplayerPlugin.TestTransmogrifyWireToken(customPoof);
        Check(hostToken == canonicalKey, "consumer-host-emits-registered-stable-key");
        byte[] packet = EnemyTransmogrifyWire.Build(10, 101, true, "76bc43539fc24648bff4568c75c686d1",
            12.5f, 8.25f, hostToken, true, 1u, WireProtocol.Revision);
        EnemyTransmogrifyFrame frame = null;
        Check(packet != null && EnemyTransmogrifyWire.TryRead(packet, WireProtocol.Revision, out frame)
            && frame.HasVfx && frame.VfxName == canonicalKey,
            "consumer-wire-roundtrip-stable-key");

        int acquireBeforeCustom = ResourceCache.AcquireLog.Count;
        GameObject clientCustom = EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab(
            frame != null ? frame.VfxName : canonicalKey);
        Check(object.ReferenceEquals(clientCustom, customPoof)
            && ResourceCache.AcquireLog.Count == acquireBeforeCustom,
            "consumer-client-resolves-registered-asset-without-resource-cache");

        GameObject clientMixed = EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab(mixedKey);
        Check(object.ReferenceEquals(clientMixed, customPoof)
            && ResourceCache.AcquireLog.Count == acquireBeforeCustom,
            "consumer-client-resolves-mixed-case-key-without-resource-cache");

        // Unregistered vanilla flat VFX still falls back safely to Global VFX/<name>.
        string vanillaToken = EtgMultiplayerPlugin.TestTransmogrifyWireToken(vanillaPoof);
        Check(vanillaToken == "VFX_Item_Spawn_Poof", "consumer-host-vanilla-fallback-name");
        int acquireBeforeVanilla = ResourceCache.AcquireLog.Count;
        GameObject clientVanilla = EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab(vanillaToken);
        Check(object.ReferenceEquals(clientVanilla, vanillaPoof)
            && ResourceCache.AcquireLog.Count == acquireBeforeVanilla + 1
            && ResourceCache.AcquireLog[acquireBeforeVanilla] == "Global VFX/VFX_Item_Spawn_Poof",
            "consumer-client-vanilla-fallback-global-vfx");

        Check(EtgMultiplayerPlugin.TestTransmogrifyWireToken(null) == null, "consumer-host-null-vfx");
        Check(EtgMultiplayerPlugin.TestTransmogrifyWireToken(new GameObject(canonicalKey)) == null,
            "unregistered-name-cannot-claim-registered-key");
        Check(EtgMultiplayerPlugin.TestTransmogrifyWireToken(new GameObject(vanillaPoof.name)) == null,
            "unregistered-lookalike-cannot-claim-stock-poof");
        ResourceCache.Assets["Global VFX/Confetti_Blue_001"] = new GameObject("Confetti_Blue_001");
        RejectConsumerToken("Confetti_Blue_001", "unregistered-flat-name-cannot-select-other-stock-prefab");
        RejectConsumerToken(null, "consumer-client-null-vfx");
        RejectConsumerToken("", "consumer-client-empty-vfx");

        // 3. Negative controls: invalid keys, path traversal, type injection, null/destroyed objects, conflicts.
        GameObject scratch = new GameObject("Scratch");
        string[] badKeys = new string[]
        {
            null, "", "a", "a:", ":b", "a:b:c", "a:b c",
            "a:b/c", "a:b\\c", "a/b:c", "a\\b:c",
            "a:..b", "a:b..", "a:b..c", "..:b", ".a:b", "a.:b", "a:.b", "a:b.",
            "a:b\0", "x:\u00e9", "x:?", "x:*",
            "Global VFX/VFX_Item_Spawn_Poof",
            "../Global Prefabs/PlayerCorpse",
            "C:\\Windows\\System32\\cmd.exe",
            "UnityEngine.GameObject, UnityEngine",
            "System.Diagnostics.Process, System",
            "mod:System.Object, mscorlib",
            "mod:Outer+Inner"
        };
        for (int i = 0; i < badKeys.Length; ++i)
        {
            string bad = badKeys[i];
            string badNorm;
            Check(!CompatApi.TryNormalizeVisualAssetKey(bad, out badNorm) && badNorm == null,
                "reject-normalize-bad-key-" + i);
            Check(!CompatApi.RegisterVisualAsset(bad, scratch), "reject-register-bad-key-" + i);
        }

        Check(!CompatApi.RegisterVisualAsset("mymod:null_obj", null), "reject-null-object");
        GameObject alreadyDestroyed = new GameObject("AlreadyDestroyed");
        UnityEngine.Object.Destroy(alreadyDestroyed);
        Check(!CompatApi.RegisterVisualAsset("mymod:destroyed_obj", alreadyDestroyed),
            "reject-already-destroyed-object");

        // Conflict overwrite & alias rebinding rejected.
        GameObject conflictingPoof = new GameObject("ConflictingPoof");
        Check(!CompatApi.RegisterVisualAsset(canonicalKey, conflictingPoof), "reject-conflict-overwrite-same-case");
        Check(!CompatApi.RegisterVisualAsset(mixedKey, conflictingPoof), "reject-conflict-overwrite-mixed-case");
        Check(!CompatApi.RegisterVisualAsset("mymod.visuals:alias_poof", customPoof), "reject-alias-rebinding");
        Check(CompatApi.TryResolveVisualAsset<GameObject>(canonicalKey, out resolvedGo)
            && object.ReferenceEquals(resolvedGo, customPoof), "conflict-preserves-original-binding");
        Check(!CompatApi.TryResolveVisualAsset<GameObject>("mymod.visuals:alias_poof", out resolvedGo)
            && resolvedGo == null, "alias-not-inserted");

        // Post-registration destruction: destroyed Unity object must stop resolving everywhere.
        GameObject ephemeral = new GameObject("EphemeralVfx");
        const string ephemeralKey = "mymod.visuals:ephemeral_poof";
        Check(CompatApi.RegisterVisualAsset(ephemeralKey, ephemeral), "register-ephemeral");
        ulong ephemeralDigest;
        Check(CompatApi.TryGetVisualAssetDigest(ephemeralKey, out ephemeralDigest) && ephemeralDigest != 0UL,
            "ephemeral-digest-live");
        UnityEngine.Object.Destroy(ephemeral);
        Check(!CompatApi.TryResolveVisualAsset(ephemeralKey, out resolvedObj) && resolvedObj == null,
            "destroyed-asset-reject-resolve");
        Check(!CompatApi.TryResolveVisualAssetDigest(ephemeralDigest, out resolvedObj) && resolvedObj == null,
            "destroyed-asset-reject-digest-resolve");
        Check(!CompatApi.TryGetVisualAssetKey(ephemeral, out reverseKey) && reverseKey == null,
            "destroyed-asset-reject-reverse-key");
        ulong deadDigest;
        Check(!CompatApi.TryGetVisualAssetDigest(ephemeralKey, out deadDigest) && deadDigest == 0UL,
            "destroyed-asset-reject-digest-query");
        RejectConsumerToken(ephemeralKey, "consumer-rejects-destroyed-registered-asset");
        Check(!CompatApi.RegisterVisualAsset(ephemeralKey, new GameObject("Replacement")),
            "destroyed-key-rejects-conflict-rebinding");

        // Consumer negative controls: unregistered keys, remote paths, traversal, C# type names.
        RejectConsumerToken("mymod.visuals:unregistered_vfx", "consumer-rejects-unregistered-namespaced-key");
        RejectConsumerToken("#ZZZZZZZZZZZZZZZZ", "consumer-rejects-malformed-long-key-token");
        RejectConsumerToken("#0000000000000000", "consumer-rejects-missing-long-key-digest");
        ulong materialDigest;
        bool materialRegistered = CompatApi.TryGetVisualAssetDigest("mymod.visuals:glow_mat", out materialDigest);
        Check(materialRegistered, "registered-material-has-digest");
        RejectConsumerToken("#" + materialDigest.ToString("X16"), "consumer-rejects-wrong-type-long-key-digest");
        RejectConsumerToken("Global Prefabs/PlayerCorpse", "consumer-rejects-remote-resource-path");
        RejectConsumerToken("../Global Prefabs/PlayerCorpse", "consumer-rejects-path-traversal");
        RejectConsumerToken("Global VFX/VFX_Item_Spawn_Poof", "consumer-rejects-prefixed-resource-path");
        RejectConsumerToken("C:\\Windows\\System32\\cmd.exe", "consumer-rejects-windows-path");
        RejectConsumerToken("UnityEngine.GameObject, UnityEngine", "consumer-rejects-type-name-injection");
        RejectConsumerToken("EtgMultiplayer.EtgMultiplayerPlugin+ClientTransmogrifyView",
            "consumer-rejects-nested-type-injection");

        // Field boundary negative controls.
        RejectField(CompatApi.VisualAssets, null, 0, 3, "field-null");
        RejectField(CompatApi.VisualAssets, wireField, -1, 3, "field-neg-offset");
        RejectField(CompatApi.VisualAssets, wireField, 1, -1, "field-neg-length");
        RejectField(CompatApi.VisualAssets, wireField, 3, canonicalKey.Length, "field-truncated");
        RejectField(CompatApi.VisualAssets, wireField, int.MaxValue, 3, "field-offset-overflow");
        RejectField(CompatApi.VisualAssets, wireField, 1, int.MaxValue, "field-length-overflow");
        RejectField(CompatApi.VisualAssets, wireField, 0, 2, "field-too-short");
        RejectField(CompatApi.VisualAssets, new byte[129], 0, 129, "field-too-long");
        RejectField(CompatApi.VisualAssets, Encoding.ASCII.GetBytes("x:unknown"), 0, 9, "field-unknown");
        byte[] nonAscii = Encoding.ASCII.GetBytes(canonicalKey);
        nonAscii[4] = 255;
        RejectField(CompatApi.VisualAssets, nonAscii, 0, nonAscii.Length, "field-non-ascii");

        // 4. Hot-path zero-allocation check (when CLR supports GetAllocatedBytesForCurrentThread).
        MethodInfo allocMethod = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        if (allocMethod != null)
        {
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), allocMethod);
            // Warm up all hot paths before measuring.
            for (int i = 0; i < 16; ++i)
            {
                CompatApi.TryResolveVisualAsset<GameObject>(canonicalKey, out resolvedGo);
                CompatApi.TryGetVisualAssetKey(customPoof, out reverseKey);
                CompatApi.TryResolveVisualAssetDigest<GameObject>(digest, out resolvedGo);
                EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab(canonicalKey);
                EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab("../Global Prefabs/PlayerCorpse");
            }
            long beforeAlloc = allocated();
            for (int i = 0; i < 1024; ++i)
            {
                CompatApi.TryResolveVisualAsset<GameObject>(canonicalKey, out resolvedGo);
                CompatApi.TryGetVisualAssetKey(customPoof, out reverseKey);
                CompatApi.TryResolveVisualAssetDigest<GameObject>(digest, out resolvedGo);
                EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab(canonicalKey);
                EtgMultiplayerPlugin.TestResolveTransmogrifyVfxPrefab("../Global Prefabs/PlayerCorpse");
            }
            long deltaAlloc = allocated() - beforeAlloc;
            Console.WriteLine("hotpath_alloc_bytes=" + deltaAlloc);
            Check(deltaAlloc == 0L, "hotpath-zero-gc-allocations");
        }

        Check(CompatApi.RegisterVisualAsset("test:also-stock", vanillaPoof), "allow-local-alias-for-stock-object");
        Check(EtgMultiplayerPlugin.TestTransmogrifyWireToken(vanillaPoof) == "VFX_Item_Spawn_Poof",
            "stock-consumer-does-not-require-peers-to-register-local-alias");
        Console.WriteLine("COMPAT-VISUAL-ASSETS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
