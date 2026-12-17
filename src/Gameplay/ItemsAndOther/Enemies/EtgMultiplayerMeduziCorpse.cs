using System.Collections.Generic;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<MeduziDeathController, ushort> meduziCorpseOwners =
            new Dictionary<MeduziDeathController, ushort>();
        private readonly Queue<ushort> meduziCorpseOutbound = new Queue<ushort>();
        private readonly HashSet<ushort> meduziCorpseTerminals = new HashSet<ushort>();

        private void InstallMeduziCorpseHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(MeduziDeathController), "OnBossDeath"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziCorpseDeathPrefix"));
            harmony.Patch(AccessTools.Method(typeof(MeduziDeathController), "Shatter"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziCorpseShatterPostfix"));
        }

        public static void MeduziCorpseDeathPrefix(MeduziDeathController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient) return;
            int id;
            if (plugin.TryFindEnemyActor(__instance.aiActor, out id))
                plugin.meduziCorpseOwners[__instance] = (ushort)id;
        }

        public static void MeduziCorpseShatterPostfix(MeduziDeathController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || !plugin.sessionStarted || plugin.IsClient) return;
            ushort id;
            if (!plugin.meduziCorpseOwners.TryGetValue(__instance, out id)) return;
            plugin.meduziCorpseOwners.Remove(__instance);
            plugin.meduziCorpseTerminals.Add(id);
            plugin.meduziCorpseOutbound.Enqueue(id);
        }

        private void FlushMeduziCorpseTerminals()
        {
            while (meduziCorpseOutbound.Count != 0)
                BroadcastWorldPacket(MeduziCorpseWire.Build(ProtocolRevision, meduziCorpseOutbound.Dequeue()));
        }

        private void HandleMeduziCorpseTerminal(ushort id)
        {
            meduziCorpseTerminals.Add(id);
        }

        private void ReplayMeduziCorpseTerminals(PeerHandle target)
        {
            foreach (ushort id in meduziCorpseTerminals)
                SendWorldPacket(MeduziCorpseWire.Build(ProtocolRevision, id), target);
        }

        private void ClearMeduziCorpses()
        {
            meduziCorpseOwners.Clear();
            meduziCorpseOutbound.Clear();
            meduziCorpseTerminals.Clear();
        }
    }
}
