using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value)
        {
            value.destroyed = true;
            GameObject go = value as GameObject;
            if (!ReferenceEquals(go, null) && !ReferenceEquals(go.gun, null)) go.gun.destroyed = true;
        }
        public static bool operator ==(Object a, Object b)
        {
            bool an = ReferenceEquals(a, null) || a.destroyed;
            bool bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object obj) { return ReferenceEquals(this, obj); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
    }
    public class GameObject : Object
    {
        public Gun gun;
        public readonly Dictionary<Type, object> components = new Dictionary<Type, object>();
        public T GetComponent<T>() { object value; return components.TryGetValue(typeof(T), out value) ? (T)value : default(T); }
    }
    public partial class Component : Object
    {
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() { return gameObject.GetComponent<T>(); }
    }
    public class Transform
    {
        public Vector3 position;
        public Transform parent;
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() { return gameObject.GetComponent<T>(); }
    }
    public partial struct Vector3 { public float x, y; public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); } }
    public partial struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public static class Random { public static float value = 1; }
    public static class Debug { public static void Log(string s) { } public static void LogError(string s) { } }
}
public class PickupObject : UnityEngine.Object
{
    public enum ItemQuality { D, C, B, A, S }
    public int PickupObjectId;
    public ItemQuality quality;
    public GameObject gameObject;
}
public class Gun : PickupObject
{
    public bool InfiniteAmmo, dropAllowed = true;
    public int ammo = 100;
    public Action eligibility;
    public string gunName = "fixture";
    public Gun(int id) { PickupObjectId = id; gameObject = new GameObject { gun = this }; }
    public bool CanActuallyBeDropped(PlayerController player) { if (eligibility != null) eligibility(); return dropAllowed; }
    public object GetSprite() { return this; }
    public void OnEnable() { }
}
public class Stats
{
    public Action callback;
    public void RecalculateStats(PlayerController p) { if (callback != null) callback(); }
}
public class PlayerController : UnityEngine.Object
{
    public object healthHaver = new object();
    public GunInventory inventory = new GunInventory();
    public Stats stats = new Stats();
    public Vector3 CenterPosition;
    public Gun CurrentGun { get { return inventory.CurrentGun; } }
    public PlayerController() { inventory.m_owner = this; }
}
public class Overrides { public void ClearOverrides() { } }
public partial class GunInventory
{
    public List<Gun> m_guns = new List<Gun>();
    public List<int> m_perGunDrainData = new List<int>();
    public Dictionary<Gun, int> m_gunStowedTime = new Dictionary<Gun, int>();
    public Gun m_currentGun, m_currentSecondaryGun;
    public Overrides m_dualWielding = new Overrides();
    public object m_owner;
    public bool DualWielding;
    public Action changing;
    public Gun CurrentGun { get { return m_currentGun; } }
    public Gun CurrentSecondaryGun { get { return m_currentSecondaryGun; } }
    public List<Gun> AllGuns { get { return m_guns; } }
    public void Add(Gun g) { m_guns.Add(g); m_perGunDrainData.Add(g.PickupObjectId); m_gunStowedTime[g] = 0; }
    public void ChangeGun(int delta, bool newGun = true, bool overrideGunLock = false)
    {
        if (changing != null) changing();
        if (m_guns.Count > 1) m_currentGun = m_guns[(m_guns.IndexOf(m_currentGun) + m_guns.Count - 1) % m_guns.Count];
    }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public object Dungeon = new object();
    public bool IsLoadingLevel;
}
public class PickupObjectDatabase
{
    public static PickupObjectDatabase Instance = new PickupObjectDatabase();
    public PickupObject InternalGetById(int id) { return new Gun(id); }
}
public enum TrackedStats { GUNBERS_EVIL_MUNCHED, GUNBERS_MUNCHED }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public int evil;
    public void RegisterStatChange(TrackedStats s, float n) { evil += (int)n; }
#if NPC_CYCLES
    public void SetFlag(GungeonFlags flag, bool value) { }
