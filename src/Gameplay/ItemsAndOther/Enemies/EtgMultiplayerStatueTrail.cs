using System;
using System.Collections.Generic;
using Owner = EtgMultiplayer.EtgMultiplayerPlugin.StatueTrailOwner;
using View = EtgMultiplayer.EtgMultiplayerPlugin.StatueTrailView;
using Assembler = EtgMultiplayer.EtgMultiplayerPlugin.StatueTrailAssembler;
using Tail = EtgMultiplayer.EtgMultiplayerPlugin.StatueTrailTailState;

namespace EtgMultiplayer
{
    // Statue-eye COMBAT trail replay (r87, WORLD-point revision).
    // BossStatueController.LevelUpCR swaps in CurrentLevel.EyeTrailVFX after a
    // level-up: a GameObject whose only children are Transform + TrailRenderer (no
    // script, no collider).  The intro sprite glow (the blue eyes) is a completely
    // separate authored VFX and stays in EtgMultiplayerStatueEye.cs; this file only
    // reproduces the red combat trails.
    //
    // The authority samples each *live* TrailRenderer with the real Unity API -
    // TrailRenderer.GetPositions(Vector3[]) - and ships the WORLD-space point history
    // plus the authored width/colour-application parameters and material name.  The
    // client draws those exact world points on a FRESH pure LineRenderer
    // (SetPositions + useWorldSpace = true) using the exact authored widthCurve /
    // colour gradient / material / alignment / texture mode / caps / corners.  No
    // root offset is applied to the world points, so there is no double -20 depth.
    // No native AI, damage, reward or controller runs on the client: only the
    // LineRenderer's own geometry properties are touched.
    //
    // A snapshot is split into bounded chunks (StatueTrailWire.Encode) and drawn only
    // once every chunk has arrived, so a partial snapshot is never shown.
    internal static class StatueTrailFlow
    {

        internal static Owner GetOwner(Dictionary<int, Owner> owners, int id, AIActor actor, BossStatueController statue)
        {
            Owner owner;
            bool known = owners.TryGetValue(id, out owner);
            if (known && owner.actor == actor) return owner;
            if (!known && owners.Count >= StatueTrailWire.MaxOwners) return null;
            owner = new Owner { actor = actor, statue = statue };
            owners[id] = owner;
            return owner;
        }

        internal static View GetView(Dictionary<int, View> views, int id, AIActor actor, byte level)
        {
            View view;
            if (!views.TryGetValue(id, out view) || view.actor != actor)
            {
                RetireView(views, id);
                views[id] = view = new View { actor = actor, level = level };
            }
            return view;
        }

        internal static void RetireView(Dictionary<int, View> views, int id)
        {
            View view;
            if (!views.TryGetValue(id, out view)) return;
            EtgMultiplayerPlugin.RetireStatueTrailRenderers(view);
            views.Remove(id);
        }

        internal static void Clear(Dictionary<int, Owner> owners, Dictionary<int, View> views,
            Dictionary<ushort, Assembler> pending, Dictionary<ushort, StatueTrailWire.Replay.Entry> replay, Tail tail)
        {
            tail.statueTrailIds.Clear();
            tail.statueTrailIds.AddRange(views.Keys);
            foreach (int id in tail.statueTrailIds) RetireView(views, id);
            owners.Clear(); replay.Clear(); tail.statueTrailAt = 0;
            pending.Clear();
            tail.statueTrailEpoch++;
        }

