using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    partial class EtgMultiplayerPlugin
    {
        public static int R8RemoveLifetimeCases()
        {
            RemoveOrderCases();
            foreach (bool replay in new bool[] { false, true })
            {
                foreach (bool finite in new bool[] { false, true })
                {
                    EtgMultiplayerPlugin client = Client();
                    DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
                    manager.goopDefinition.usesLifespan = finite;
                    manager.goopDefinition.lifespan = 2f;
                    manager.goopDefinition.fadePeriod = 1f;
                    BraveTime.scaledTime = 10f;
                    EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                    host.hosting = true;
                    host.goopDefinitions.Add(manager.goopDefinition);
                    GoopRecordCell(host, manager, GoopWire.OpAddCell, 1, 1, 0f);
                    client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 0, 1, 1, false));
                    Check(manager.Exists && client.appliedGoopOpPrefix == 1,
                        "R8 setup existing native terrain finite=" + finite + " replay=" + replay);
                    GoopRecord(host, manager, GoopWire.OpRemoveCircle, 1, 1, 2, 0, 0,
                        GoopWire.SourceCauseNone, false);
                    BraveTime.scaledTime = 14f;
                    byte[] delayed = host.BuildGoopOps(host.goopJournal, 1, 1, 2, replay);
                    uint sequence;
                    List<GoopOpWire> decoded;
                    GoopWireError error;
                    bool readable = GoopWire.TryReadOps(delayed, ProtocolRevision, 1,
                        out sequence, out decoded, out error);
                    Check(readable && decoded.Count == 1
                        && decoded[0].remainingTicks == GoopWire.EternalRemainingTicks,
                        "R8 delayed circle removal remains event finite=" + finite + " replay=" + replay);
                    client.ReceiveAndDrain(delayed);
                    Check(manager.Calls.Count == 2 && manager.Calls[1] == GoopWire.OpRemoveCircle
                        && !manager.Exists && manager.Cells.Count == 0,
                        "R8 delayed circle removal enters native boundary finite=" + finite + " replay=" + replay);
                    Check(client.appliedGoopOpPrefix == 2 && client.goopUnresolvedOpIds.Count == 0
                        && client.goopExpiredDistinctIds == 0,
                        "R8 removal is applied rather than expired-settled finite=" + finite + " replay=" + replay);
                    int nativeCalls = manager.Calls.Count;
                    client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 1, 1, 3, true));
                    Check(manager.Calls.Count == nativeCalls && client.goopReplayDuplicates == 1,
                        "R8 delayed circle removal stays deduplicated finite=" + finite + " replay=" + replay);
                    GoopRecordCell(host, manager, GoopWire.OpAddCell, 1, 1, 0f);
                    client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 2, 1, 4, false));
                    Check(manager.Exists && client.appliedGoopOpPrefix == 3,
                        "R8 legitimate later creation remains usable finite=" + finite + " replay=" + replay);
                }
            }
            foreach (byte kind in new byte[] { GoopWire.OpCircle, GoopWire.OpRing,
                GoopWire.OpLine, GoopWire.OpRect })
            {
                EtgMultiplayerPlugin client = Client();
                DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.Current;
                manager.goopDefinition.usesLifespan = true;
                manager.goopDefinition.lifespan = 2f;
                manager.goopDefinition.fadePeriod = 1f;
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
                host.hosting = true;
                host.goopDefinitions.Add(manager.goopDefinition);
                BraveTime.scaledTime = 10f;
                GoopRecord(host, manager, kind, 1, 1, 2, kind == GoopWire.OpRing ? 3 : 2, 1,
                    GoopWire.SourceCauseNone, false);
                BraveTime.scaledTime = 14f;
                client.ReceiveAndDrain(host.BuildGoopOps(host.goopJournal, 0, 1, 1, true));
                Check(manager.Calls.Count == 0 && client.appliedGoopOpPrefix == 1
                    && client.goopExpiredDistinctIds == 1,
                    "R8 expired creation still settles without resurrection kind=" + kind);
            }
            BraveTime.scaledTime = null;
            Console.WriteLine("R8_GOOP_REMOVE_LIFETIME checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }

    public static class R8TransportRemoveLifetimeEntry
    {
        public static int Main()
        {
            return EtgMultiplayerPlugin.R8RemoveLifetimeCases();
        }
    }
}