#endif
}
public partial class GunberMuncherController : Component
{
    public bool IsProcessing, ShouldGiveReward;
    public int RequiredNumberOfGuns = 2, m_gunsTossed;
    public Gun m_first, m_second;
    public Action tossing;
#if !NPC_CYCLES
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator DoReward(PlayerController p) { yield return p; }
#endif
    public void TossObjectIntoPot(PlayerController p, object sprite, Vector3 pos)
    {
        IsProcessing = true;
        if (tossing != null) tossing();
    }
}
public static partial class LootEngine
{
    public static T GetItemOfTypeAndQuality<T>(PickupObject.ItemQuality q, object table) where T : PickupObject
    { return new Gun(999) as T; }
}
public partial class WitchCauldronController : Component
{
    public bool IsGunInPot;
    public float baseChanceOfImprovingItem;
    public object lootTableToUse;
    public Action tossing;
    public int rewards;
    public void TossObjectIntoPot(object sprite, Vector3 pos) { if (tossing != null) tossing(); }
    public IEnumerator lastReward;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public IEnumerator DelayedItemSpawn(GameObject item, float delay) { yield return delay; }
    public void StartCoroutine(IEnumerator e) { rewards++; lastReward = e; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
#if NPC_CONTRIBUTIONS
        private sealed class NpcGunslingTask { }
        private static void WriteNpcGunslingTasks(System.IO.BinaryWriter writer, List<NpcGunslingTask> tasks)
        {
            if (tasks.Count != 0) throw new NotSupportedException("Gunsling tasks are outside the gun-payment fixture.");
            writer.Write(0x47534b31); writer.Write(0);
        }
        private static List<NpcGunslingTask> ReadNpcGunslingTasks(System.IO.BinaryReader reader, RecoveryInventory inventory)
        {
            if (reader.BaseStream.Position == reader.BaseStream.Length) return new List<NpcGunslingTask>();
            if (reader.ReadInt32() != 0x47534b31) throw new System.IO.InvalidDataException("Unexpected Gunsling section.");
            if (reader.ReadInt32() != 0) throw new NotSupportedException("Gunsling tasks are outside the gun-payment fixture.");
            return new List<NpcGunslingTask>();
        }
        private sealed class NpcShopPersonal { }
        private sealed class NpcShopRecovery { }
        private static void WriteNpcShopPersonal(System.IO.BinaryWriter writer, NpcShopPersonal saved)
        {
            if (saved != null) throw new NotSupportedException("No personal shop state in gun-payment fixture");
            writer.Write(false);
        }
        private static NpcShopPersonal ReadNpcShopPersonal(System.IO.BinaryReader reader)
        {
            if (reader.ReadByte() != 0) throw new NotSupportedException("No personal shop state in gun-payment fixture");
            return null;
        }
        private static void WriteNpcShopRecovery(System.IO.BinaryWriter writer, NpcShopRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("No shop state in gun-payment fixture");
            writer.Write(false);
        }
        private static NpcShopRecovery ReadNpcShopRecovery(System.IO.BinaryReader reader)
        {
            if (reader.ReadByte() != 0) throw new NotSupportedException("No shop state in gun-payment fixture");
            return null;
        }
        private sealed class NpcJailRecovery { }
        private static void WriteNpcJailRecovery(System.IO.BinaryWriter writer, NpcJailRecovery saved)
        {
            if (saved != null) throw new NotSupportedException("No jail state in gun-payment fixture");
            writer.Write(false);
        }
        private static NpcJailRecovery ReadNpcJailRecovery(System.IO.BinaryReader reader)
        {
            if (reader.ReadByte() != 0) throw new NotSupportedException("No jail state in gun-payment fixture");
            return null;
        }
#endif
        private sealed class NpcOxProgress { }
        private static class NpcOxSourceWire
        {
            public static bool Valid(NpcOxProgress progress) { throw new NotSupportedException("Ox source state is outside this fixture"); }
        }
        private static void WriteNpcOxProgress(BinaryWriter writer, NpcOxProgress progress)
        { if (progress != null) throw new NotSupportedException("Ox source state is outside this fixture"); }
        private static NpcOxProgress ReadNpcOxProgress(BinaryReader reader) { return null; }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true, blocked;
        private uint sessionEpoch = 9;
        private int myFloor = 2, hostFloorCounter = 2, errors;
        private PlayerController primary;
        private bool CanUseLocalNpc(PlayerController p) { return sessionStarted && !blocked && p == primary; }
        private void ReportNpcInteractionError(Exception e) { errors++; }
        private static int checks, failures;
        private static bool skipRemoval;
        public static bool SkipRemoval() { return !skipRemoval; }
        private static void Check(bool ok, string name)
        { checks++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; }
        private static Exception Invoke(Action a)
        { try { a(); return null; } catch (Exception e) { return e; } }
        private static PlayerController Player(params Gun[] guns)
        {
            PlayerController p = new PlayerController();
            foreach (Gun g in guns) p.inventory.Add(g);
            p.inventory.m_currentGun = guns.Length == 0 ? null : guns[guns.Length - 1];
            Instance.primary = p;
            GameManager.Instance.PrimaryPlayer = p;
            return p;
        }
        private static void Fresh()
        {
            Instance = new EtgMultiplayerPlugin { npcGunPaymentReady = true };
            GameManager.Instance.Dungeon = new object();
            skipRemoval = false;
            // Cases assert unwind before resetting the fixture's thread state.
            npcGunPayment = null;
#if NPC_CYCLES
            Instance.npcMuncherCyclesReady = true;
            LootEngine.failure = null; LootEngine.spawned = 0; LootEngine.spawning = null;
#endif
#if NPC_ACTIONS
            Instance.npcGunActionsReady = true;
            npcGunActionCall = null;
#endif
#if NPC_CONTRIBUTIONS
            Instance.InitializeContributionFixture();
#endif
        }
        private static Gun Last(PlayerController p) { return p.CurrentGun; }
        public static int Main()
        {
            Instance = new EtgMultiplayerPlugin();
            Harmony h = new Harmony("etgm.tests.npc-gun-payment");
            try
            {
                Instance.InstallNpcGunPaymentHooks(h);
#if NPC_CONTRIBUTIONS
                Instance.InstallNpcContributionHooks(h);
#endif
                Check(Instance.npcGunPaymentReady, "real Harmony installation");
                h.Patch(AccessTools.Method(typeof(GunInventory), "RemoveGunFromInventory"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "SkipRemoval"));
                Fresh();
                PlayerController p = Player(new Gun(3), new Gun(3));
                Gun chosen = Last(p), spare = p.inventory.AllGuns[0];
                GunberMuncherController m = new GunberMuncherController();
                Exception e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && !p.inventory.AllGuns.Contains(chosen) && p.inventory.AllGuns.Contains(spare)
                    && chosen.destroyed && !spare.destroyed, "Muncher debits exact duplicate-id instance");
                Check(p.inventory.m_perGunDrainData.Count == 1 && !p.inventory.m_gunStowedTime.ContainsKey(chosen),
                    "native parallel inventory bookkeeping retained");
                Check(npcGunPayment == null, "successful scope unwinds");

                Fresh(); p = Player(new Gun(4), new Gun(4)); chosen = Last(p); spare = p.inventory.AllGuns[0];
                WitchCauldronController w = new WitchCauldronController();
                bool result = false;
                e = Invoke(delegate { result = w.TossPlayerEquippedGun(p); });
                Check(e == null && result && w.rewards == 1 && chosen.destroyed
                    && !spare.destroyed && p.inventory.AllGuns.Count == 1
                    && ReferenceEquals(p.inventory.AllGuns[0], spare), "Witch exact instance and native result");
                Check(npcGunPayment == null, "Witch scope unwinds");
                result = w.TossPlayerEquippedGun(p);
                Check(!result && p.inventory.AllGuns.Count == 1 && w.rewards == 1, "Witch in-flight repeat refused");

                Fresh(); p = Player(new Gun(5), new Gun(6)); chosen = Last(p); spare = p.inventory.AllGuns[0];
                m = new GunberMuncherController { tossing = delegate { p.inventory.m_currentGun = spare; } };
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && chosen.destroyed && !spare.destroyed && p.inventory.AllGuns.Contains(spare),
                    "animation callback changes current gun without changing contribution");

                Fresh(); p = Player(new Gun(7), new Gun(8)); chosen = Last(p);
                GunberMuncherController nested = new GunberMuncherController();
                m = new GunberMuncherController { tossing = delegate { nested.TossPlayerEquippedGun(p); } };
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && nested.m_first == null && chosen.destroyed && p.inventory.AllGuns.Count == 1,
                    "nested service rejected before slot metadata");

