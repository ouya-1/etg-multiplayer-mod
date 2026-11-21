using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
        public static void Destroy(GameObject value) { value.destroyCalls++; }
    }
    public class GameObject : Object { public int destroyCalls; }
    public struct Vector3 { public static Vector3 zero; }
    public static class Mathf
    {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
    }
}
public class tk2dBaseSprite { public object Collection; public int spriteId; }
public class JournalData { public string GetPrimaryDisplayName() { return "gun"; } }
public class EncounterTrackable { public JournalData journalData = new JournalData(); }
public class Gun : UnityEngine.Object
{
    public int AdjustedMaxAmmo, ammo = 10, ClipCapacity = 6, calls, reloads;
    public bool CanGainAmmo = true;
    public void GainAmmo(int value) { ammo = Math.Min(AdjustedMaxAmmo, ammo + value); calls++; }
    public void ForceImmediateReload() { reloads++; }
    public T GetComponent<T>() where T : new() { return new T(); }
    public tk2dBaseSprite GetSprite() { return new tk2dBaseSprite(); }
}
public class Inventory { public List<Gun> AllGuns = new List<Gun>(); }
public class PlayerController
{
    public Inventory inventory = new Inventory();
    public Gun CurrentGun;
    public bool IsGhost;
    public int resets, effects;
    public void ResetTarnisherClipCapacity() { resets++; }
    public void PlayEffectOnActor(GameObject effect, Vector3 position) { effects++; }
}
public partial class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    private GameType gameType;
    public GameType CurrentGameType
    {
        [MethodImpl(MethodImplOptions.NoInlining)] get { return gameType; }
        set { gameType = value; }
    }
    public PlayerController PrimaryPlayer, SecondaryPlayer;
}
public class Notifications
{
    public void DoCustomNotification(string header, string body, object collection, int spriteId) { }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public bool BossHealthBarVisible;
    public Notifications notificationController = new Notifications();
}
public static class StringTableManager { public static string GetString(string key) { return key; } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject source) { } }
public class PickupObject
{
    public GameObject gameObject = new GameObject();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    protected bool m_isBeingEyedByRat;
    public virtual void Pickup(PlayerController player) { }
}
public partial class AmmoPickup : PickupObject
{
    public enum AmmoPickupMode { ONE_CLIP, FULL_AMMO, SPREAD_AMMO }
    public AmmoPickupMode mode;
    public float SpreadAmmoCurrentGunPercent = .5f, SpreadAmmoOtherGunsPercent = .2f;
    public GameObject pickupVFX = new GameObject();
    private bool m_pickedUp;
    public bool pickedUp { get { return m_pickedUp; } }
    private void GetRidOfMinimapIcon() { }
}
public static class UnclaimedSpreadAmmoTests
{
    private static int checks, failures;
    private static void Check(bool value, string label)
    {
        checks++;
        if (!value) failures++;
        Console.WriteLine((value ? "PASS " : "FAIL ") + label);
    }
    private static PlayerController Player()
    {
        PlayerController player = new PlayerController { CurrentGun = new Gun { AdjustedMaxAmmo = 103 } };
        player.inventory.AllGuns.Add(player.CurrentGun);
        player.inventory.AllGuns.Add(new Gun { AdjustedMaxAmmo = 57 });
        return player;
    }
    public static int Main()
    {
        foreach (GameManager.GameType type in Enum.GetValues(typeof(GameManager.GameType)))
                foreach (AmmoPickup.AmmoPickupMode mode in Enum.GetValues(typeof(AmmoPickup.AmmoPickupMode)))
                    foreach (bool secondary in new[] { false, true })
                    {
                        PlayerController winner = Player(), other = Player();
                        GameManager.Instance = new GameManager { CurrentGameType = type,
                            PrimaryPlayer = secondary ? other : winner, SecondaryPlayer = secondary ? winner : other };
                        AmmoPickup pickup = new AmmoPickup { mode = mode };
                        string label = type + " " + mode + " secondary=" + secondary + " ";
                        pickup.Pickup(winner);
                        int selected = mode == AmmoPickup.AmmoPickupMode.SPREAD_AMMO ? 62
                            : mode == AmmoPickup.AmmoPickupMode.FULL_AMMO ? 103 : 16;
                        int holstered = mode == AmmoPickup.AmmoPickupMode.SPREAD_AMMO ? 21 : 10;
                        bool nativeCoopBonus = type == GameManager.GameType.COOP_2_PLAYER
                            && mode == AmmoPickup.AmmoPickupMode.SPREAD_AMMO;
                        Check(winner.CurrentGun.ammo == selected && winner.inventory.AllGuns[1].ammo == holstered,
                            label + "winner retains native ammo amounts");
                        Check(other.CurrentGun.ammo == (nativeCoopBonus ? 30 : 10)
                            && other.inventory.AllGuns[1].ammo == (nativeCoopBonus ? 21 : 10)
                            && other.CurrentGun.reloads == (nativeCoopBonus ? 1 : 0), label + "only native local coop shares ammo");
                        pickup.Pickup(winner);
                        Check(winner.CurrentGun.calls == 1 && winner.CurrentGun.ammo == selected && pickup.pickedUp
                            && pickup.gameObject.destroyCalls == 1 && winner.effects == 1 && winner.resets == 1,
                            label + "native completion and duplicate pickup remain once");
                        Check(GameManager.Instance.CurrentGameType == type, label + "game type remains unchanged");
                    }
        Console.WriteLine("PERSONAL_AMMO checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
