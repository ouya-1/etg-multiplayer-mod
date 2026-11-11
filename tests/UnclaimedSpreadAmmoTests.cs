using System;
using System.Collections.Generic;
namespace EtgMultiplayer
{
    public static class Mathf { public static int FloorToInt(float value) { return (int)Math.Floor(value); } }
    public class Gun
    {
        public int AdjustedMaxAmmo = 100, ammo, calls, reloads;
        public void GainAmmo(int value) { ammo += value; calls++; }
        public void ForceImmediateReload() { reloads++; }
    }
    public class Inventory { public List<Gun> AllGuns = new List<Gun>(); }
    public class PlayerController { public Inventory inventory = new Inventory(); public Gun CurrentGun; public bool IsGhost; }
    public class GameManager
    {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    public class AmmoPickup { public float SpreadAmmoOtherGunsPercent = 0.2f; }
    public static class PickupObjectDatabase { public static object source = new AmmoPickup(); public static object GetById(int id) { return source; } }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PickupState { public int kind = 4, uses = 2, pickupId = 600; }
        private long spreadAmmoTeammateApplies, spreadAmmoGunsRefilled;
        private void LogBoth(string text) { }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++; if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        }
        public static int Main()
        {
            foreach (int slot in new[] { 0, 1, 2, 3, 255 })
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Gun gun = new Gun();
                PlayerController player = new PlayerController { CurrentGun = gun };
                player.inventory.AllGuns.Add(gun);
                GameManager.Instance.PrimaryPlayer = player;
                plugin.ApplySpreadAmmoToTeammate(new PickupState(), slot);
                int expected = slot == 255 ? 0 : 20;
                Check(gun.ammo == expected, "winner " + slot + " ammo amount");
                Check(gun.reloads == (slot == 255 ? 0 : 1) && plugin.spreadAmmoTeammateApplies == (slot == 255 ? 0 : 1),
                    "winner " + slot + " reload and accounting");
            }
            EtgMultiplayerPlugin other = new EtgMultiplayerPlugin();
            Gun current = new Gun();
            GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentGun = current };
            GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Add(current);
            other.ApplySpreadAmmoToTeammate(new PickupState { uses = 1 }, 1);
            Check(current.calls == 0, "ordinary ammo grants no teammate bonus");
            GameManager.Instance.PrimaryPlayer.IsGhost = true;
            other.ApplySpreadAmmoToTeammate(new PickupState(), 1);
            Check(current.calls == 0, "ghost remains excluded");
            Console.WriteLine("SPREAD-AMMO checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
