using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class RatTrapdoorState
    {
        internal interface IPackets
        {
            void Request(RatTrapdoorMessage value);
            void Broadcast(RatTrapdoorMessage value);
        }

        internal static void FlushClient<T>(Dictionary<int, float> digs, byte[] pendingGoop,
            ref bool goopPending, T output) where T : struct, IPackets
        {
            if (digs.Count != 0)
            {
                List<RatTrapdoorDig> batch = new List<RatTrapdoorDig>();
                foreach (KeyValuePair<int, float> dig in digs)
                {
                    if (dig.Value <= 0f) continue;
                    batch.Add(new RatTrapdoorDig { Pixel = (ushort)dig.Key, Radius = 10, Amount = dig.Value });
                    if (batch.Count == RatTrapdoorWire.MaxDigs)
                    {
                        output.Request(new RatTrapdoorMessage { Operation = RatTrapdoorWire.Dig, Digs = batch.ToArray() });
                        batch.Clear();
                    }
                }
                if (batch.Count != 0)
                    output.Request(new RatTrapdoorMessage { Operation = RatTrapdoorWire.Dig, Digs = batch.ToArray() });
                digs.Clear();
            }
            if (goopPending)
            {
                output.Request(new RatTrapdoorMessage { Operation = RatTrapdoorWire.Goop, Pixels = pendingGoop });
                Array.Clear(pendingGoop, 0, pendingGoop.Length);
                goopPending = false;
            }
        }

        internal static void Publish<T>(ResourcefulRatMinesHiddenTrapdoor door, RatTrapdoorMessage state,
            bool[] changed, ref bool maskChanged, ref int snapshotCursor, ref float snapshotAt,
            FieldInfo blendColors, FieldInfo createdRoom, T output) where T : struct, IPackets
        {
            Array.Clear(changed, 0, changed.Length);
            bool dirty = state.Sequence == 0;
            if (maskChanged)
            {
                Color[] colors = (Color[])blendColors.GetValue(door);
                for (int pixel = 0; pixel < colors.Length; pixel++)
                {
                    byte amount = (byte)Mathf.RoundToInt(Mathf.Clamp01(colors[pixel].r) * 255f);
                    byte goop = (byte)Mathf.RoundToInt(Mathf.Clamp01(colors[pixel].g) * 255f);
                    if (state.Pixels[pixel * 2] == amount && state.Pixels[pixel * 2 + 1] == goop) continue;
                    state.Pixels[pixel * 2] = amount;
                    state.Pixels[pixel * 2 + 1] = goop;
                    changed[pixel / RatTrapdoorWire.ChunkPixels] = true;
                    dirty = true;
                }
                maskChanged = false;
            }
            RoomHandler room = (RoomHandler)createdRoom.GetValue(door);
            byte flags = (byte)((room != null ? RatTrapdoorWire.Open : 0) | (!door.Lock.Suppress ? RatTrapdoorWire.LockVisible : 0));
            if (state.Reveal != door.RevealPercentage || state.Flags != flags)
            {
                state.Reveal = door.RevealPercentage;
                state.Flags = flags;
                state.TargetX = room == null ? 0 : room.area.basePosition.x;
                state.TargetY = room == null ? 0 : room.area.basePosition.y;
                changed[0] = true;
                dirty = true;
            }
            if (dirty)
            {
                state.Sequence++;
                if (state.Sequence == 0) state.Sequence++;
                for (byte chunk = 0; chunk < RatTrapdoorWire.Chunks; chunk++)
                    if (changed[chunk])
                    {
                        state.Chunk = chunk;
                        output.Broadcast(state);
                    }
            }
            if (snapshotCursor < 0 && Time.unscaledTime >= snapshotAt) snapshotCursor = 0;
            if (snapshotCursor >= 0 && state.Reveal >= 1f)
            {
                if (!dirty || !changed[0])
                {
                    state.Chunk = 0;
                    output.Broadcast(state);
                }
                snapshotCursor = -1;
                snapshotAt = Time.unscaledTime + 3f;
                return;
            }
            for (int sent = 0; sent < 2 && snapshotCursor >= 0;)
            {
                int chunk = snapshotCursor++;
                if (!dirty || !changed[chunk])
                {
                    state.Chunk = (byte)chunk;
                    output.Broadcast(state);
                    sent++;
                }
                if (snapshotCursor == RatTrapdoorWire.Chunks)
                {
                    snapshotCursor = -1;
                    snapshotAt = Time.unscaledTime + 3f;
                }
            }
        }

        internal static void Receive(RatTrapdoorMessage value, ref RatTrapdoorMessage state,
            uint[] chunkSequences, byte[] pixels, ref bool maskChanged)
        {
            if (state == null || unchecked((int)(value.Sequence - state.Sequence)) > 0)
                state = value;
            uint previous = chunkSequences[value.Chunk];
            if (previous != 0 && unchecked((int)(value.Sequence - previous)) <= 0) return;
            chunkSequences[value.Chunk] = value.Sequence;
            int start = value.Chunk * RatTrapdoorWire.ChunkBytes;
            for (int offset = 0; offset < value.Pixels.Length; offset++)
            {
                if (pixels[start + offset] == value.Pixels[offset]) continue;
                pixels[start + offset] = value.Pixels[offset];
                maskChanged = true;
            }
        }

        internal static void Apply(ResourcefulRatMinesHiddenTrapdoor door, RatTrapdoorMessage state,
            byte[] pixels, ref bool maskChanged, ref uint appliedSequence, ref RatTrapdoorMessage replay,
            FieldInfo blendColors, FieldInfo blendTexture, MethodInfo updateDust, FieldInfo hasCreatedRoom)
        {
            if (state == null) return;
            if (!maskChanged && appliedSequence == state.Sequence) return;
            if (maskChanged)
            {
                Color[] colors = (Color[])blendColors.GetValue(door);
                for (int pixel = 0; pixel < colors.Length; pixel++)
                {
                    float goop = pixels[pixel * 2 + 1] / 255f;
                    colors[pixel] = new Color(pixels[pixel * 2] / 255f, goop, goop, 1f);
                }
                Texture2D texture = (Texture2D)blendTexture.GetValue(door);
                texture.SetPixels(colors);
                texture.Apply();
                maskChanged = false;
            }
            if (door.RevealPercentage != state.Reveal)
            {
                door.RevealPercentage = state.Reveal;
                door.BlendMaterial.SetFloat("_BlendMin", state.Reveal);
                door.LockBlendMaterial.SetFloat("_BlendMin", state.Reveal);
                updateDust.Invoke(door, null);
            }
            if ((state.Flags & RatTrapdoorWire.LockVisible) != 0 && door.Lock.Suppress)
            {
                door.Lock.Suppress = false;
                Minimap.Instance.RegisterRoomIcon(door.transform.position.GetAbsoluteRoom(), door.MinimapIcon);
            }
            if ((state.Flags & RatTrapdoorWire.Open) != 0 && !(bool)hasCreatedRoom.GetValue(door))
            {
                replay = state;
                try { door.Open(); }
                finally { replay = null; }
            }
            appliedSequence = state.Sequence;
        }
    }
}
