using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using GullOutroPort = EtgMultiplayer.EtgMultiplayerPlugin.GullOutroPort;
using GullSpriteTemplate = EtgMultiplayer.EtgMultiplayerPlugin.GullSpriteTemplate;
using GullOutroCrowSnapshot = EtgMultiplayer.EtgMultiplayerPlugin.GullOutroCrowSnapshot;

namespace EtgMultiplayer
{
    internal static class GullOutroPlayback
    {
        internal sealed class GullOutroSource
        {
            public GameObject corpse;
            public GatlingGullOutroDoer outro;
            public List<GatlingGullCrowController> crows;
            public tk2dSprite shadow;
            public BossPresentationLifetime lifetime;
        }
        internal sealed class GullOutroReplica
        {
            public readonly Dictionary<byte, ReplaySpriteMesh> meshes = new Dictionary<byte, ReplaySpriteMesh>();
            public GameObject corpse;
            public tk2dSprite body, shadow;
            public GullSpriteTemplate crow, bodyTemplate, shadowTemplate;
            public readonly Dictionary<byte, tk2dSprite> birds = new Dictionary<byte, tk2dSprite>();
            public BossPresentationLifetime lifetime;
            public uint sequence;
            public float registeredAt;
            public bool audioStarted;
        }
        internal sealed class GullOutroPending
        {
            public readonly GullOutroWire.Assembler assembler = new GullOutroWire.Assembler();
            public GullOutroWire.Frame frame;
            public float at;
        }
        private static readonly FieldInfo GullCrowsField = typeof(GatlingGullOutroDoer).GetField(
            "m_extantCrows", BindingFlags.Instance | BindingFlags.NonPublic);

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
        private static GullSpriteTemplate GullTemplate(tk2dSprite sprite)
        {
            GullSpriteTemplate template = new GullSpriteTemplate(sprite);
            if (!template.valid) return template;
            template.AddCollection(sprite.Collection);
            tk2dSpriteAnimator animator = sprite.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) template.AddCollection(frame.spriteCollection);
            return template;
        }
        internal static bool RegisterGullOutroSource(GullOutroPort port, int id, GameObject corpse)
        {
            GatlingGullOutroDoer outro = corpse.GetComponent<GatlingGullOutroDoer>();
            if (outro != null && GullCrowsField != null
                && !port.Sources.ContainsKey(id) && !port.Finished.Contains(id))
                port.Waiting[id] = outro;
            return outro != null;
        }
        internal static void RegisterGullOutroReplica(GullOutroPort port, int id, GameObject corpse)
        {
            if (!port.IsClient || corpse == null || id < 0 || id > ushort.MaxValue || port.Finished.Contains(id)) return;
            GatlingGullOutroDoer outro = corpse.GetComponent<GatlingGullOutroDoer>();
            if (outro == null) return;
            // Prevent Start registering this local corpse with BossKillCam. Never invoke TriggerSequence.
            outro.enabled = false;
            if (BossKillCam.hackGatlingGullOutroDoer == outro) BossKillCam.hackGatlingGullOutroDoer = null;
            if (port.Replicas.ContainsKey(id)) return;
            GullOutroReplica replica = new GullOutroReplica { corpse = corpse,
                body = corpse.GetComponent<tk2dSprite>(), shadow = GullShadow(corpse), registeredAt = Time.unscaledTime };
            port.Replicas.Add(id, replica);
            try
            {
                replica.bodyTemplate = GullTemplate(replica.body);
                replica.shadowTemplate = GullTemplate(replica.shadow);
                replica.crow = GullTemplate(outro.CrowVFX == null ? null : outro.CrowVFX.GetComponent<tk2dSprite>());
            }
            catch (Exception error) { FinishGullOutro(port, id); GullOutroFailed(port, error); }
        }
        private static void GullOutroFailed(GullOutroPort port, Exception error)
        { if (port.RecordError() <= 8) port.LogBoth("GULL OUTRO failed: " + error); }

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
        internal static void TickGullOutro(GullOutroPort port)
        {
            if (!port.SessionStarted) { ClearGullOutro(port); return; }
            float now = Time.unscaledTime;
            if (port.IsClient)
            {
                if (port.Replicas.Count == 0 && port.Pending.Count == 0) return;
                port.Ids.Clear();
                port.Ids.AddRange(port.Replicas.Keys);
                foreach (int id in port.Ids)
                {
                    GullOutroReplica replica = port.Replicas[id];
                    GullOutroPending pending;
                    if (replica.corpse == null || (replica.lifetime != null && replica.lifetime.Finished(now, BraveTime.ScaledTimeSinceStartup))
                        || (replica.lifetime == null && now - replica.registeredAt >= BossPresentationLifetime.MaximumSeconds))
                    { FinishGullOutro(port, id); continue; }
                    if (!port.Pending.TryGetValue(id, out pending) || pending.frame == null
                        || now - pending.at >= BossPresentationLifetime.StaleSeconds
                        || pending.frame.Sequence == replica.sequence) continue;
                    try
                    {
                        if (replica.lifetime == null) replica.lifetime = new BossPresentationLifetime(true, now, BraveTime.ScaledTimeSinceStartup);
                        if (!replica.lifetime.AcceptFrame(now, BraveTime.ScaledTimeSinceStartup, pending.frame.Parts.Length != 0))
                        { FinishGullOutro(port, id); continue; }
                        DrawGullOutro(port, id, replica, pending.frame);
                        if (replica.lifetime.Finished(now, BraveTime.ScaledTimeSinceStartup)) FinishGullOutro(port, id);
                    }
                    catch (Exception error) { FinishGullOutro(port, id); GullOutroFailed(port, error); }
                }
                port.Ids.Clear();
                foreach (KeyValuePair<int, GullOutroPending> pair in port.Pending)
                    if (!port.Replicas.ContainsKey(pair.Key) && now - pair.Value.at > 10f)
                        port.Ids.Add(pair.Key);
                foreach (int id in port.Ids) port.Pending.Remove(id);
                return;
            }
            if (!port.Hosting || now < port.SampleAt) return;
            port.SampleAt = now + GullOutroWire.SampleInterval;
            if (port.Sources.Count == 0 && port.Waiting.Count == 0) return;
            port.Ids.Clear();
            port.Ids.AddRange(port.Waiting.Keys);
            foreach (int id in port.Ids)
            {
                GatlingGullOutroDoer outro = port.Waiting[id];
                GameObject corpse;
                if (outro == null || !port.TryGetCorpse(id, out corpse) || corpse != outro.gameObject)
                {
                    port.Waiting.Remove(id);
                    continue;
                }
                try
                {
                    List<GatlingGullCrowController> crows = GullCrowsField.GetValue(outro) as List<GatlingGullCrowController>;
                    if (crows == null) continue; // Native BossKillCam has not triggered the sequence yet.
                    port.Sources.Add(id, new GullOutroSource { corpse = corpse, outro = outro,
                        crows = crows, shadow = GullShadow(corpse), lifetime = new BossPresentationLifetime(false, now, BraveTime.ScaledTimeSinceStartup) });
                    port.Waiting.Remove(id);
                    port.LogBoth("GULL OUTRO source enemy=" + id + " crows=" + crows.Count);
                }
                catch (Exception error) { FinishGullOutro(port, id); GullOutroFailed(port, error); }
            }
            port.Ids.Clear();
            port.Ids.AddRange(port.Sources.Keys);
            foreach (int id in port.Ids)
            {
                GullOutroSource source = port.Sources[id];
                try
                {
                    List<GullOutroWire.Part> parts = port.SampleParts;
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
                    if (source.lifetime.Finished(now, BraveTime.ScaledTimeSinceStartup)) { FinishGullOutro(port, id); continue; }
                    if (source.lifetime.Ended) parts.Clear();
                    uint sequence = port.NextSequence();
                    byte[][] packets = GullOutroWire.Encode(new GullOutroWire.Frame { Enemy = (ushort)id,
                        Sequence = sequence, Parts = port.CopyParts(parts) }, WireProtocol.Revision);
                    if (packets == null) throw new InvalidOperationException("Gull native frame rejected");
                    foreach (byte[] packet in packets) port.BroadcastWorldPacket(packet);
                }
                catch (Exception error) { FinishGullOutro(port, id); GullOutroFailed(port, error); }
            }
        }
        internal static void HandleGullOutro(GullOutroPort port, byte[] packet)
        {
            if (!port.IsClient || !port.SessionStarted || !GullOutroWire.Valid(packet, WireProtocol.Revision)) return;
            int id = BitConverter.ToUInt16(packet, 12);
            if (port.Finished.Contains(id)) return;
            GullOutroPending pending;
            if (!port.Pending.TryGetValue(id, out pending))
            {
                if (port.Pending.Count >= 8) return;
                port.Pending.Add(id, pending = new GullOutroPending { at = Time.unscaledTime });
            }
            GullOutroWire.Frame frame = pending.assembler.Accept(packet, WireProtocol.Revision);
            if (frame == null) return;
            pending.frame = frame; pending.at = Time.unscaledTime;
        }
        private static void DrawGullOutro(GullOutroPort port, int id, GullOutroReplica replica, GullOutroWire.Frame frame)
        {
            // Validate the whole frame against exact serialized native resources before touching renderers.
            foreach (GullOutroWire.Part p in frame.Parts)
            {
                GullSpriteTemplate template = p.Id == 0 ? replica.bodyTemplate : p.Id == 1 ? replica.shadowTemplate : replica.crow;
                tk2dSpriteCollectionData collection;
                if (!template.valid || !template.collections.TryGetValue(p.Collection, out collection)
                    || collection == null || collection.spriteDefinitions == null || p.Sprite >= collection.spriteDefinitions.Length
                    || collection.spriteDefinitions[p.Sprite] == null
                    || (p.Id >= 2 && GullSpriteTemplate.CreatesCollider(collection.spriteDefinitions[p.Sprite])))
                    throw new InvalidOperationException("Gull resource rejected enemy=" + id + " part=" + p.Id);
            }
            if (replica.body != null) replica.body.renderer.enabled = false;
            if (replica.shadow != null) replica.shadow.renderer.enabled = false;
            HashSet<byte> used = port.UsedBirds;
            used.Clear();
            foreach (GullOutroWire.Part p in frame.Parts)
            {
                GullSpriteTemplate template = p.Id == 0 ? replica.bodyTemplate : p.Id == 1 ? replica.shadowTemplate : replica.crow;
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
            port.BirdKeys.Clear();
            port.BirdKeys.AddRange(replica.birds.Keys);
            foreach (byte key in port.BirdKeys)
                if (!used.Contains(key)) { GullSpriteTemplate.DestroySprite(replica.birds[key]); replica.birds.Remove(key); replica.meshes.Remove(key); }
            replica.sequence = frame.Sequence;
            if (!replica.audioStarted && frame.Parts.Length != 0)
            {
                replica.audioStarted = true;
                AkSoundEngine.PostEvent("Play_ANM_Gull_Outro_01", replica.corpse);
            }
            if (port.RecordDraw() <= 8 || frame.Parts.Length == 0)
                port.LogBoth("GULL OUTRO draw enemy=" + id + " seq=" + frame.Sequence + " parts=" + frame.Parts.Length);
        }
        private static void FinishGullOutro(GullOutroPort port, int id)
        {
            GullOutroReplica replica;
            if (port.Replicas.TryGetValue(id, out replica))
            {
                foreach (tk2dSprite sprite in replica.birds.Values) GullSpriteTemplate.DestroySprite(sprite);
                if (replica.lifetime != null)
                {
                    if (replica.body != null) replica.body.renderer.enabled = false;
                    if (replica.shadow != null) replica.shadow.renderer.enabled = false;
                }
                port.Replicas.Remove(id);
            }
            port.Waiting.Remove(id); port.Sources.Remove(id); port.Pending.Remove(id); port.Finished.Add(id);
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
        internal static GullOutroCrowSnapshot SnapshotGullOutroCrowForActor(GullOutroPort port, int id)
        {
            GullOutroCrowSnapshot snapshot = new GullOutroCrowSnapshot();
            snapshot.id = -1;
            snapshot.firstSprite = -1;
            if (id < 0 && port.Replicas.Count == 1)
            {
                // Fallback: a single live replica can still be addressed when the enemy table no longer
                // maps the actor (the client keeps its replica flagged Normal, so this is only a safety net).
                foreach (KeyValuePair<int, GullOutroReplica> only in port.Replicas) { id = only.Key; break; }
            }
            GullOutroReplica replica;
            if (id < 0 || !port.Replicas.TryGetValue(id, out replica)) return snapshot;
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

        internal static void ClearGullOutro(GullOutroPort port)
        {
            port.Ids.Clear();
            port.Ids.AddRange(port.Replicas.Keys);
            foreach (int id in port.Ids) FinishGullOutro(port, id);
            port.Waiting.Clear(); port.Sources.Clear(); port.Pending.Clear(); port.Finished.Clear(); port.SampleAt = 0f;
        }
    }
}
