using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo SellPitExploded = typeof(SellCellController).GetField("m_isExploded");
        private bool EnvironmentReplayAllowed() { return true; }

        private static SellCellController PrepareSellPit(bool sellerAvailable)
        {
            GameManager.Instance = new GameManager();
            GameManager.Instance.Dungeon.data.cell.fallingPrevented = true;
            UnityEngine.Object.effects = 0;
            SellCellController seller = new GameObject().Add<SellCellController>();
            seller.transform.position = new Vector3(10, 10, 0);
            GameObject.sellObject = sellerAvailable ? seller.gameObject : null;
            return seller;
        }

        private static bool SellPitMatches(SellCellController seller, bool open)
        {
            if ((seller.CellTopSprite.CurrentSprite.name == seller.ExplodedSellSpriteName) != open) return false;
            DungeonData data = GameManager.Instance.Dungeon.data;
            for (int horizontal = 11; horizontal < 13; horizontal++)
                for (int vertical = 10; vertical < 13; vertical++)
                    if (data[horizontal, vertical].fallingPrevented == open) return false;
            return data[10, 10].fallingPrevented;
        }

        private static byte[] SellPitPacket(SellCellController seller, uint revision, float phase, byte type)
        {
            byte[] packet = new byte[EnvironmentPacketSize];
            packet[4] = type;
            if (type == MsgSellControl) packet[6] = SellPitStage;
            packet[24] = EnvironmentTriggered;
            packet[25] = EnvironmentSellPit;
            BitConverter.GetBytes(EnvironmentId(EnvironmentSellPit, seller)).CopyTo(packet, 8);
            BitConverter.GetBytes(revision).CopyTo(packet, 12);
            BitConverter.GetBytes(seller.transform.position.x).CopyTo(packet, 16);
            BitConverter.GetBytes(seller.transform.position.y).CopyTo(packet, 20);
            BitConverter.GetBytes(phase).CopyTo(packet, 28);
            return packet;
        }

        public static string[] RunSellPitReplayTests()
        {
            int checks = 0;
            var failures = new List<string>();
            Action<bool, string> check = delegate(bool condition, string name)
            {
                checks++;
                if (!condition) failures.Add(name);
                Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            };

            var client = new EtgMultiplayerPlugin();
            SellCellController seller = PrepareSellPit(false);
            int id = EnvironmentId(EnvironmentSellPit, seller);
            byte[] liveTerminal = SellPitPacket(seller, 3, 3f, MsgSellControl);
            client.HandleSellPitState(liveTerminal);
            EnvironmentState pending = client.environmentStates[id];
            check(!pending.terminalTrigger && SellPitMatches(seller, false) && UnityEngine.Object.effects == 0,
                "live-terminal-waits-for-seller");

            GameObject.sellObject = seller.gameObject;
            client.ApplySellPitState(pending);
            check(pending.terminalTrigger && SellPitMatches(seller, true), "delayed-live-terminal-opens-pit");
            int effectsAfterTerminal = UnityEngine.Object.effects;
            check(effectsAfterTerminal == 1, "delayed-live-terminal-plays-missed-blast");

            client.HandleSellPitState(SellPitPacket(seller, 2, 2f, MsgSellControl));
            check(client.environmentStates[id] == pending && SellPitMatches(seller, true) && UnityEngine.Object.effects == effectsAfterTerminal,
                "stale-stage-two-does-not-regress-terminal");
            client.HandleSellPitState(liveTerminal);
            check(client.environmentStates[id] == pending && UnityEngine.Object.effects == effectsAfterTerminal,
                "duplicate-live-terminal-is-ignored");
            client.ApplySellPitState(pending);
            check(SellPitMatches(seller, true) && UnityEngine.Object.effects == effectsAfterTerminal,
                "reapplying-live-terminal-does-not-repeat-blast");

            client = new EtgMultiplayerPlugin();
            seller = PrepareSellPit(false);
            byte[] snapshot = SellPitPacket(seller, 3, 3f, MsgEnvironmentState);
            client.HandleSellPitState(snapshot);
            pending = client.environmentStates[EnvironmentId(EnvironmentSellPit, seller)];
            check(!pending.terminalTrigger && SellPitMatches(seller, false) && UnityEngine.Object.effects == 0,
                "reconnect-snapshot-waits-for-seller");
            GameObject.sellObject = seller.gameObject;
            client.ApplySellPitState(pending);
            check(pending.terminalTrigger && SellPitMatches(seller, true) && UnityEngine.Object.effects == 0,
                "reconnect-snapshot-opens-pit-without-blast");

            foreach (bool isSnapshot in new[] { true, false })
            {
                client = new EtgMultiplayerPlugin();
                seller = PrepareSellPit(true);
                id = EnvironmentId(EnvironmentSellPit, seller);
                string scenario = isSnapshot ? "reconnect-with-phase-one" : "live-interrupted-opening";
                client.HandleSellPitState(SellPitPacket(seller, 1, 1f, MsgSellControl));
                pending = client.environmentStates[id];
                check(pending.terminalTrigger && pending.hitPoints == 1f && SellPitMatches(seller, false) && UnityEngine.Object.effects == 0,
                    scenario + "-starts-with-applied-phase-one");

                uint revision = isSnapshot ? 3u : 2u;
                client.HandleSellPitState(SellPitPacket(seller, revision, 3f, isSnapshot ? MsgEnvironmentState : MsgSellControl));
                pending = client.environmentStates[id];
                check(pending.terminalTrigger && pending.revision == revision && SellPitMatches(seller, true), scenario + "-opens-pit");
                check(UnityEngine.Object.effects == 0, scenario + "-does-not-blast");
            }

            client = new EtgMultiplayerPlugin();
            seller = PrepareSellPit(true);
            client.HandleSellPitState(SellPitPacket(seller, 2, 2f, MsgSellControl));
            check(SellPitMatches(seller, false) && UnityEngine.Object.effects == 1, "normal-stage-two-blasts-before-opening");
            client.HandleSellPitState(SellPitPacket(seller, 3, 3f, MsgSellControl));
            check(SellPitMatches(seller, true) && UnityEngine.Object.effects == 1, "normal-stage-three-opens-without-second-blast");

            Console.WriteLine("SELL-PIT REPLAY checks={0} failures={1} nativeUnityExecution=false", checks, failures.Count);
            return failures.ToArray();
        }
    }
}
