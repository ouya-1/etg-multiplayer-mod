using System;
using System.Collections.Generic;
using UnityEngine;
using DragunIntroStream = EtgMultiplayer.EtgMultiplayerPlugin.DragunIntroStream;

namespace EtgMultiplayer
{
    internal static class DragunIntroTransportController
    {
        internal interface IPort
        {
            bool Ready(GameManager gm);
            bool Tombstone(int id);
            bool Matches(int id, AIActor actor);
            bool InRoom(int id, AIActor actor, Dungeonator.RoomHandler room, out string guid);
            bool Boss(int id, out AIActor actor);
            AIActor Prefab(string guid);
            bool YieldToDeathView();
            void Count(Counter c);
            void Fault(string text);
        }

        internal enum Counter { StreamsDropped, ApplySameSeq, ApplyActorMissing, ApplyRoomMiss, ApplyWrongActor, ApplyResourceMissing, ApplyThrew, ApplyOk, ScreenAmbient, ScreenFade }

        private const int DragunIntroMaxStreams = 32;
        private const float DragunIntroFreshSeconds = 0.35f;

        internal static bool ShouldAcceptDragunIntroForWorld(bool hasGameManager, bool isLoadingLevel,
            bool hasDungeon, bool hasFloorDescriptor, bool followingHostLoad,
            bool hasClientLoadingFloor, bool floorStandsHere)
        {
            if (!hasGameManager || isLoadingLevel || !hasDungeon) return false;
            if (hasFloorDescriptor && (followingHostLoad || hasClientLoadingFloor || !floorStandsHere))
                return false;
            return true;
        }

        internal static void Handle(IPort port, Dictionary<int, DragunIntroStream> dragunIntroStreams, byte[] data, byte revision)
        {
            if (data == null || !DragunIntroWire.Valid(data, revision)) return;
            GameManager gameManager = GameManager.Instance;
            if (!port.Ready(gameManager)) return;
            int id = BitConverter.ToUInt16(data, 12);
            if (port.Tombstone(id)) return;
            DragunIntroStream stream;
            if (!dragunIntroStreams.TryGetValue(id, out stream))
            {
                if (dragunIntroStreams.Count >= DragunIntroMaxStreams)
                {
                    port.Count(Counter.StreamsDropped);
                    return;
                }
                stream = new DragunIntroStream
                {
                    Assembler = new DragunIntroWire.Assembler((ushort)id),
                    World = null,
                };
                dragunIntroStreams[id] = stream;
            }
            // A closed owner is a retained tombstone: late chunks never revive it.
            if (stream.Closed) return;
            DragunIntroWire.Frame frame = stream.Assembler.Accept(data, revision);
            if (frame == null) return;
            stream.Frame = frame;
            stream.FreshUntil = Time.unscaledTime + DragunIntroFreshSeconds;
            if (frame.Ended)
            {
                stream.Closed = true;
                DisposeDragunIntroView(stream);
            }
        }

        internal static void Tick(IPort port, Dictionary<int, DragunIntroStream> dragunIntroStreams, List<int> remove)
        {
            if (dragunIntroStreams.Count == 0) return;
            GameManager gameManager = GameManager.Instance;
            foreach (KeyValuePair<int, DragunIntroStream> entry in dragunIntroStreams)
            {
                DragunIntroStream stream = entry.Value;
                if (stream.Closed) continue;
                bool leave = false;
                if (gameManager == null || gameManager.IsLoadingLevel || gameManager.Dungeon == null) leave = true;
                else if (stream.World != null && !object.ReferenceEquals(gameManager.Dungeon, stream.World)) leave = true;
                else if (stream.Room != null && gameManager.PrimaryPlayer != null
                    && !object.ReferenceEquals(gameManager.PrimaryPlayer.CurrentRoom, stream.Room)) leave = true;
                else if (port.Tombstone(entry.Key)) leave = true;
                else if (stream.Actor != null && !port.Matches(entry.Key, stream.Actor)) leave = true;
                if (leave)
                {
                    if (stream.World == null && stream.Actor == null)
                    {
                        // Stream never bound to a target-world Dragun actor: discard cleanly instead
                        // of leaving a permanent Closed tombstone that blocks the real target floor.
                        DisposeDragunIntroView(stream);
                        remove.Add(entry.Key);
                        continue;
                    }
                    // Retain the bound owner as a closed tombstone until world reset so a
                    // late chunk cannot resurrect it.
                    stream.Closed = true;
                    DisposeDragunIntroView(stream);
                    continue;
                }
                if (stream.Frame == null || stream.Frame.Ended) continue;
                if (Time.unscaledTime > stream.FreshUntil)
                {
                    DisposeDragunIntroView(stream);
                    continue;
                }
                TryApplyDragunIntroFrame(port, entry.Key, stream);
            }
            if (remove.Count > 0)
            {
                for (int i = 0; i < remove.Count; i++)
                    dragunIntroStreams.Remove(remove[i]);
                remove.Clear();
            }
        }

