using System;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted = true;
        int saves;
        static class AccessTools
        {
            public static FieldInfo Field(Type owner, string name)
            {
                return owner.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            }
        }
        public class PileOfDarkSoulsPickup
        {
            public int TargetPlayerID;
            private bool m_pickedUp;
            public bool PickedUp { get { return m_pickedUp; } set { m_pickedUp = value; } }
        }
        public class PassiveItem
        {
            readonly int id;
            public PassiveItem(int id) { this.id = id; }
            public int GetInstanceID() { return id; }
        }
        public class DebrisObject { }
        public class PlayerController
        {
            public int PlayerIDX;
            public Func<PassiveItem, DebrisObject> drop;
            public DebrisObject DropPassiveItem(PassiveItem item) { return drop(item); }
        }
        class GameManager
        {
            public static readonly GameManager Instance = new GameManager();
            public readonly PlayerController PrimaryPlayer = new PlayerController { PlayerIDX = 1 };
        }
        static void Check(bool condition, string scenario)
        {
            if (!condition) throw new InvalidOperationException(scenario);
        }
        bool PersistClientRecovery()
        {
            Check(!gunSoulRecoveryPickupActive && !droppingGunSoulIntoPile, "saved mid-transfer");
            saves++;
            return true;
        }

        void RejectPickup(PileOfDarkSoulsPickup pile, PlayerController player, string scenario)
        {
            bool state;
            GunSoulRecoveryPickupPrefix(pile, player, out state);
            Check(!state && !gunSoulRecoveryPickupActive, scenario);
            GunSoulRecoveryPickupPostfix(state);
            Check(GunSoulRecoveryPickupFinished(null, state) == null && !gunSoulRecoveryPickupActive && saves == 0,
                scenario + ": rejected pickup persisted");
        }

        void Pickup(PlayerController primary)
        {
            var pile = new PileOfDarkSoulsPickup { TargetPlayerID = 2 };
            RejectPickup(pile, primary, "other player's pile");
            RejectPickup(pile, new PlayerController { PlayerIDX = 2 }, "matching non-primary player");
            pile.TargetPlayerID = primary.PlayerIDX;
            pile.PickedUp = true;
            RejectPickup(pile, primary, "already collected");
            pile.PickedUp = false;
            sessionStarted = false;
            RejectPickup(pile, primary, "inactive session");
            sessionStarted = true;

            bool state;
            GunSoulRecoveryPickupPrefix(pile, primary, out state);
            Check(state && gunSoulRecoveryPickupActive && saves == 0, "owner transfer did not start");
            bool rejected;
            GunSoulRecoveryPickupPrefix(pile, new PlayerController { PlayerIDX = primary.PlayerIDX }, out rejected);
            Check(!rejected, "same slot does not grant ownership to another player object");
            GunSoulRecoveryPickupPostfix(rejected);
            GunSoulRecoveryPickupFinished(null, rejected);
            Check(gunSoulRecoveryPickupActive && saves == 0, "rejected pickup released the owner's active transfer");
            var failure = new ApplicationException("native pickup");
            Check(GunSoulRecoveryPickupFinished(failure, state) == failure && !gunSoulRecoveryPickupActive && saves == 0,
                "failed pickup must clear transfer, preserve exception and not persist");

            GunSoulRecoveryPickupPrefix(pile, primary, out state);
            Check(state && gunSoulRecoveryPickupActive, "owner retry after failed pickup");
            GunSoulRecoveryPickupPostfix(state);
            Check(!gunSoulRecoveryPickupActive && saves == 1, "successful pickup must persist once after release");
            Check(GunSoulRecoveryPickupFinished(null, state) == null && !gunSoulRecoveryPickupActive && saves == 1,
                "finalizer repeated pickup persistence");
        }

        void Drop(PlayerController primary)
        {
            var item = new PassiveItem(27);
            retiredPickupObjects.Add(27);
            retiredPickupObjects.Add(91);
            int calls = 0;
            Func<DebrisObject> outcome = () => null;
            primary.drop = actual => {
                calls++;
                Check(actual == item && droppingGunSoulIntoPile && retiredPickupObjects.Contains(27),
                    "native drop requires original item, active transfer and retirement until success");
                return outcome();
            };
            Check(DropGunSoulIntoPile(primary, item) == null && calls == 1 && !droppingGunSoulIntoPile
                && retiredPickupObjects.SetEquals(new[] { 27, 91 }), "null drop must keep retirement");

            var failure = new ApplicationException("native drop");
            outcome = () => { throw failure; };
            Exception caught = null;
            try { DropGunSoulIntoPile(primary, item); }
            catch (ApplicationException error) { caught = error; }
            Check(caught == failure && calls == 2 && !droppingGunSoulIntoPile && retiredPickupObjects.SetEquals(new[] { 27, 91 }),
                "failed drop must propagate, restore flag and preserve retirement");

            var debris = new DebrisObject();
            outcome = () => debris;
            Check(DropGunSoulIntoPile(primary, item) == debris && calls == 3 && !droppingGunSoulIntoPile
                && retiredPickupObjects.SetEquals(new[] { 91 }), "successful retry releases only the dropped item");
            sessionStarted = false;
            retiredPickupObjects.Add(27);
            primary.drop = actual => {
                calls++;
                Check(actual == item && !droppingGunSoulIntoPile, "inactive session set transfer flag");
                return debris;
            };
            Check(DropGunSoulIntoPile(primary, item) == debris && calls == 4 && retiredPickupObjects.Contains(27),
                "inactive session must leave native drop untouched");
        }

        public static void RunGunSoulPileTests()
        {
            Instance = new EtgMultiplayerPlugin();
            Instance.Pickup(GameManager.Instance.PrimaryPlayer);
            Instance.Drop(GameManager.Instance.PrimaryPlayer);
        }
    }
}
