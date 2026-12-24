using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarmonyLib;

public static class Boot
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string path = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try { EtgMultiplayerPlugin.Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
public struct Vector2
{
    public float x, y;
    public static Vector2 zero;
    public Vector2(float left, float top) { x = left; y = top; }
    public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x-right.x, left.y-right.y); }
    public float sqrMagnitude { get { return x*x + y*y; } }
}
public class tk2dSpriteAnimationClip { public string name; }
public class tk2dSpriteAnimator
{
    public int starts;
    public string clip;
    public tk2dSpriteAnimator gameObject { get { return this; } }
    public void SetActive(bool value) { }
    public void Play(string value = null) { clip = value; starts++; }
    public bool IsPlaying(string value) { return false; }
    public void PlayAndDisableObject(string value) { Play(value); }
    public static explicit operator bool(tk2dSpriteAnimator item) { return item != null; }
}
public class MajorBreakable { public bool usesTemporaryZeroHitPointsState, TemporarilyInvulnerable; }
public class MonoBehaviour
{
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public MajorBreakable majorBreakable = new MajorBreakable();
    public MonoBehaviour specRigidbody { get { return this; } }
    public Vector2 Velocity;
    public string name = "Chest";
    public object gameObject;
    public IEnumerator delayed;
    public void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) delayed = routine; }
    public void Finish() { if (delayed != null) while (delayed.MoveNext()) { } }
}
public class HealthHaver { public bool IsVulnerable = true; }
public partial class PlayerController : MonoBehaviour
{
    public enum PlayerInputState { AllInput, NoInput, MovementOnly }
    public PlayerInputState CurrentInputState;
    public bool IsGhost, UseArmorlessAnim, gun = true, hand = true;
    public HealthHaver healthHaver = new HealthHaver();
    public bool m_handlingQueuedAnimation;
    float? m_overrideGunAngle;
    float m_postDodgeRollGunTimer;
    PickupObject CurrentGun;
    public static explicit operator bool(PlayerController player) { return player != null; }
    TComponent GetComponent<TComponent>() where TComponent : class { return healthHaver as TComponent; }
    void ToggleGunRenderers(bool value, string key) { gun = value; }
    void ToggleHandRenderers(bool value, string key) { hand = value; }
    public void Complete() { AnimationCompleteDelegate(spriteAnimator, new tk2dSpriteAnimationClip { name = spriteAnimator.clip }); }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public GameType CurrentGameType { get { return GameType.SINGLE_PLAYER; } }
    public int NumberOfLivingPlayers { get { return 2; } }
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool InTutorial;
    public string InjectedFlowPath;
    public void DelayedLoadNextLevel(float delay) { }
    public PlayerController GetOtherPlayer(PlayerController player) { throw new Exception(); }
    public static void BroadcastRoomTalkDoerFsmEvent(string label) { }
}
public class PickupObject
{
    public string dodgeAnimation;
    public bool ItemSpansBaseQualityTiers;
    public static explicit operator bool(PickupObject pickup) { return pickup != null; }
}
class PassiveItem { public static bool IsFlagSetAtAll(Type type) { return false; } }
class ChestBrokenImprovementItem { }
class GlobalItemIds { public const int Key = 67; }
class PickupObjectDatabase { public static PickupObject GetById(int id) { return new PickupObject(); } }
class RewardManager { public static bool AnyPlayerHasItemInSynergyContainingOtherItem(PickupObject item, ref bool start) { return true; } }
class WaitForSeconds { public WaitForSeconds(float duration) { } }
class AkSoundEngine { public static void PostEvent(string name, object target) { } }
class Pixelator { public static Pixelator Instance = new Pixelator(); public void FadeToBlack(float duration) { } }
class Minimap { public static Minimap Instance; public void DeregisterRoomIcon(object room, object icon) { } }
public partial class Chest : MonoBehaviour
{
    public enum SpecialChestIdentifier { NORMAL, RAT, SECRET_RAINBOW }
    public SpecialChestIdentifier ChestIdentifier;
    public static bool m_IsCoopMode;
    public bool m_isMimic, m_isGlitchChest, AlwaysBroadcastsOpenEvent, IsLocked, IsOpen, pickedUp, TemporarilyUnopenable,
        IsSealed, IsLockBroken, IsBroken, CompletesSynergy;
    public bool IsGlitched { get { return m_isGlitchChest; } }
    public bool IsMimic { get { return m_isMimic; } }
    public Chest transform { get { return this; } }
    public Vector2 position;
    public Chest lootTable { get { return this; } }
    Chest m_room { get { return this; } }
    string overrideOpenAnimName, openAnimName = "open";
    object m_registeredIconRoom, minimapIconInstance;
    tk2dSpriteAnimator[] SubAnimators = new tk2dSpriteAnimator[0];
    List<PickupObject> contents = new List<PickupObject>();
    public int rolls, presentations, mimics;
    public int GetInstanceID() { return GetHashCode(); }
    public void Unlock() { IsLocked = false; }
    void GetRidOfBowler() { }
    void DeregisterInteractable(Chest item) { }
    void HandleGeneratedMagnificence() { }
    void DetermineContents(PlayerController player) { rolls++; contents.Add(new PickupObject()); }
    void DoMimicTransformation(List<PickupObject> items) { mimics++; }
    void RevealSecretRainbow() { }
    TComponent GetComponent<TComponent>() where TComponent : class { return majorBreakable as TComponent; }
    IEnumerator GiveCoopPartnerBack(bool doDelay = true) { yield break; }
    IEnumerator PresentItem() { presentations++; yield break; }
}
public partial class EtgMultiplayerPlugin
{
    const uint Magic = 0x4D475445;
    const byte ProtocolRevision = 255, BigShotgunEnvironmentKind = 99;
    static EtgMultiplayerPlugin Instance;
    byte mySlot;
    bool sessionStarted = true, IsClient, coopChestMode, replayingCoopChestBreak;
    public static bool ChestOpenPrefix(Chest __instance, PlayerController __0)
    {
        if (__instance.name != "external") return true;
        __instance.pickedUp = __instance.IsOpen = true;
        return false;
    }
    public static void ChestOpenPostfix(Chest __instance, PlayerController __0) { if (__instance.IsOpen) Instance.opened++; }
    static bool IsNpcPersonalReward(Chest chest) { return false; }
    static class CompatCustomChestAdapters { public static bool AllowsClientOpen(Chest chest, PlayerController player) { return true; } }
    class EnvironmentState { public int id; public Vector2 position; public byte kind, lastStatus; public uint revision; public bool destroyed; }
    class PendingEnvironmentRequest { public uint txn; public PeerHandle source; public float receivedAt; public byte trapAck; }
    class Time { public static float unscaledTime; }
    struct PeerHandle { public int slot; public bool IsValid { get { return slot > 0; } } }
    class Peer { public uint originBinding; }
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    uint binding;
    uint LocalOriginBinding() { return binding; }
    class Scene
    {
        public HashSet<int> hostOpeningChestInstances = new HashSet<int>();
        public Dictionary<int,EnvironmentState> environmentStates = new Dictionary<int,EnvironmentState>();
        public Dictionary<uint,ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint,ClientEnvironmentRequest>();
        public Dictionary<int,float> pendingUnlockedChestOpens = new Dictionary<int,float>();
        public Dictionary<int,int> chestIdAliases = new Dictionary<int,int>();
        public int environmentRequestsApplied, environmentAcksSent, environmentRequestAcks, environmentRequestUnknown;
        public PendingEnvironmentRequest resolvingEnvironmentTrap;
    }
    const float EnvironmentRequestTotalTimeout = 5f;
    readonly Scene environmentState = new Scene();
    enum SharedKeyCategory { Chest }
    struct SharedKeyTxOutcome { public int slot; }
    int SharedKeyTarget(SharedKeyCategory category, int id) { return id; }
    int paid;
    bool ReserveSharedKeys(int slot, int id, int amount, SharedKeyCategory category, bool valid, out SharedKeyTxOutcome hold)
    { hold = new SharedKeyTxOutcome { slot = slot }; return true; }
    void SettleSharedKeys(SharedKeyTxOutcome hold, bool unlocked) { if (unlocked) paid += hold.slot; }
    bool TryCoopPosition(int slot, out Vector2 at) { at = Vector2.zero; return true; }
    static bool HasVisibleLockAnimator(Chest chest) { return true; }
    void LogChestDiagThrottled(string label, string message) { }
    void LogBoth(string message) { if (message.Contains("failed")) throw new Exception(message); }
    bool IsDrillInProgress(Chest chest) { return false; }
    static void PrepareRatChestBeforeClientOpen(Chest chest) { }
    bool IsChestCarrySourceTerminal(int id) { return false; }
    byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle source) { throw new Exception(); }
    void ApplyModuleRevisionAck(ClientEnvironmentRequest pending, byte[] packet) { }
    void SettleChestKey(uint txn, byte status) { }
    bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
    void CompleteBigShotgun(uint txn, byte status) { throw new Exception(); }
    void CompleteNpcPersonalVariant(uint txn, byte status) { throw new Exception(); }
    void ReplayRejectedModuleTrigger(ClientEnvironmentRequest pending) { throw new Exception(); }
    void ClearPredictedCheeseEat(byte[] packet, int id) { throw new Exception(); }
    void RecordKnownUnknownBreakable(byte[] packet, int id) { throw new Exception(); }
    void EnvironmentLogThrottled(string key, string message) { }
    int opened;
    readonly PlayerController player = new PlayerController();
    readonly Dictionary<int,Chest> chests = new Dictionary<int,Chest>();
    readonly List<KeyValuePair<int,byte[]>> sent = new List<KeyValuePair<int,byte[]>>();
    Chest ResolveAuthoritativeChest(int id, Vector2 position, out int resolvedId, out ChestRejectReason reason)
    { resolvedId = id; reason = ChestRejectReason.None; return chests[id]; }
    void SendWorldPacket(byte[] packet, PeerHandle target) { sent.Add(new KeyValuePair<int,byte[]>(target.slot, packet)); }
    static readonly List<string> failures = new List<string>();
    static void Check(bool ok, string label) { if (!ok) failures.Add(label); }
    EtgMultiplayerPlugin(byte slot)
    {
        IsClient = slot != 0; mySlot = slot;
        binding = (uint)(100 + slot);
        player.Velocity = new Vector2(IsClient ? 7 : -3, 0);
        if (!IsClient) { player.CurrentInputState = PlayerController.PlayerInputState.MovementOnly; player.healthHaver.IsVulnerable = false; }
    }
    void Activate() { Instance = this; GameManager.Instance.PrimaryPlayer = player; }
    byte Request(EtgMultiplayerPlugin client, int id, uint txn, bool key)
    {
        byte[] packet = client.BuildEnvironmentRequestPacket(id, EnvironmentChest, 1, Vector2.zero, txn);
        packet[6] = key ? (byte)1 : (byte)0;
        client.RegisterEnvironmentRequest(packet, id, txn, 0);
        Activate();
        var handle = new PeerHandle { slot = client.mySlot };
        peers[handle] = new Peer { originBinding = client.LocalOriginBinding() };
        return ApplyEnvironmentRequest(packet, client.mySlot, txn, handle);
    }
    void Deliver(EtgMultiplayerPlugin client)
    {
        client.Activate();
        foreach (var message in sent) if (message.Key == client.mySlot) client.HandleEnvironmentAck(message.Value);
    }
    bool Resting()
    {
        return player.spriteAnimator.starts == 0 && player.gun && player.hand && !player.m_handlingQueuedAnimation
            && player.healthHaver.IsVulnerable == IsClient && player.Velocity.x == (IsClient ? 7 : -3)
            && player.CurrentInputState == (IsClient ? PlayerController.PlayerInputState.AllInput : PlayerController.PlayerInputState.MovementOnly);
    }
    void CheckAction(string label)
    {
        Check(player.spriteAnimator.starts == 1 && !player.gun && !player.hand && !player.healthHaver.IsVulnerable
            && player.CurrentInputState == PlayerController.PlayerInputState.NoInput && player.Velocity.x == 0
            && player.m_handlingQueuedAnimation, label + " starts=" + player.spriteAnimator.starts);
        if (player.spriteAnimator.starts == 0) return;
        player.Complete();
        Check(!player.m_handlingQueuedAnimation && player.gun && player.hand && player.healthHaver.IsVulnerable
            && player.CurrentInputState == PlayerController.PlayerInputState.AllInput, label + " finish");
    }
    void Remote(bool synergy, bool locked)
    {
        var client = new EtgMultiplayerPlugin(2);
        var chest = chests[17] = new Chest { CompletesSynergy = synergy, IsLocked = locked };
        string label = "synergy=" + synergy + " locked=" + locked;
        Check(Request(client, 17, 71, locked) == EnvironmentAckApplied, "accepted " + label);
        client.environmentState.pendingEnvironmentRequests.Clear();
        Deliver(client);
        if (synergy)
        {
            Check(client.Resting() && Resting() && chest.presentations == 0, "premature action");
            Activate(); chest.Finish();
        }
        Check(Request(client, 17, 72, false) == EnvironmentAckTerminal, "second request rejected");
        Deliver(client); Deliver(client);
        var observer = new EtgMultiplayerPlugin(1);
        observer.Activate();
        foreach (var message in sent) observer.HandleEnvironmentAck(message.Value);
        Check(observer.Resting(), "wrong seat");
        Check(chest.IsOpen && chest.rolls == 1 && chest.presentations == 1 && opened == 1 && paid == (locked ? 2 : 0), "world once " + label);
        Check(Resting(), "A1 host changed starts=" + player.spriteAnimator.starts + " " + label);
        client.CheckAction("A1 client " + label);
        Deliver(client);
        Check(client.player.spriteAnimator.starts <= 1 && client.player.gun, "no rearm");
    }
    void Negative()
    {
        var client = new EtgMultiplayerPlugin(1);
        chests[11] = new Chest { IsSealed = true };
        chests[12] = new Chest { m_isMimic = true };
        chests[13] = new Chest { IsLocked = true };
        Check(Request(client, 11, 31, false) == EnvironmentAckTerminal && Request(client, 13, 32, false) == EnvironmentAckTerminal, "denied");
        Check(Request(client, 12, 33, false) == EnvironmentAckApplied && chests[12].mimics == 1, "mimic transforms");
        Deliver(client);
        Check(opened == 0 && paid == 0 && client.Resting() && Resting(), "no action for refusal or mimic");
        Activate(); new Chest().Open(player); CheckAction("host native");
    }
    void Interleaved()
    {
        var first = new EtgMultiplayerPlugin(1);
        var second = new EtgMultiplayerPlugin(3);
        var replacement = new EtgMultiplayerPlugin(1) { binding = 811 };
        var slow = chests[41] = new Chest { CompletesSynergy = true };
        chests[42] = new Chest();
        Check(Request(first, 41, 90, false) == EnvironmentAckApplied, "start delayed");
        Check(Request(second, 42, 90, false) == EnvironmentAckApplied, "second peer same txn");
        Deliver(first); Deliver(second);
        Check(first.Resting() && Resting(), "no early action or cross-seat delivery");
        second.CheckAction("second peer first");
        Activate(); slow.Finish();
        sent.Reverse();
        Deliver(replacement); Deliver(second); Deliver(first); Deliver(first);
        Check(replacement.Resting() && Resting() && second.player.spriteAnimator.starts == 1, "binding, host, replay");
        first.CheckAction("delayed seat despite interleaved open");
        Check(opened == 2 && slow.presentations == 1 && remoteChestAcquisitions.Count == 0, "two worlds settled");
    }
    void NoNativeAction()
    {
        var client = new EtgMultiplayerPlugin(2);
        chests[70] = new Chest { name = "external", CompletesSynergy = true };
        chests[71] = new Chest { m_isGlitchChest = true };
        Check(Request(client, 70, 91, false) == EnvironmentAckApplied, "adapter already succeeded");
        Check(Request(client, 71, 92, false) == EnvironmentAckApplied, "glitch world branch");
        Deliver(client);
        Check(client.Resting() && Resting() && remoteChestAcquisitions.Count == 0,
            "successful non-native open retained a phantom synergy action");
        coopChestMode = true;
        chests[72] = new Chest { CompletesSynergy = true };
        Check(Request(client, 72, 93, false) == EnvironmentAckApplied, "partner recovery branch");
        Deliver(client);
        Check(chests[72].rolls == 0 && client.Resting() && Resting() && remoteChestAcquisitions.Count == 0,
            "partner recovery has no pickup action");
    }
    void AckOrder()
    {
        var client = new EtgMultiplayerPlugin(2);
        chests[89] = new Chest { IsLocked = true };
        Check(Request(client,89,94,true)==EnvironmentAckApplied && sent.Count==2,"separate action and ordinary ack");
        var action = sent.Find(message => message.Value[25] == EnvironmentChest).Value;
        var receipt = sent.Find(message => message.Value[25] == 0).Value;
        client.Activate();
        var rejected = (byte[])action.Clone(); rejected[6] = EnvironmentAckTerminal;
        client.HandleEnvironmentAck(rejected);
        Check(client.Resting() && client.environmentState.pendingEnvironmentRequests.ContainsKey(94),"denied action does not settle key");
        client.HandleEnvironmentAck(action);
        Check(client.environmentState.pendingEnvironmentRequests.ContainsKey(94),"action does not settle key");
        client.HandleEnvironmentAck(receipt); client.HandleEnvironmentAck(receipt); client.HandleEnvironmentAck(action);
        Check(client.environmentState.pendingEnvironmentRequests.Count==0 && client.environmentState.environmentRequestAcks==1,
            "ordinary ack remains independently idempotent");
        client.CheckAction("action before ack");
        Check(Resting(),"host unchanged by action ack");
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run()
    {
        Install(new Harmony("offline.chest.acquisition"));
        foreach (bool synergy in new[] { false, true }) foreach (bool locked in new[] { false, true })
            new EtgMultiplayerPlugin(0).Remote(synergy, locked);
        new EtgMultiplayerPlugin(0).Negative();
        new EtgMultiplayerPlugin(0).Interleaved();
        new EtgMultiplayerPlugin(0).NoNativeAction();
        new EtgMultiplayerPlugin(0).AckOrder();
        if (failures.Count != 0) throw new Exception(string.Join("; ", failures.ToArray()));
        Console.WriteLine("PASS A1: host world, opener action + native completion, synergy, key, rejection, mimic, replay, host");
    }
}