        internal static StatueTrailWire.Frame BuildFrame(int id, byte level, uint sequence,
            StatueTrailResources.Node[] nodes, bool visible)
        {
            StatueTrailWire.TrailNode[] trails = new StatueTrailWire.TrailNode[nodes == null ? 0 : nodes.Length];
            // Material names are de-duplicated into the packet's bounded table; each node
            // carries a 1-based index (0 == "no hint").  Only authored names ever travel;
            // no process-local id is shipped.
            List<string> materials = new List<string>();
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Length; i++)
                {
                    StatueTrailResources.Node node = nodes[i];
                    if (node == null || node.Id == 0u)
                        throw new InvalidOperationException("Statue trail sampled node unavailable");
                    uint materialIndex = 0u;
                    if (!string.IsNullOrEmpty(node.MaterialKey))
                    {
                        int found = materials.IndexOf(node.MaterialKey);
                        if (found < 0)
                        {
                            if (materials.Count >= StatueTrailWire.MaxMaterials)
                                throw new InvalidOperationException("Statue trail material table overflow");
                            materials.Add(node.MaterialKey);
                            found = materials.Count - 1;
                        }
                        materialIndex = (uint)(found + 1);
                    }
                    trails[i] = new StatueTrailWire.TrailNode {
                        Id = node.Id, WorldPoints = node.WorldPoints, MaterialIndex = materialIndex,
                        Enabled = node.Enabled, StartWidth = node.StartWidth, EndWidth = node.EndWidth,
                        WidthMultiplier = node.WidthMultiplier, NumCornerVertices = node.NumCornerVertices,
                        NumCapVertices = node.NumCapVertices, Alignment = node.Alignment,
                        TextureMode = node.TextureMode };
                }
            }
            return new StatueTrailWire.Frame {
                Level = level, Enemy = (ushort)id, Sequence = sequence,
                Visible = visible && trails.Length > 0, Trails = trails,
                Materials = materials.ToArray() };
        }

        // Resolves a 1-based material index to the packet's bounded name table.  An
        // out-of-range index answers null, which the caller treats as "no valid hint"
        // and fails closed; TryReadChunk already rejects indices beyond the table.
        internal static string MaterialNameOf(StatueTrailWire.Frame frame, uint index)
        {
            if (frame.Materials == null || index == 0u || index > (uint)frame.Materials.Length) return null;
            return frame.Materials[index - 1];
        }
        // Receives one chunk.  Chunks are accumulated per enemy and a snapshot is
        // applied only once every chunk is present.  A chunk of an older sequence is
        // dropped; a chunk of a newer sequence starts a fresh pending set.
        internal static StatueTrailWire.Frame Assemble(byte[] packet, byte revision, StatueTrailWire.Frame part,
            byte index, byte count, string[] materials, float now, Dictionary<ushort, Assembler> pending,
            Dictionary<ushort, StatueTrailWire.Replay.Entry> replay)
        {
            StatueTrailWire.Replay.Entry prior;
            if (replay.TryGetValue(part.Enemy, out prior))
            {
                if (!BossChildrenWire.IsNewer(part.Sequence, prior.Sequence)) return null;
            }
            else if (replay.Count >= StatueTrailWire.MaxOwners) return null;
            int total = BitConverter.ToUInt16(packet, 6);
            Assembler assembler;
            // 收包早于本帧清理。首片已过期时，从当前分片重新拼帧。
            if (!pending.TryGetValue(part.Enemy, out assembler)
                || BossChildrenWire.IsNewer(part.Sequence, assembler.sequence)
                || !StatueTrailWire.Fresh(assembler.startedAt, now))
            {
                if (assembler == null && pending.Count >= StatueTrailWire.MaxOwners) return null;
                pending[part.Enemy] = assembler = new Assembler {
                    sequence = part.Sequence, expected = count, total = total, level = part.Level,
                    visible = part.Visible, startedAt = now, chunks = new byte[count][] };
            }
            if (assembler.sequence != part.Sequence) return null;
            if (assembler.expected != count || assembler.total != total || assembler.level != part.Level
                || assembler.visible != part.Visible)
            { pending.Remove(part.Enemy); return null; }
            if (assembler.chunks[index] != null) return null;
            assembler.chunks[index] = packet;
            if (!assembler.Complete) return null;
            pending.Remove(part.Enemy);
            // All chunks present: reassemble the complete snapshot atomically.
            List<StatueTrailWire.TrailNode> nodes = new List<StatueTrailWire.TrailNode>();
            HashSet<uint> ids = new HashSet<uint>();
            for (int c = 0; c < assembler.chunks.Length; c++)
            {
                StatueTrailWire.Frame chunk;
                byte ci, cc; string[] table;
                if (!StatueTrailWire.TryReadChunk(assembler.chunks[c], revision, out chunk, out ci, out cc, out table)
                    || chunk.Sequence != assembler.sequence || chunk.Enemy != part.Enemy) return null;
                if (c == 0) materials = table;
                for (int i = 0; i < chunk.Trails.Length; i++)
                {
                    if (!ids.Add(chunk.Trails[i].Id)) return null;
                    nodes.Add(chunk.Trails[i]);
                }
            }
            StatueTrailWire.Frame whole = new StatueTrailWire.Frame { Level = part.Level, Enemy = part.Enemy,
                Sequence = part.Sequence, Visible = part.Visible, Trails = nodes.ToArray(),
                Materials = materials == null ? new string[0] : materials };
            if (nodes.Count != assembler.total || !StatueTrailWire.ValidFrame(whole, revision, false)) return null;
            return whole;
        }

        internal static void Accept(StatueTrailWire.Frame frame, float now,
            Dictionary<ushort, StatueTrailWire.Replay.Entry> replay)
        {
            StatueTrailWire.Replay.Entry prior;
            if (replay.TryGetValue(frame.Enemy, out prior))
            {
                if (unchecked((int)(frame.Sequence - prior.Sequence)) <= 0) return;
            }
            else if (replay.Count >= StatueTrailWire.MaxOwners) return;
            replay[frame.Enemy] = new StatueTrailWire.Replay.Entry {
                Sequence = frame.Sequence, At = now, Frame = frame };
        }
    }
}
