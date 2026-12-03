using System;

struct Color { public int value; public static Color white { get { return new Color { value = 1 }; } } }
struct Vector2 { public static Vector2 zero; }
static class Mathf
{
    public static float Max(float a, float b) { return Math.Max(a, b); }
    public static float Min(float a, float b) { return Math.Min(a, b); }
}
enum PlayerInputState { NoInput, AllInput }
class HealthHaver
{
    public bool PreventAllDamage, IsVulnerable;
    public float Armor, health;
    public float GetMaxHealth() { return 6; }
    public void ForceSetCurrentHealth(float value) { health = value; }
    public void TriggerInvulnerabilityPeriod(float seconds) { }
}
class Body
{
    public bool CollideWithOthers;
    public Vector2 Velocity;
    public void Reinitialize() { }
}
class Sprite { public Color color; }
class Animator { public void Stop() { } }
class Knockback { public void SetImmobile(bool value, string reason) { } }
class PlayerController
{
    public int id;
    public int GetInstanceID() { return id; }
    public bool ForceZeroHealthState;
    public PlayerInputState CurrentInputState;
    public HealthHaver healthHaver = new HealthHaver();
    public Body specRigidbody = new Body();
    public Sprite sprite = new Sprite();
    public Animator spriteAnimator = new Animator();
    public Knockback knockbackDoer = new Knockback();
    public void ClearInputOverride(string reason) { }
    public void ToggleGunRenderers(bool value, string reason) { }
    public void ToggleHandRenderers(bool value, string reason) { }
}
class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
class Vitals { public int sequence; }
class Harness
{
    PlayerController coopProtectedPlayer;
    int coopProtectedPlayerId;
    bool coopSavedPreventDamage, coopSavedCollisions, localDowned = true;
    Color coopSavedColor;
    Vitals localVitals = new Vitals();
    float vitalsSendTimer;
    const string CoopDownInput = "down", CoopResultsInput = "results";
    System.Collections.IEnumerator cookieRevival;
    void StopCoroutine(System.Collections.IEnumerator routine)
    {
        throw new NotSupportedException("Cookie revival is outside this ownership fixture.");
    }
    void ClearCookieRevival() { if (cookieRevival != null) { StopCoroutine(cookieRevival); ((IDisposable)cookieRevival).Dispose(); cookieRevival = null; } }
    // SOURCE_METHODS
    static int checks;
    static void Check(bool condition, string label)
    {
        if (!condition) { Console.WriteLine("FAIL: " + label); Environment.Exit(1); }
        checks++;
    }
    static PlayerController Player(int id, bool immune, bool collisions, int color)
    {
        PlayerController p = new PlayerController { id = id };
        p.healthHaver.PreventAllDamage = immune;
        p.specRigidbody.CollideWithOthers = collisions;
        p.sprite.color = new Color { value = color };
        return p;
    }
    static void Main()
    {
        Harness h = new Harness();
        PlayerController old = Player(1, true, false, 3);
        h.ProtectCoopPlayer(old);
        PlayerController replacement = Player(2, false, true, 7);
        h.coopProtectedPlayer = null;
        GameManager.Instance.PrimaryPlayer = replacement;
        h.RestoreCoopPlayer(true);
        Check(replacement.specRigidbody.CollideWithOthers, "replacement retains its own collision state");
        Check(!replacement.healthHaver.PreventAllDamage, "replacement does not inherit old immunity");
        Check(replacement.sprite.color.value == 7, "replacement retains its own color");
        Check(!h.localDowned && replacement.healthHaver.health == 1, "replacement still completes revival");
        Check(h.coopProtectedPlayerId == 0, "completed revival clears snapshot owner");

        h = new Harness();
        old = Player(3, false, true, 9);
        h.ProtectCoopPlayer(old);
        old.healthHaver.PreventAllDamage = true;
        old.specRigidbody.CollideWithOthers = false;
        old.sprite.color = new Color { value = 0 };
        h.coopProtectedPlayer = null;
        GameManager.Instance.PrimaryPlayer = old;
        h.RestoreCoopPlayer(true);
        Check(old.specRigidbody.CollideWithOthers, "same player fallback restores collisions");
        Check(!old.healthHaver.PreventAllDamage, "same player fallback restores immunity");
        Check(old.sprite.color.value == 9, "same player fallback restores color");

        h = new Harness();
        old = Player(4, false, true, 5);
        h.ProtectCoopPlayer(old);
        old.specRigidbody.CollideWithOthers = false;
        h.RestoreCoopPlayer(false);
        Check(old.specRigidbody.CollideWithOthers, "direct protected reference restores snapshot");
        Check(old.healthHaver.health == 0, "non healing restore does not heal");

        h = new Harness();
        replacement = Player(5, true, true, 11);
        GameManager.Instance.PrimaryPlayer = replacement;
        h.RestoreCoopPlayer(true);
        Check(replacement.specRigidbody.CollideWithOthers && replacement.healthHaver.PreventAllDamage
            && replacement.sprite.color.value == 11, "missing snapshot does not apply default fields");

        h = new Harness();
        h.ProtectCoopPlayer(old);
        h.coopProtectedPlayer = null;
        GameManager.Instance.PrimaryPlayer = null;
        h.RestoreCoopPlayer(true);
        Check(h.localDowned && h.localVitals.sequence == 0, "missing player keeps revival pending");
        Console.WriteLine("REVIVAL-SNAPSHOT checks=" + checks + " failures=0 nativeUnityExecution=false");
    }
}
