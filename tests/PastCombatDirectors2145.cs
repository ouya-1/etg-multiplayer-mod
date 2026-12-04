using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;

public class Component
{
    public string name;
    public GameObject gameObject = new GameObject();
    public Transform transform = new Transform();
    public static implicit operator bool(Component value) { return value != null; }
    protected void StartCoroutine(IEnumerator routine) { Fixture.Drain(routine); }
}
public class GameObject { public bool active = true; public void SetActive(bool value) { active = value; } }
public class Transform { public Vector2 position; }
public struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
    public Vector2 XY() { return this; }
}
public class WaitForSeconds { public WaitForSeconds(float duration) { } }
public class Body : Component
{
    public bool enabled = true, CollideWithOthers = true;
    public int Rebuilds;
    public Vector2 UnitBottomCenter;
    public void Reinitialize() { Rebuilds++; }
}
public class PlayerController : Component
{
    public Body specRigidbody = new Body();
    public List<AIActor> companions = new List<AIActor>();
    public void ReuniteWithOtherPlayer(PlayerController player) { }
}
public class AIActor : Component { public bool IsGone; public string ActorName; public Body specRigidbody = new Body(); }
public class HealthHaver : Component
{
    public bool IsBoss;
    public AIActor aiActor = new AIActor();
    public Body specRigidbody { get { return aiActor.specRigidbody; } }
    public T GetComponent<T>() where T : new() { return new T(); }
}
public static class StaticReferenceManager
{
    public static List<HealthHaver> AllHealthHavers = new List<HealthHaver>();
    public static List<AIActor> AllEnemies = new List<AIActor>();
}
public static class Dungeon { public static bool IsGenerating; }
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance = new GameManager();
    public GameType CurrentGameType;
    public PlayerController PrimaryPlayer = new PlayerController(), SecondaryPlayer = new PlayerController();
}
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public static int Fades;
    public void TriggerPastFadeIn() { Fades++; }
}
public class RoomHandler { public enum VisibilityStatus { CURRENT } }
public class ObjectVisibilityManager
{
    public static int Enables;
    public void ChangeToVisibility(RoomHandler.VisibilityStatus status) { Enables++; }
}
public class GenericIntroDoer { public static int Intros; public void TriggerSequence(PlayerController player) { Intros++; } }
public class NightclubCrowdController { public Action OnPanic; }
public class Talker : Component
{
    public Body specRigidbody = new Body();
    public Component speakPoint = new Component();
    public int Dialogue;
    public bool IsTalking { get { return false; } }
    public void Interact(PlayerController player) { Dialogue++; }
}
public static class TextBoxManager { public static void ClearTextBoxImmediate(Component point) { } }
public static class PastCameraUtility
{
    public static int Locks, Unlocks;
    public static void LockConversation(Vector2 position) { Locks++; }
    public static void UnlockConversation() { Unlocks++; }
}
public class PlayerCommentInteractable { public Action OnInteractionBegan, OnInteractionFinished; }
public static class TextExtensions
{
    public static bool Contains(this string text, string part, bool caseInsensitive)
    { return text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }
}
public partial class GuidePastController : Component
{
    private Transform m_transform;
    private PlayerController m_guide, m_coop;
    private AIActor m_dog;
    public PlayerCommentInteractable TargetInteractable = new PlayerCommentInteractable();
    public Body DrWolfEnemyRigidbody;
    public int Dialogue, Triggers;
    public bool Initialized { get { return m_transform == transform && m_guide == GameManager.Instance.PrimaryPlayer
        && m_coop == (GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER ? GameManager.Instance.SecondaryPlayer : null)
        && m_dog == (m_guide.companions.Count > 0 ? Fixture.Dog : null); } }
    private void SetupCutscene() { Dialogue++; }
    private void HandleBossCutscene() { Dialogue++; TriggerBoss(); }
    private HealthHaver GetBoss() { return Fixture.Boss; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void TriggerBoss() { Triggers++; DrWolfEnemyRigidbody.enabled = true; Fixture.Boss.gameObject.SetActive(true); }
    public void Enter() { Fixture.Drain(Start()); }
}
public partial class ConvictPastController : Component
{
    public bool InstantBossFight;
    private bool m_hasStartedBossSequence;
    public Talker BaldoBossTalkDoer = new Talker();
    public NightclubCrowdController crowdController = new NightclubCrowdController();
    public void Enter() { Fixture.Drain(Start()); }
    public void Fight() { Fixture.Drain(HandleBossStart()); }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static EtgMultiplayerPlugin Instance;
        internal bool sessionStarted, IsClient;
        internal static void Install(Harmony harmony) { InstallPastCombatDirectorHooks(harmony); }
    }
}
public static class Fixture
{
    public static HealthHaver Boss;
    public static AIActor Dog = new AIActor();
    private static int checks;
    private static string role;
    public static void Drain(IEnumerator routine) { while (routine.MoveNext()) { } }
    private static void Check(bool ok, string message)
    {
        checks++;
        if (!ok) throw new InvalidOperationException(role + ": " + message);
    }
    private static void CheckRole(bool session, bool client)
    {
        role = session ? (client ? "client" : "host") : (client ? "disconnected-client" : "solo");
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = new EtgMultiplayer.EtgMultiplayerPlugin { sessionStarted = session, IsClient = client };
        bool owns = !session || !client;
        Boss = new HealthHaver { IsBoss = true };
        HealthHaver wolf = new HealthHaver { name = "DrWolf" };
        wolf.aiActor.ActorName = "Dr. Wolf";
        StaticReferenceManager.AllHealthHavers.Clear();
        StaticReferenceManager.AllHealthHavers.Add(wolf);
        StaticReferenceManager.AllHealthHavers.Add(Boss);
        StaticReferenceManager.AllEnemies.Clear();
        StaticReferenceManager.AllEnemies.Add(wolf.aiActor);
        GameManager.Instance = new GameManager { CurrentGameType = session ? GameManager.GameType.COOP_2_PLAYER : GameManager.GameType.SINGLE_PLAYER };
        if (!client) GameManager.Instance.PrimaryPlayer.companions.Add(Dog);
        GuidePastController guide = new GuidePastController { DrWolfEnemyRigidbody = wolf.specRigidbody };
        Pixelator.Fades = 0;
        guide.Enter();
        Check(guide.Initialized && Pixelator.Fades == 1, "guide initialization or fade lost");
        Check(wolf.aiActor.IsGone == owns && wolf.specRigidbody.CollideWithOthers != owns, "guide took wolf presence");
        Check(Boss.gameObject.active != owns && wolf.specRigidbody.enabled != owns, "guide took boss activation");
        guide.TargetInteractable.OnInteractionBegan();
        guide.TargetInteractable.OnInteractionFinished();
        Check(guide.Dialogue == 2 && guide.Triggers == (owns ? 1 : 0), "guide dialogue or combat trigger ownership");
        foreach (bool instant in new[] { true, false })
        {
            ObjectVisibilityManager.Enables = GenericIntroDoer.Intros = 0;
            PastCameraUtility.Locks = PastCameraUtility.Unlocks = 0;
            Boss.specRigidbody.Rebuilds = 0;
            ConvictPastController convict = new ConvictPastController { InstantBossFight = instant };
            convict.Enter();
            if (!instant) { convict.crowdController.OnPanic(); convict.Fight(); }
            Check(ObjectVisibilityManager.Enables == (owns ? 1 : 0) && GenericIntroDoer.Intros == (owns ? 1 : 0),
                instant ? "convict instant combat target" : "convict dialogue combat target");
            Check(Boss.specRigidbody.Rebuilds == (owns && !instant ? 1 : 0), "convict moved combat body");
            Check(!convict.BaldoBossTalkDoer.gameObject.active && convict.BaldoBossTalkDoer.Dialogue == (instant ? 0 : 1)
                && PastCameraUtility.Locks == PastCameraUtility.Unlocks && PastCameraUtility.Unlocks == (instant ? 0 : 1),
                "convict dialogue camera and talker handoff");
        }
    }
    public static int Main()
    {
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin.Install(new Harmony("etgm.test.past-combat-2145"));
            CheckRole(true, true);
            CheckRole(true, false);
            CheckRole(false, false);
            CheckRole(false, true);
            Console.WriteLine("PASS past combat directors checks=" + checks);
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL " + error.GetBaseException().Message); return 1; }
    }
}