        internal static void DisposeDragunIntroView(DragunIntroStream stream)
        {
            if (stream.View != null)
            {
                stream.View.Dispose();
                stream.View = null;
            }
            if (stream.Closed)
            {
                stream.World = null;
                stream.Room = null;
                stream.Actor = null;
            }
        }

        private static bool TryApplyDragunIntroFrame(IPort port, int id, DragunIntroStream stream)
        {
            if (stream.Closed || stream.Frame == null || stream.Frame.Ended
                || Time.unscaledTime > stream.FreshUntil || port.Tombstone(id)) return false;
            // The counter sits on its own line so the existing mutation target
            // (`if (stream.LastDrawnSequence == stream.Frame.Sequence) return false;`) stays
            // byte-identical in tests/test_dragun_intro_transport.ps1.
            if (stream.LastDrawnSequence == stream.Frame.Sequence) port.Count(Counter.ApplySameSeq);
            if (stream.LastDrawnSequence == stream.Frame.Sequence) return false;
            AIActor actor;
            if (!port.Boss(id, out actor) || actor == null) { port.Count(Counter.ApplyActorMissing); return false; }
            if (actor.GetComponent<DraGunIntroDoer>() == null && actor.GetComponent<DraGunController>() == null) { port.Count(Counter.ApplyActorMissing); return false; }
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.PrimaryPlayer == null) return false;
            string guid;
            if (!port.InRoom(id, actor, gameManager.PrimaryPlayer.CurrentRoom, out guid))
            { port.Count(Counter.ApplyRoomMiss); return false; }
            // Reject actor replacement: the lane binds to one actor instance.
            if (stream.Actor == null) stream.Actor = actor;
            else if (!object.ReferenceEquals(stream.Actor, actor))
            {
                stream.Closed = true;
                DisposeDragunIntroView(stream);
                port.Count(Counter.ApplyWrongActor);
                return false;
            }
            if (stream.World == null) stream.World = gameManager.Dungeon;
            if (stream.Room == null) stream.Room = gameManager.PrimaryPlayer.CurrentRoom;
            if (stream.View == null)
            {
                AIActor prefab = port.Prefab(guid);
                if (prefab == null) { port.Count(Counter.ApplyResourceMissing); return false; }
                DragunIntroResources resources = null;
                // An authored-resource refusal is not a reason to drop the near-death screen state:
                // Ambient/Fade are host-state snapshots that need no resources. The view is built
                // either way and skips only the parts it cannot resolve.
                try { resources = new DragunIntroResources(prefab); }
                catch (InvalidOperationException) { port.Count(Counter.ApplyResourceMissing); }
                stream.View = new DragunIntroVisual(stream.Frame.Enemy, resources);
                // #318/room-customAmbient: the visual owns no actor, and the native consumer of
                // `usesCustomAmbient` reads the per-room prototype, so the room comes from here.
                stream.View.CurrentRoom = stream.Room;
                // #92 G1: the authoritative 0xAF death view owns Pixelator during the death
                // sequence; the near-death lane yields instead of fighting it for the fade.
                stream.View.YieldToDeathView = port.YieldToDeathView;
            }
            try
            {
                stream.View.Apply(stream.Frame, assembled: true);
            }
            catch (Exception error)
            {
                stream.Closed = true;
                DisposeDragunIntroView(stream);
                port.Count(Counter.ApplyThrew);
                port.Fault("dragun-intro apply threw: " + error.Message);
                return false;
            }
            stream.LastDrawnSequence = stream.Frame.Sequence;
            port.Count(Counter.ApplyOk);
            for (int i = 0; i < stream.Frame.Parts.Length; i++)
            {
                if (stream.Frame.Parts[i].Kind == DragunIntroWire.KindAmbient) port.Count(Counter.ScreenAmbient);
                else if (stream.Frame.Parts[i].Kind == DragunIntroWire.KindFade) port.Count(Counter.ScreenFade);
            }
            return true;
        }
    }
}
