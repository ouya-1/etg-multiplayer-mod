using System;
using System.Collections.Generic;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector2
    {
        public static Vector2 one => new Vector2(1, 1);
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector2 normalized => magnitude > 0 ? this / magnitude : zero;
        public static float Distance(Vector2 first, Vector2 second) => (first - second).magnitude;
        public Vector2 Quantize(float step) => new Vector2((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step);
        public CellData GetCell() => GameManager.Instance[ToIntVector2(VectorConversions.Floor)];
    }
    public static partial class Mathf { public static float Min(float first, float second) => Math.Min(first, second); }
    public static class Random
    {
        public static int Range(int min, int max) => min < max ? min : throw new ArgumentException();
        public static float Range(float min, float max) => (min + max) / 2;
    }
    public static partial class Debug { public static void LogWarningFormat(string format, params object[] values) => LogWarning(string.Format(format, values)); }
    public class AnimationCurve { public float Evaluate(float time) => throw new NotSupportedException(); }
}
public partial struct IntVector2
{
    public static IntVector2 Left => new IntVector2(-1, 0);
    public static IntVector2 Right => new IntVector2(1, 0);
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public RoomHandler area => this;
        public IntVector2 basePosition = new IntVector2(2, 2);
        public Vector2 UnitBottomLeft = new Vector2(2, 2), UnitTopRight = new Vector2(28, 14);
    }
}
public enum CellType { FLOOR, WALL }
public class CellData { public CellType type; }
public static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON, FORGEGEON } }
public static class BraveMathCollege
{
    public static Vector2 ClampToBounds(Vector2 point, Vector2 min, Vector2 max) => new Vector2(Math.Clamp(point.x, min.x, max.x), Math.Clamp(point.y, min.y, max.y));
    public static bool AABBContains(Vector2 min, Vector2 max, Vector2 point) => ClampToBounds(point, min, max) == point;
}
public static class BraveUtility { public static T RandomElement<T>(List<T> list) => list[UnityEngine.Random.Range(0, list.Count)]; }
public partial class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public GameType CurrentGameType;
    public GameManager tileIndices => this;
    public GlobalDungeonData.ValidTilesets tilesetId = GlobalDungeonData.ValidTilesets.FORGEGEON;
    public CellData this[IntVector2 cell] => new CellData { type = cell.x <= 2 || cell.x >= 28 ? CellType.WALL : CellType.FLOOR };
    public PlayerController GetRandomActivePlayer() => PrimaryPlayer;
    public GameManager MainCameraController => this;
    public void DoScreenShake(object effect, Vector2 center) => throw new NotSupportedException();
    public static GameManager Options => Instance;
    public bool IncreaseSpeedOutOfCombat;
}
public class SuperReaperController { public Vector2 knockbackComponent; }
public class KnockbackOwner : Component
{
    public AIActor aiActor;
    public SpeculativeRigidbody specRigidbody;
    public T GetComponent<T>() where T : class => specRigidbody.gameActor as T;
}
public partial class KnockbackDoer
{
    float weight = 10, knockbackMultiplier = 1, timeScalar = 1;
    PlayerController m_player;
    SuperReaperController m_reaper;
    List<ActiveKnockbackData> m_activeKnockbacks;
    List<Vector2> m_activeContinuousKnockbacks;
    OverridableBool m_isImmobile = new OverridableBool(false);
    public void Bind(SpeculativeRigidbody body) { specRigidbody = body; Awake(); }
    public int Count => m_activeKnockbacks.Count;
    public Vector2 First => Count > 0 ? m_activeKnockbacks[0].initialKnockback : Vector2.zero;
    public void Step() => Update();
}
public partial class GameActor
{
    public delegate void MovementModifier(ref Vector2 voluntary, ref Vector2 forced);
    public MovementModifier MovementModifiers;
}
public partial class PlayerController
{
    public bool DodgeRollIsBlink, usingForcedInput, IsInCombat = true;
    public Vector2 forcedInput, knockbackComponent, immutableKnockbackComponent, lockedDodgeRollDirection, m_playerCommandedDirection;
    public PlayerController stats => this;
    public float MovementSpeed = 7;
    public float GetDodgeRollSpeed() => 10;
    public void Step()
    {
        specRigidbody.knockbackDoer.Step();
        ApplyMotion();
        specRigidbody.UnitCenter += specRigidbody.Velocity * BraveTime.DeltaTime;
    }
}
public partial class SpeculativeRigidbody
{
    public bool CollideWithOthers = true;
    public List<PixelCollider> PixelColliders = new() { new PixelCollider(), new PixelCollider() };
    public Transform transform;
    public int rebuilds;
    public void ForceRegenerate() { rebuilds++; }
    public void Reinitialize()
    {
        UnitCenter = transform.position + new Vector2(PixelColliders[0].ManualOffsetX == 16 ? 1.9375f : 4.625f, 1.9375f);
    }
}
public partial class PhysicsEngine
{
    public int ghostRegistrations;
    public List<SpeculativeRigidbody> GetOverlappingRigidbodies(SpeculativeRigidbody body)
    {
        var overlaps = new List<SpeculativeRigidbody>();
        foreach (var player in GameManager.Instance.AllPlayers)
            if (body.enabled && Vector2.Distance(body.UnitCenter, player.CenterPosition) < 1) overlaps.Add(player.specRigidbody);
        return overlaps;
    }
    public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody body) { ghostRegistrations++; }
}
public partial class StaticReferenceManager
{
    public static List<ForgeHammerController> AllForgeHammers = new();
    public static List<AIActor> AllEnemies = new();
}
public class Renderer { public bool enabled; }
public partial class GameObject
{
    public bool activeSelf = true;
    public void SetActive(bool value) { activeSelf = value; }
    public T GetOrAddComponent<T>() where T : new() => new T();
}
public class tk2dSpriteAnimationClip
{
    public float fps = 12;
    public Frame[] frames = { new Frame() };
    public class Frame { public string eventInfo; public tk2dSpriteCollectionData spriteCollection = new(); }
}
public class tk2dSpriteAnimator
{
    public bool enabled = true, Playing;
    public float clipTime, HeightOffGround;
    public int CurrentFrame => (int)clipTime;
    public int spriteId, updates;
    public Vector2 WorldCenter;
    public tk2dSpriteAnimator Sprite => this;
    public tk2dSpriteAnimator sprite => this;
    public tk2dSpriteAnimator Library => this;
    public Renderer renderer = new();
    public GameObject gameObject = new();
    public tk2dSpriteCollectionData Collection = new();
    public tk2dSpriteAnimationClip[] clips = { new tk2dSpriteAnimationClip() };
    public tk2dSpriteAnimationClip CurrentClip;
    string playing;
    public void Play(string name) { playing = name; Playing = true; CurrentClip = clips[0]; }
    public void Play(tk2dSpriteAnimationClip clip, float start, float fps, bool skipEvents) { CurrentClip = clip; Playing = true; clipTime = start * fps; }
    public bool IsPlaying(string name) => Playing && name == playing;
    public void Stop() { Playing = false; }
    public void StopAndResetFrame() { Stop(); clipTime = 0; }
    public void ForceClearCurrentClip() { CurrentClip = null; }
    public void PlayAndDisableRenderer(string name) => Play(name);
    public void SetSprite(int id) { spriteId = id; }
    public void UpdateZDepth() { updates++; }
}
public static class Exploder
{
    public static int breaks;
    public static void DoRadialMinorBreakableBreak(Vector2 center, float radius) { breaks++; }
}
public partial class DeadlyDeadlyGoopManager
{
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(object def) => throw new NotSupportedException();
    public void AddGoopRect(Vector2 left, Vector2 right) => throw new NotSupportedException();
}
public class BulletScriptSource : Component
{
    public object BulletManager, BulletScript;
    public void Initialize() => throw new NotSupportedException();
}
public class HammerBase
{
    public AIBulletBank bulletBank;
    public Transform transform = new();
    public GameObject gameObject = new();
    public SpeculativeRigidbody specRigidbody = new();
    public tk2dSpriteAnimator spriteAnimator = new();
    public tk2dSpriteAnimator sprite => spriteAnimator;
}
public partial class ForgeHammerController : HammerBase
{
    public enum HammerState { InitialDelay, PreSwing, Swing, Grounded, UpSwing, Gone }
    public HammerState m_state = HammerState.Gone;
    public RoomHandler m_room = RoomHandler.first;
    public IntVector2 PlacedPosition = new IntVector2(4, 4);
    public tk2dSpriteAnimator ShadowAnimator = new(), TargetAnimator = new(), HitEffectAnimator = new();
    public Vector2 m_targetOffset;
    public PlayerController m_targetPlayer;
    public bool TracksPlayer = true, m_isActive = true, m_attackIsLeft, ForceLeft, ForceRight, DoScreenShake, DoGoopOnImpact, DoesBulletsOnImpact;
    public float LocalTimeScale = 1, m_timer, m_additionalTrackTimer, AdditionalTrackingTime = 0.25f, InitialDelay, FlashDurationBeforeAttack = 0.5f;
    public float DamageToEnemies, KnockbackForcePlayers = 50, KnockbackForceEnemies, MinTimeToRestOnGround = 1, MaxTimeToRestOnGround = 1, MinTimeBetweenAttacks = 2, MaxTimeBetweenAttacks = 4;
    public object ScreenShake, GoopToDo, BulletScript;
    public HammerBase ShootPoint;
    public BulletScriptSource m_bulletSource;
    public string m_inAnim, m_outAnim, Hammer_Anim_In_Left = "left", Hammer_Anim_Out_Left = "up-left", Hammer_Anim_In_Right = "right", Hammer_Anim_Out_Right = "up-right";
    public ForgeHammerController() { specRigidbody.transform = transform; }
    public void Deactivate() { m_isActive = false; }
    void BeginState(HammerState state)
    {
        if (EtgMultiplayerPlugin.ForgeHammerStatePrefix(this, state)) NativeBeginState(state);
        EtgMultiplayerPlugin.ForgeHammerStatePostfix(this);
    }
    public void Tick()
    {
        if (EtgMultiplayerPlugin.ForgeHammerUpdatePrefix(this)) throw new Exception("unregistered hammer");
        if (EtgMultiplayerPlugin.ForgeHammerMovementPrefix(this)) throw new Exception("unregistered tracking");
    }
    public void Emit(string eventInfo)
    {
        if (!EtgMultiplayerPlugin.ForgeHammerLocalCyclePrefix(this)) return;
        var clip = spriteAnimator.CurrentClip;
        clip.frames[0].eventInfo = eventInfo;
        HandleAnimationEvent(spriteAnimator, clip, 0);
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const byte ProtocolRevision = WireProtocol.Revision;
        static partial void OnForgeHammerObstacleReinitialized(SpeculativeRigidbody obstacle) { obstacle.rebuilds++; }
        public static int RunHammerChecks()
        {
            failures = 0;
            BraveTime.DeltaTime = 0.05f;
            foreach (string scenario in new[] { "enter", "immune", "immobile", "miss", "center", "blink", "no-collision", "outside", "protected-start", "first-rescue" })
            {
                var host = Swing(scenario, true);
                var guest = Swing(scenario, false);
                Console.WriteLine(FormattableString.Invariant($"hammer {scenario} queue={host.count}/{guest.count} dx={host.shift.x:F3}/{guest.shift.x:F3}"));
                bool pushed = scenario == "enter" || scenario == "immune" || scenario == "outside" || scenario == "first-rescue";
                Check(host.count == (pushed || scenario == "center" ? 1 : 0) && host.count == guest.count, scenario + " queue");
                Check(host.first == guest.first && host.first == new Vector2(pushed ? 50 : 0, 0), scenario + " impulse");
                Check(host.shift == guest.shift && host.shift.y == 0 && (pushed ? host.shift.x > 0 : host.shift.x == 0), scenario + " movement");
            }
            return failures;
        }
        static (int count, Vector2 first, Vector2 shift) Swing(string scenario, bool localTarget)
        {
            Time.unscaledTime = 0;
            var host = Instance = new EtgMultiplayerPlugin();
            var guest = new EtgMultiplayerPlugin { IsClient = true, hosting = false, mySlot = 1 };
            var game = GameManager.Instance = new GameManager();
            var target = new PlayerController();
            var observer = new PlayerController();
            observer.specRigidbody.UnitCenter = ghost;
            bool firstRescue = scenario == "first-rescue";
            var start = corpse + new Vector2(scenario == "protected-start" || firstRescue ? 1 : 4, 0);
            target.specRigidbody.UnitCenter = start;
            target.specRigidbody.knockbackDoer.Bind(target.specRigidbody);
            target.healthHaver.IsVulnerable = scenario != "immune";
            target.specRigidbody.knockbackDoer.SetImmobile(scenario == "immobile", "test");
            target.specRigidbody.CollideWithOthers = scenario != "no-collision";
            target.DodgeRollIsBlink = target.IsDodgeRolling = scenario == "blink";
            game.PrimaryPlayer = localTarget ? target : observer;
            var remote = host.AddPeer(1, localTarget ? ghost : start);
            guest.AddPeer(0, game.PrimaryPlayer.CenterPosition);
            foreach (var world in new[] { host, guest })
            {
                var down = world.AddPeer(2, corpse);
                world.coopLives[2] = new CoopLife { downed = true, deaths = 1, identity = down.participantId, anchor = corpse, anchorFloor = 3 };
                world.playerVitals[2].flags = 1;
                world.AddPeer(3, ghost);
            }
            var hammer = new ForgeHammerController();
            var replica = new ForgeHammerController();
            ForgeHammerStartPostfix(hammer);
            Instance = guest;
            ForgeHammerStartPostfix(replica);
            Instance = host;
            if (firstRescue)
            {
                hammer.m_state = ForgeHammerController.HammerState.InitialDelay;
                hammer.m_timer = BraveTime.DeltaTime;
                hammer.Tick();
                hammer.Tick();
                Check(hammer.m_isActive && host.forgeHammers[hammer].TargetSlot == byte.MaxValue
                    && host.forgeHammers[hammer].Impact == 0, "first swing waits for rescuer " + (localTarget ? "host" : "guest"));
                if (!hammer.m_isActive) return default;
                start = corpse + new Vector2(4, 0);
                target.specRigidbody.UnitCenter = start;
                if (!localTarget) remote.netPos = start;
            }
            hammer.Tick();
            if (scenario == "protected-start")
            {
                Check(hammer.m_state == ForgeHammerController.HammerState.Gone && hammer.m_isActive && host.forgeHammerTargets.Count == 0, "protected target not selected");
                target.specRigidbody.UnitCenter = ghost;
                if (!localTarget) remote.netPos = ghost;
                hammer.m_state = ForgeHammerController.HammerState.InitialDelay;
                hammer.Tick();
                Check(!hammer.m_isActive && hammer.m_state == ForgeHammerController.HammerState.Gone, "empty room deactivates on first swing");
                return default;
            }
            var binding = host.forgeHammers[hammer];
            Check(hammer.m_state == ForgeHammerController.HammerState.PreSwing && binding.TargetSlot == (localTarget ? 0 : 1) && binding.TargetPosition == start, "initial lock outside");
            for (int frame = 0; frame < 12 && hammer.m_state != ForgeHammerController.HammerState.Swing; frame++)
            {
                Time.unscaledTime += BraveTime.DeltaTime;
                hammer.Tick();
            }
            bool outside = scenario == "outside" || firstRescue;
            var tracked = outside ? start : corpse + new Vector2(1, 0);
            target.specRigidbody.UnitCenter = tracked;
            if (!localTarget) remote.netPos = tracked;
            hammer.Tick();
            Check(hammer.m_state == ForgeHammerController.HammerState.Swing && binding.TargetPosition == tracked, "tracked swing");
            var contact = tracked + new Vector2(scenario == "miss" ? 1.25f : scenario == "center" ? 0 : 0.25f, 0);
            target.specRigidbody.UnitCenter = contact;
            if (!localTarget) remote.netPos = contact;
            int impacts = Exploder.breaks;
            hammer.Emit("warning");
            Check(binding.Impact == 0 && target.specRigidbody.knockbackDoer.Count == 0, "not an impact");
            hammer.Emit("impact");
            hammer.Emit("impact");
            Check(binding.Impact == 1 && Exploder.breaks == impacts + 1 && hammer.specRigidbody.UnitCenter == tracked, "host grounded once");
            Time.unscaledTime += 0.1f;
            host.TickForgeHammers();
            Instance = guest;
            game.PrimaryPlayer = localTarget ? observer : target;
            while (host.outgoing.Count > 0)
            {
                var packet = host.outgoing.Dequeue();
                guest.HandleForgeHammer(packet);
                guest.HandleForgeHammer(packet);
                guest.TickForgeHammers();
            }
            var view = guest.forgeHammers[replica];
            Check(view.AppliedImpact == 1 && view.Latest.Sequence == binding.Sequence && replica.specRigidbody.UnitCenter == tracked, "client replay grounded once");
            if (scenario == "immune") Check(target.healthHaver.applied.Count == 0, "forced damage immunity");
            if (scenario == "enter" && !localTarget) Check(target.healthHaver.attempted.Count == 0, "client rescue damage guard");
            Check(target.healthHaver.health == (outside ? 9.5f : 10f) && target.healthHaver.applied.Count == (outside ? 1 : 0),
                scenario + (localTarget ? " host" : " guest") + " health=" + target.healthHaver.health);
            var queue = target.specRigidbody.knockbackDoer;
            int count = queue.Count;
            Vector2 first = queue.First;
            for (int frame = 0; frame < 11; frame++) target.Step();
            Check(queue.Count == 0 && target.specRigidbody.Velocity == Vector2.zero, "knockback expired");
            Check(observer.specRigidbody.UnitCenter == ghost, "other room observer stable");
            return (count, first, target.CenterPosition - contact);
        }
    }
}
