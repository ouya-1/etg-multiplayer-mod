using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        static EtgMultiplayerPlugin Instance;
        bool IsClient, hosting;
        class Difficulty { public byte ChallengeMode; }
        readonly Difficulty lobbyDifficulty = new Difficulty();
        class GameManager
        {
            public static readonly GameManager Instance = new GameManager();
            public bool IsFoyer = true;
        }
        class GameUIRoot
        {
            public static readonly GameUIRoot Instance = new GameUIRoot();
            public readonly Notifications notificationController = new Notifications();
        }
        class Notifications
        {
            public readonly List<string> messages = new List<string>();
            public void DoCustomNotification(string title, string message, object icon, int index)
            {
                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(message))
                    throw new InvalidOperationException("missing lobby payment explanation");
                messages.Add(message);
            }
        }
        public class OwnerObject { public string name; }
        public class State { public string Name; }
        public class Machine
        {
            public string Name;
            public readonly List<string> events = new List<string>();
            public void Event(string name) { events.Add(name); }
        }
        public class TakeConsumable
        {
            public readonly OwnerObject Owner = new OwnerObject();
            public readonly State State = new State();
            public readonly Machine Fsm = new Machine();
            public int credits = 10;
            public void OnEnter() { credits--; }
        }

        static string Enter(bool restart, string owner = "NPC_Daisuke", string machine = "Foyer FSM", string state = "Take Metas")
        {
            var payment = new TakeConsumable();
            payment.Owner.name = owner;
            payment.Fsm.Name = machine;
            payment.State.Name = state;
            var messages = GameUIRoot.Instance.notificationController.messages;
            messages.Clear();
            if (NpcDaisukePaymentPrefix(payment)) payment.OnEnter();
            var events = payment.Fsm.events;
            bool valid = restart
                ? payment.credits == 10 && events.Count == 1 && events[0] == "RESTART" && messages.Count == 1
                : payment.credits == 9 && events.Count == 0 && messages.Count == 0;
            if (!valid) throw new InvalidOperationException(owner + "/" + machine + "/" + state
                + " expected restart=" + restart + ", credits=" + payment.credits + ", events=" + string.Join(",", events)
                + ", notifications=" + messages.Count);
            return restart ? messages[0] : null;
        }

        public static void RunDaisukePaymentTests()
        {
            Instance = null;
            Enter(false);
            Instance = new EtgMultiplayerPlugin();
            Enter(false);
            foreach (string owner in new[] { "NPC_Daisuke", "NPC_Daisuke(Clone)" })
            foreach (string state in new[] { "Take Metas", "Take Metas 2" })
            {
                Instance.IsClient = true;
                Instance.hosting = false;
                Instance.lobbyDifficulty.ChallengeMode = 0;
                string clientMessage = Enter(true, owner, state: state);
                Instance.IsClient = false;
                Instance.hosting = true;
                Enter(false, owner, state: state);
                Instance.lobbyDifficulty.ChallengeMode = 1;
                string hostMessage = Enter(true, owner, state: state);
                if (clientMessage == hostMessage) throw new InvalidOperationException("host and client payment guidance conflated");
            }
            foreach (bool client in new[] { true, false })
            {
                Instance.IsClient = client;
                Instance.hosting = !client;
                Instance.lobbyDifficulty.ChallengeMode = 2;
                Enter(true);
                Enter(false, owner: "NPC_Other");
                Enter(false, machine: "Dungeon FSM");
                Enter(false, state: "Take Metas 3");
                GameManager.Instance.IsFoyer = false;
                Enter(false);
                GameManager.Instance.IsFoyer = true;
            }
        }
    }
}
