using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GullOutroSource
        {
            public GameObject corpse;
            public GatlingGullOutroDoer outro;
            public List<GatlingGullCrowController> crows;
            public tk2dSprite shadow;
            public BossPresentationLifetime lifetime;
        }
        private sealed class GullOutroReplica
        {
            public readonly Dictionary<byte, ReplaySpriteMesh> meshes = new Dictionary<byte, ReplaySpriteMesh>();
            public GameObject corpse;
            public tk2dSprite body, shadow;
            public ChargeTemplate crow, bodyTemplate, shadowTemplate;
            public readonly Dictionary<byte, tk2dSprite> birds = new Dictionary<byte, tk2dSprite>();
            public BossPresentationLifetime lifetime;
            public uint sequence;
            public float registeredAt;
            public bool audioStarted;
        }
        private sealed class GullOutroPending
        {
            public readonly GullOutroWire.Assembler assembler = new GullOutroWire.Assembler();
            public GullOutroWire.Frame frame;
            public float at;
        }
        private static readonly FieldInfo GullCrowsField = typeof(GatlingGullOutroDoer).GetField(
            "m_extantCrows", BindingFlags.Instance | BindingFlags.NonPublic);
        private sealed class GullOutroTailState
        {
            internal readonly Dictionary<int, GatlingGullOutroDoer> gullOutroWaiting = new Dictionary<int, GatlingGullOutroDoer>();
            internal readonly Dictionary<int, GullOutroPending> gullOutroPending = new Dictionary<int, GullOutroPending>();
            internal readonly VisualWireScratch<GullOutroWire.Part> gullPartBuffer =
                new VisualWireScratch<GullOutroWire.Part>(GullOutroWire.MaxParts);
            internal readonly List<GullOutroWire.Part> gullSampleParts = new List<GullOutroWire.Part>();
            internal readonly List<byte> gullBirdKeys = new List<byte>();
            internal readonly HashSet<byte> gullUsedBirds = new HashSet<byte>();
            internal readonly List<int> gullOutroIds = new List<int>();
            internal float gullOutroAt;
        }

        private readonly GullOutroTailState gullOutroTailState = new GullOutroTailState();
        private readonly Dictionary<int, GullOutroSource> gullOutroSources = new Dictionary<int, GullOutroSource>();
        private readonly Dictionary<int, GullOutroReplica> gullOutroReplicas = new Dictionary<int, GullOutroReplica>();
        private readonly HashSet<int> gullOutroFinished = new HashSet<int>();
        // Only borrowed by synchronous encoders. The packets they return own their
        // bytes; never put these input buffers into pending or replay state.
        private sealed class VisualWireScratch<T>
        {
            private readonly T[][] byCount;

            internal VisualWireScratch(int maximum)
            {
                byCount = new T[maximum + 1][];
            }

            internal T[] Get(int count)
            {
                // Preserve encoder behavior for oversized inputs without caching them.
                if (count >= byCount.Length) return new T[count];
                return byCount[count] ?? (byCount[count] = new T[count]);
            }

            internal T[] Copy(List<T> source)
            {
                T[] result = Get(source.Count);
                source.CopyTo(result);
                return result;
            }
        }

        private uint gullOutroSequence;
        private int gullOutroErrors, gullOutroFrames;

        private static tk2dSprite GullShadow(GameObject corpse)
        {
            for (int i = 0; corpse != null && i < corpse.transform.childCount; i++)
            {
                GameObject child = corpse.transform.GetChild(i).gameObject;
                if (child.name.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) < 0) continue;
                tk2dSprite sprite = child.GetComponent<tk2dSprite>();
                if (sprite != null) return sprite;
            }
            return null;
        }
        private static ChargeTemplate GullTemplate(tk2dSprite sprite)
        {
            ChargeTemplate template = new ChargeTemplate { source = sprite, valid = sprite != null && sprite.renderer != null };
            if (!template.valid) return template;
            AddChargeCollection(template, sprite.Collection);
            tk2dSpriteAnimator animator = sprite.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) AddChargeCollection(template, frame.spriteCollection);
            return template;
        }
        private bool RegisterGullOutroSource(int id, GameObject corpse)
        {
            GatlingGullOutroDoer outro = corpse.GetComponent<GatlingGullOutroDoer>();
            if (outro != null && GullCrowsField != null
                && !gullOutroSources.ContainsKey(id) && !gullOutroFinished.Contains(id))
                gullOutroTailState.gullOutroWaiting[id] = outro;
            return outro != null;
        }
        private void RegisterGullOutroReplica(int id, GameObject corpse)
        {
            if (!IsClient || corpse == null || id < 0 || id > ushort.MaxValue || gullOutroFinished.Contains(id)) return;
            GatlingGullOutroDoer outro = corpse.GetComponent<GatlingGullOutroDoer>();
            if (outro == null) return;
            // Prevent Start registering this local corpse with BossKillCam. Never invoke TriggerSequence.
            outro.enabled = false;
            if (BossKillCam.hackGatlingGullOutroDoer == outro) BossKillCam.hackGatlingGullOutroDoer = null;
            if (gullOutroReplicas.ContainsKey(id)) return;
            GullOutroReplica replica = new GullOutroReplica { corpse = corpse,
                body = corpse.GetComponent<tk2dSprite>(), shadow = GullShadow(corpse), registeredAt = Time.unscaledTime };
            gullOutroReplicas.Add(id, replica);
            try
            {
                replica.bodyTemplate = GullTemplate(replica.body);
                replica.shadowTemplate = GullTemplate(replica.shadow);
                replica.crow = GullTemplate(outro.CrowVFX == null ? null : outro.CrowVFX.GetComponent<tk2dSprite>());
            }
            catch (Exception error) { FinishGullOutro(id); GullOutroFailed(error); }
        }
        private void GullOutroFailed(Exception error)
        { if (++gullOutroErrors <= 8) LogBoth("GULL OUTRO failed: " + error); }

        private static void SampleGullPart(List<GullOutroWire.Part> parts, byte id, tk2dBaseSprite sprite)
        {
            if (sprite == null || sprite.renderer == null || sprite.Collection == null
                || sprite.spriteId < 0 || sprite.spriteId > ushort.MaxValue) return;
            Vector3 p = sprite.transform.position, s = sprite.transform.lossyScale, v = sprite.scale;
            Color32 color = sprite.color;
            parts.Add(new GullOutroWire.Part { Id = id,
                Flags = (byte)((sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? 1 : 0)
                    | (sprite.FlipX ? 2 : 0) | (sprite.FlipY ? 4 : 0) | (sprite.IsPerpendicular ? 8 : 0)
                    | (sprite.usesOverrideMaterial ? 16 : 0)),
                Sprite = (ushort)sprite.spriteId, Collection = BossChildrenWire.Key(sprite.Collection.name),
                X = p.x, Y = p.y, Z = p.z, Angle = sprite.transform.eulerAngles.z,
                ScaleX = s.x, ScaleY = s.y, SpriteScaleX = v.x, SpriteScaleY = v.y, Height = sprite.HeightOffGround,
                R = color.r, G = color.g, B = color.b, A = color.a });
        }
        private void TickGullOutro()
        {
            if (!sessionStarted) { ClearGullOutro(); return; }
            float now = Time.unscaledTime;
            if (IsClient)
            {
                if (gullOutroReplicas.Count == 0 && gullOutroTailState.gullOutroPending.Count == 0) return;
                gullOutroTailState.gullOutroIds.Clear();
                gullOutroTailState.gullOutroIds.AddRange(gullOutroReplicas.Keys);
                foreach (int id in gullOutroTailState.gullOutroIds)
                {
                    GullOutroReplica replica = gullOutroReplicas[id];
                    GullOutroPending pending;
                    if (replica.corpse == null || (replica.lifetime != null && replica.lifetime.Finished(now, BraveTime.ScaledTimeSinceStartup))
                        || (replica.lifetime == null && now - replica.registeredAt >= BossPresentationLifetime.MaximumSeconds))
                    { FinishGullOutro(id); continue; }
                    if (!gullOutroTailState.gullOutroPending.TryGetValue(id, out pending) || pending.frame == null
                        || now - pending.at >= BossPresentationLifetime.StaleSeconds
                        || pending.frame.Sequence == replica.sequence) continue;
                    try
                    {
                        if (replica.lifetime == null) replica.lifetime = new BossPresentationLifetime(true, now, BraveTime.ScaledTimeSinceStartup);
                        if (!replica.lifetime.AcceptFrame(now, BraveTime.ScaledTimeSinceStartup, pending.frame.Parts.Length != 0))
                        { FinishGullOutro(id); continue; }
                        DrawGullOutro(id, replica, pending.frame);
                        if (replica.lifetime.Finished(now, BraveTime.ScaledTimeSinceStartup)) FinishGullOutro(id);
                    }
                    catch (Exception error) { FinishGullOutro(id); GullOutroFailed(error); }
                }
                gullOutroTailState.gullOutroIds.Clear();
                foreach (KeyValuePair<int, GullOutroPending> pair in gullOutroTailState.gullOutroPending)
                    if (!gullOutroReplicas.ContainsKey(pair.Key) && now - pair.Value.at > 10f)
                        gullOutroTailState.gullOutroIds.Add(pair.Key);
                foreach (int id in gullOutroTailState.gullOutroIds) gullOutroTailState.gullOutroPending.Remove(id);
                return;
            }
            if (!hosting || now < gullOutroTailState.gullOutroAt) return;
            gullOutroTailState.gullOutroAt = now + GullOutroWire.SampleInterval;
            if (gullOutroSources.Count == 0 && gullOutroTailState.gullOutroWaiting.Count == 0) return;
            gullOutroTailState.gullOutroIds.Clear();
            gullOutroTailState.gullOutroIds.AddRange(gullOutroTailState.gullOutroWaiting.Keys);
            foreach (int id in gullOutroTailState.gullOutroIds)
            {
                GatlingGullOutroDoer outro = gullOutroTailState.gullOutroWaiting[id];
                GameObject corpse;
                if (outro == null || !corpseObjectByEntity.TryGetValue(id, out corpse) || corpse != outro.gameObject)
                {
                    gullOutroTailState.gullOutroWaiting.Remove(id);
                    continue;
                }
                try
                {
                    List<GatlingGullCrowController> crows = GullCrowsField.GetValue(outro) as List<GatlingGullCrowController>;
                    if (crows == null) continue; // Native BossKillCam has not triggered the sequence yet.
                    gullOutroSources.Add(id, new GullOutroSource { corpse = corpse, outro = outro,
                        crows = crows, shadow = GullShadow(corpse), lifetime = new BossPresentationLifetime(false, now, BraveTime.ScaledTimeSinceStartup) });
                    gullOutroTailState.gullOutroWaiting.Remove(id);
                    LogBoth("GULL OUTRO source enemy=" + id + " crows=" + crows.Count);
                }
                catch (Exception error) { FinishGullOutro(id); GullOutroFailed(error); }
            }
            gullOutroTailState.gullOutroIds.Clear();
            gullOutroTailState.gullOutroIds.AddRange(gullOutroSources.Keys);
            foreach (int id in gullOutroTailState.gullOutroIds)
            {
                GullOutroSource source = gullOutroSources[id];
                try
                {
                    List<GullOutroWire.Part> parts = gullOutroTailState.gullSampleParts;
                    parts.Clear();
                    if (!source.lifetime.Ended && source.corpse != null && source.outro != null)
                    {
                        if (source.crows.Count != 100) throw new InvalidOperationException("Gull native crow count");
                        SampleGullPart(parts, 0, source.outro.sprite);
                        SampleGullPart(parts, 1, source.shadow);
                        for (int i = 0; i < source.crows.Count; i++)
                            if (source.crows[i] != null) SampleGullPart(parts, (byte)(i + 2), source.crows[i].sprite);
                    }
                    bool visible = parts.Exists(delegate(GullOutroWire.Part p) { return (p.Flags & 1) != 0; });
                    source.lifetime.ObserveSource(now, BraveTime.ScaledTimeSinceStartup, visible);
                    if (source.lifetime.Finished(now, BraveTime.ScaledTimeSinceStartup)) { FinishGullOutro(id); continue; }
                    if (source.lifetime.Ended) parts.Clear();
                    if (++gullOutroSequence == 0) ++gullOutroSequence;
                    byte[][] packets = GullOutroWire.Encode(new GullOutroWire.Frame { Enemy = (ushort)id,
                        Sequence = gullOutroSequence, Parts = gullOutroTailState.gullPartBuffer.Copy(parts) }, ProtocolRevision);
                    if (packets == null) throw new InvalidOperationException("Gull native frame rejected");
                    foreach (byte[] packet in packets) BroadcastWorldPacket(packet);
                }
                catch (Exception error) { FinishGullOutro(id); GullOutroFailed(error); }
            }
        }
        private void HandleGullOutro(byte[] packet)
        {
            if (!IsClient || !sessionStarted || !GullOutroWire.Valid(packet, ProtocolRevision)) return;
            int id = BitConverter.ToUInt16(packet, 12);
            if (gullOutroFinished.Contains(id)) return;
            GullOutroPending pending;
            if (!gullOutroTailState.gullOutroPending.TryGetValue(id, out pending))
            {
                if (gullOutroTailState.gullOutroPending.Count >= 8) return;
                gullOutroTailState.gullOutroPending.Add(id, pending = new GullOutroPending { at = Time.unscaledTime });
            }
            GullOutroWire.Frame frame = pending.assembler.Accept(packet, ProtocolRevision);
            if (frame == null) return;
            pending.frame = frame; pending.at = Time.unscaledTime;
        }
        private void DrawGullOutro(int id, GullOutroReplica replica, GullOutroWire.Frame frame)
        {
            // Validate the whole frame against exact serialized native resources before touching renderers.
            foreach (GullOutroWire.Part p in frame.Parts)
            {
                ChargeTemplate template = p.Id == 0 ? replica.bodyTemplate : p.Id == 1 ? replica.shadowTemplate : replica.crow;
                tk2dSpriteCollectionData collection;
                if (template == null || !template.valid || !template.collections.TryGetValue(p.Collection, out collection)
                    || collection == null || collection.spriteDefinitions == null || p.Sprite >= collection.spriteDefinitions.Length
                    || collection.spriteDefinitions[p.Sprite] == null
                    || (p.Id >= 2 && ChargeCreatesCollider(collection.spriteDefinitions[p.Sprite])))
                    throw new InvalidOperationException("Gull resource rejected enemy=" + id + " part=" + p.Id);
            }
            if (replica.body != null) replica.body.renderer.enabled = false;
            if (replica.shadow != null) replica.shadow.renderer.enabled = false;
            HashSet<byte> used = gullOutroTailState.gullUsedBirds;
            used.Clear();
            foreach (GullOutroWire.Part p in frame.Parts)
            {
                ChargeTemplate template = p.Id == 0 ? replica.bodyTemplate : p.Id == 1 ? replica.shadowTemplate : replica.crow;
                tk2dSprite sprite = p.Id == 0 ? replica.body : p.Id == 1 ? replica.shadow : null;
                if (p.Id >= 2)
                {
                    used.Add(p.Id);
                    if (!replica.birds.TryGetValue(p.Id, out sprite))
                    {
                        GameObject go = new GameObject("EtgmGullCrow_" + id + "_" + p.Id);
                        try
                        {
                            go.layer = template.source.gameObject.layer;
                            sprite = go.AddComponent<tk2dSprite>();
                            replica.birds.Add(p.Id, sprite);
                            sprite.usesOverrideMaterial = template.source.usesOverrideMaterial;
                            if (sprite.usesOverrideMaterial) sprite.renderer.sharedMaterial = template.source.renderer.sharedMaterial;
                            sprite.ignoresTiltworldDepth = template.source.ignoresTiltworldDepth;
                            sprite.SortingOrder = 3;
                        }
                        catch { UnityEngine.Object.Destroy(go); throw; }
                    }
                }
                bool materialModeChanged = sprite.usesOverrideMaterial != ((p.Flags & 16) != 0);
                sprite.usesOverrideMaterial = (p.Flags & 16) != 0;
                sprite.SetSprite(template.collections[p.Collection], p.Sprite);
                if (materialModeChanged && !sprite.usesOverrideMaterial) sprite.ForceUpdateMaterial();
                sprite.transform.position = new Vector3(p.X, p.Y, p.Z);
                sprite.transform.rotation = Quaternion.Euler(0f, 0f, p.Angle);
                Vector3 parentScale = sprite.transform.parent == null ? Vector3.one : sprite.transform.parent.lossyScale;
                if (Mathf.Abs(parentScale.x) < 0.0001f || Mathf.Abs(parentScale.y) < 0.0001f)
                    throw new InvalidOperationException("Gull parent scale is zero");
                sprite.transform.localScale = new Vector3(p.ScaleX / parentScale.x, p.ScaleY / parentScale.y, 1f);
                sprite.scale = new Vector3(p.SpriteScaleX, p.SpriteScaleY, 1f);
                sprite.HeightOffGround = p.Height; sprite.FlipX = (p.Flags & 2) != 0; sprite.FlipY = (p.Flags & 4) != 0;
                ReplaySpriteMesh.For(replica.meshes, p.Id).Apply(sprite, (p.Flags & 8) != 0);
                sprite.color = new Color32(p.R, p.G, p.B, p.A);
                sprite.UpdateZDepthAttached(p.Z + p.Height, p.Y, sprite.IsPerpendicular);
                sprite.renderer.enabled = (p.Flags & 1) != 0;
            }
            gullOutroTailState.gullBirdKeys.Clear();
            gullOutroTailState.gullBirdKeys.AddRange(replica.birds.Keys);
            foreach (byte key in gullOutroTailState.gullBirdKeys)
                if (!used.Contains(key)) { DestroyChargeSprite(replica.birds[key]); replica.birds.Remove(key); replica.meshes.Remove(key); }
            replica.sequence = frame.Sequence;
            if (!replica.audioStarted && frame.Parts.Length != 0)
            {
                replica.audioStarted = true;
                AkSoundEngine.PostEvent("Play_ANM_Gull_Outro_01", replica.corpse);
            }
            if (++gullOutroFrames <= 8 || frame.Parts.Length == 0)
                LogBoth("GULL OUTRO draw enemy=" + id + " seq=" + frame.Sequence + " parts=" + frame.Parts.Length);
        }
        private void FinishGullOutro(int id)
        {
            GullOutroReplica replica;
            if (gullOutroReplicas.TryGetValue(id, out replica))
            {
                foreach (tk2dSprite sprite in replica.birds.Values) DestroyChargeSprite(sprite);
                if (replica.lifetime != null)
                {
                    if (replica.body != null) replica.body.renderer.enabled = false;
                    if (replica.shadow != null) replica.shadow.renderer.enabled = false;
                }
                gullOutroReplicas.Remove(id);
            }
            gullOutroTailState.gullOutroWaiting.Remove(id); gullOutroSources.Remove(id); gullOutroTailState.gullOutroPending.Remove(id); gullOutroFinished.Add(id);
        }
        // ── #80 只读量具：客机群鸦副本的字段级快照（纯值拷贝）───────────────────────────
        // 客机的群鸦是产品按 0xB7 自建的 EtgmGullCrow_N_M 精灵（`replica.birds`），**不是**原生
        // `GatlingGullOutroDoer.m_extantCrows` —— 客机那份原生列表永远是 null，因为产品特意不跑
        // TriggerSequence（`src/EtgMultiplayerGullOutro.cs` 的 BeginGullOutroReplica 注明）。
        // 所以夹具读原生组件只会得到「对象在、列表空」。这里给一条**只读**通道，让它量到
        // 「有几只鸦副本 / 各在哪一帧 / 是否可见」，与 #316 的 SnapshotBossIntro* 同一约定：
        //   1) 返回值全部是值拷贝，绝不返回 Dictionary / tk2dSprite / GameObject；
        //   2) 不改写入、绘制或清空时机（本区只读，无副作用）；
        //   3) 每帧调用零分配：无 new 数组、无 LINQ；鸦数上限即原生 100。
        internal struct GullOutroCrowSnapshot
        {
            public int id;
            public int crows;
            public int visible;
            public int firstSprite;
            public uint sequence;
            public bool found;
        }

        internal GullOutroCrowSnapshot SnapshotGullOutroCrowForActor(AIActor actor)
        {
            GullOutroCrowSnapshot snapshot = new GullOutroCrowSnapshot();
            snapshot.id = -1;
            snapshot.firstSprite = -1;
            int id = SnapshotBossIntroIdForActor(actor);
            if (id < 0 && gullOutroReplicas.Count == 1)
            {
                // Fallback: a single live replica can still be addressed when the enemy table no longer
                // maps the actor (the client keeps its replica flagged Normal, so this is only a safety net).
                foreach (KeyValuePair<int, GullOutroReplica> only in gullOutroReplicas) { id = only.Key; break; }
            }
            GullOutroReplica replica;
            if (id < 0 || !gullOutroReplicas.TryGetValue(id, out replica)) return snapshot;
            snapshot.found = true;
            snapshot.id = id;
            snapshot.sequence = replica.sequence;
            foreach (KeyValuePair<byte, tk2dSprite> pair in replica.birds)
            {
                snapshot.crows++;
                tk2dSprite sprite = pair.Value;
                if (sprite == null || sprite.renderer == null || !sprite.renderer.enabled) continue;
                snapshot.visible++;
                if (snapshot.firstSprite < 0) snapshot.firstSprite = sprite.spriteId;
            }
            return snapshot;
        }

        private void ClearGullOutro()
        {
            gullOutroTailState.gullOutroIds.Clear();
            gullOutroTailState.gullOutroIds.AddRange(gullOutroReplicas.Keys);
            foreach (int id in gullOutroTailState.gullOutroIds) FinishGullOutro(id);
            gullOutroTailState.gullOutroWaiting.Clear(); gullOutroSources.Clear(); gullOutroTailState.gullOutroPending.Clear(); gullOutroFinished.Clear(); gullOutroTailState.gullOutroAt = 0f;
        }
    }
}