                Fresh(); p = Player(new Gun(9), new Gun(10)); chosen = Last(p);
                nested = new GunberMuncherController();
                chosen.eligibility = delegate { chosen.eligibility = null; nested.TossPlayerEquippedGun(p); };
                m = new GunberMuncherController();
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && nested.m_first == null && p.inventory.AllGuns.Count == 1,
                    "eligibility callback cannot enter a second payment");

                Fresh(); p = Player(new Gun(11), new Gun(12)); chosen = Last(p);
                m = new GunberMuncherController();
                p.inventory.changing = delegate { p.inventory.DestroyCurrentGun(); };
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e is InvalidOperationException && !chosen.destroyed && p.inventory.AllGuns.Count == 2,
                    "nested inventory destruction aborted before stale index removal");
                Check(Instance.npcUncertainGunPayments.Contains(m) && npcGunPayment == null,
                    "nested removal quarantines and unwinds");
                p.inventory.changing = null; m.IsProcessing = false;
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && p.inventory.AllGuns.Count == 2, "uncertain payment cannot retry");

                Fresh(); p = Player(new Gun(13), new Gun(14)); chosen = Last(p);
                Exception fault = new Exception("post-debit-fault");
                p.stats.callback = delegate { throw fault; };
                m = new GunberMuncherController();
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(ReferenceEquals(e, fault) && !p.inventory.AllGuns.Contains(chosen)
                    && Instance.npcUncertainGunPayments.Contains(m), "post-debit native exception preserved without refund");
                Check(npcGunPayment == null, "exceptional scope unwinds");

                Fresh(); p = Player(new Gun(16), new Gun(17)); chosen = Last(p);
                fault = new Exception("witch-post-debit-fault");
                p.stats.callback = delegate { throw fault; };
                w = new WitchCauldronController();
                e = Invoke(delegate { w.TossPlayerEquippedGun(p); });
                Check(ReferenceEquals(e, fault) && w.rewards == 0 && !p.inventory.AllGuns.Contains(chosen)
                    && Instance.npcUncertainGunPayments.Contains(w), "Witch debit exception cannot schedule a reward or retry");

                Fresh(); p = Player(new Gun(18));
                Gun foreign = new Gun(19);
                GunInventory foreignInventory = new GunInventory();
                foreignInventory.Add(foreign);
                m = new GunberMuncherController { tossing = delegate { foreignInventory.RemoveGunFromInventory(foreign); } };
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && foreignInventory.AllGuns.Count == 0 && p.inventory.AllGuns.Count == 0,
                    "unrelated inventory retains native removal during contribution");

                Fresh(); p = Player(new Gun(40), new Gun(41));
                m = new GunberMuncherController();
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                m.IsProcessing = false;
                Exception second = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && second == null && p.inventory.AllGuns.Count == 0
                    && m.m_first != null && m.m_second != null, "two sequential native contributions remain usable");

                Fresh(); p = Player(new Gun(42));
                chosen = Last(p);
                chosen.eligibility = delegate { Instance.sessionEpoch++; };
                m = new GunberMuncherController();
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && m.m_first == null && !chosen.destroyed && npcGunPayment == null,
                    "admission callback epoch drift refuses before metadata");

                Fresh(); p = Player(new Gun(15)); chosen = Last(p); m = new GunberMuncherController();
                skipRemoval = true;
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e is InvalidOperationException && !chosen.destroyed && p.inventory.AllGuns.Contains(chosen),
                    "foreign Harmony removal suppression never destroys owned gun");
                Check(Instance.npcUncertainGunPayments.Contains(m) && npcGunPayment == null, "suppressed debit quarantined");

                Action[] invalidate = {
                    delegate { Instance.sessionEpoch++; }, delegate { Instance.myFloor++; },
                    delegate { GameManager.Instance.Dungeon = new object(); }, delegate { Instance.blocked = true; },
                    delegate { Instance.sessionStarted = false; }, delegate { p.inventory = new GunInventory(); },
                    delegate { Instance = new EtgMultiplayerPlugin(); }
                };
                for (int i = 0; i < invalidate.Length; i++)
                {
                    Fresh(); p = Player(new Gun(20)); chosen = Last(p);
                    m = new GunberMuncherController { tossing = invalidate[i] };
                    e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                    Check(e is InvalidOperationException && !chosen.destroyed && npcGunPayment == null,
                        "pre-debit invalidation " + i);
                }

                Fresh(); p = Player(new Gun(21)); chosen = Last(p); chosen.dropAllowed = false;
                m = new GunberMuncherController();
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && m.m_first == null && npcGunPayment == null
                    && !Instance.npcUncertainGunPayments.Contains(m), "known admission refusal is not uncertain");
                Fresh(); p = Player(new Gun(22)); p.CurrentGun.InfiniteAmmo = true;
                w = new WitchCauldronController();
                Check(!w.TossPlayerEquippedGun(p) && !w.IsGunInPot, "Witch infinite gun refusal");
                Fresh(); p = Player(new Gun(23)); m = new GunberMuncherController { IsProcessing = true };
                m.TossPlayerEquippedGun(p);
                Check(p.inventory.AllGuns.Count == 1 && m.m_first == null, "processing Muncher refusal");
                m.IsProcessing = false; m.ShouldGiveReward = true; m.TossPlayerEquippedGun(p);
                Check(p.inventory.AllGuns.Count == 1 && m.m_first == null, "pending reward Muncher refusal");
                Fresh(); p = Player(new Gun(24)); Instance.npcGunPaymentReady = false;
                m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
                Check(m.m_first == null && p.inventory.AllGuns.Count == 1, "not-ready admission is inert");
                Fresh(); p = Player(new Gun(25));
                for (int i = 0; i < 256; i++) Instance.npcUncertainGunPayments.Add(new GunberMuncherController());
                m = new GunberMuncherController(); m.TossPlayerEquippedGun(p);
                Check(m.m_first == null && p.inventory.AllGuns.Count == 1, "live uncertainty cap refuses admission");
                foreach (UnityEngine.Object owner in Instance.npcUncertainGunPayments) owner.destroyed = true;
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && p.inventory.AllGuns.Count == 0, "destroyed owner references pruned");

                Fresh(); p = Player(new Gun(30), new Gun(31)); chosen = Last(p); spare = p.inventory.AllGuns[0];
                Instance.sessionStarted = false;
                m = new GunberMuncherController { tossing = delegate { p.inventory.m_currentGun = spare; } };
                m.TossPlayerEquippedGun(p);
                Check(spare.destroyed && !chosen.destroyed, "offline Muncher retains native current-gun semantics");
                Fresh(); p = Player(new Gun(32), new Gun(32)); chosen = Last(p); spare = p.inventory.AllGuns[0];
                p.inventory.RemoveGunFromInventory(chosen);
                Check(p.inventory.AllGuns.Contains(chosen) && !p.inventory.AllGuns.Contains(spare),
                    "ordinary removal retains native ID matching outside payment");
                Fresh(); p = Player(new Gun(33)); m = new GunberMuncherController { RequiredNumberOfGuns = 6 };
                int evil = GameStatsManager.Instance.evil;
                e = Invoke(delegate { m.TossPlayerEquippedGun(p); });
                Check(e == null && m.m_gunsTossed == 1 && GameStatsManager.Instance.evil == evil + 1,
                    "evil contribution retains native metadata");

                MethodInfo toss = AccessTools.Method(typeof(GunberMuncherController), "TossPlayerEquippedGun");
                MethodInfo destroy = AccessTools.Method(typeof(GunInventory), "DestroyCurrentGun");
                MethodInfo owned = AccessTools.Method(typeof(GunInventory), "GetOwnedCopy");
                e = Invoke(delegate { NpcMuncherDebitTranspiler(new CodeInstruction[0], toss); });
                Check(e is InvalidOperationException, "Muncher missing debit rejected");
                e = Invoke(delegate { NpcMuncherDebitTranspiler(new[] { new CodeInstruction(OpCodes.Callvirt, destroy),
                    new CodeInstruction(OpCodes.Callvirt, destroy) }, toss); });
                Check(e is InvalidOperationException, "Muncher ambiguous debit rejected");
                e = Invoke(delegate { NpcGunRemovalTranspiler(new CodeInstruction[0]); });
                Check(e is InvalidOperationException, "missing owned-copy lookup rejected");
                e = Invoke(delegate { NpcGunRemovalTranspiler(new[] { new CodeInstruction(OpCodes.Call, owned),
                    new CodeInstruction(OpCodes.Call, owned) }); });
                Check(e is InvalidOperationException, "ambiguous owned-copy lookup rejected");
                CodeInstruction call = new CodeInstruction(OpCodes.Callvirt, destroy);
                Label label = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
                call.labels.Add(label); call.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
                call.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
                List<CodeInstruction> rewritten = new List<CodeInstruction>(NpcMuncherDebitTranspiler(new[] { call }, toss));
                Check(rewritten[0].labels.Count == 1 && rewritten[0].blocks[0].blockType == ExceptionBlockType.BeginExceptionBlock
                    && rewritten[1].blocks[0].blockType == ExceptionBlockType.EndExceptionBlock
                    && call.labels.Count == 1 && call.blocks.Count == 2, "IL entry boundaries moved and original unmodified");
#if NPC_CONTRIBUTIONS
                TestNpcContributions();
#endif
#if NPC_ACTIONS
                TestNpcGunActions();
#endif
#if NPC_CYCLES
                TestNpcMuncherCycles();
#endif
            }
            catch (Exception e) { Console.WriteLine("UNHANDLED " + e); failures++; }
            finally { h.UnpatchSelf(); }
            Console.WriteLine("NPC-PAYMENT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
