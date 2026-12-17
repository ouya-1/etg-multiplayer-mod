using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class StatueEyeOwner
        {
            public AIActor actor;
            public BossStatueController statue;
            public uint nextId;
            public float visibleAt = -1000f;
            public readonly Dictionary<tk2dSprite, uint> sources = new Dictionary<tk2dSprite, uint>();
        }
        private sealed class StatueEyeView
        {
            public readonly Dictionary<uint, ReplaySpriteMesh> meshes = new Dictionary<uint, ReplaySpriteMesh>();
            public AIActor actor;
            public uint sequence;
            public ChargeTemplate template;
            public readonly Dictionary<uint, tk2dSprite> sprites = new Dictionary<uint, tk2dSprite>();
        }
        private readonly Dictionary<int, StatueEyeOwner> statueEyeOwners = new Dictionary<int, StatueEyeOwner>();
        private sealed class StatueEyeTailState
        {
            public readonly Dictionary<int, StatueEyeView> statueEyeViews = new Dictionary<int, StatueEyeView>();
            public readonly List<int> statueEyeIds = new List<int>();
            public float statueEyeAt;
            public uint statueEyeSequence;
            public int statueEyeSent, statueEyeDrawn, statueEyeReceived;
        }

        private readonly StatueEyeTailState statueEyeTailState = new StatueEyeTailState();
        private readonly BeholsterChargeWire.Replay statueEyeReplay = new BeholsterChargeWire.Replay();
        private int statueEyeErrors;

        private static BossStatuesIntroDoer StatueEyeIntro(RoomHandler room)
        {
            GenericIntroDoer intro = FindRoomBossPresentationIntro(room);
            // SpecificIntroDoer is a separate component, NOT a GenericIntroDoer subtype.
            return intro == null ? null : intro.GetComponent<BossStatuesIntroDoer>();
        }
        private void StatueEyeFailed(Exception error)
        { if (++statueEyeErrors <= 8) LogBoth("Statue eye observation/render failed: " + error); }
        private void TickStatueEyeGlow()
        {
            float now = Time.unscaledTime;
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                statueEyeTailState.statueEyeIds.Clear();
                statueEyeTailState.statueEyeIds.AddRange(statueEyeTailState.statueEyeViews.Keys);
                foreach (int id in statueEyeTailState.statueEyeIds) DestroyStatueEyeView(id);
                ClearStatueTrailGlow();
                return;
            }
            if (!IsClient && !HasLiveBosses && statueEyeOwners.Count == 0 && statueTrailOwners.Count == 0) return;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            RoomHandler room = player == null ? null : player.CurrentRoom;
            TickStatueTrailGlow(now, room);
            if (IsClient)
            {
                foreach (KeyValuePair<ushort, BeholsterChargeWire.Replay.Entry> pair in statueEyeReplay.Entries)
                {
                    EnemyState state;
                    // Intro deliberately sets IsGone. Do not copy the combat-visible gate.
                    if (!IsEnemyTombstoned(pair.Key) && BeholsterChargeWire.Fresh(pair.Value.At, now)
                        && enemyStates.TryGetValue(pair.Key, out state) && state.floor == myFloor
                        && state.actor != null && state.actor.gameObject.activeInHierarchy
                        && StatueEyeReplicaInRoom(state, room) && state.actor.healthHaver != null
                        && !state.actor.healthHaver.IsDead)
                    {
                        try { DrawStatueEye(pair.Key, state.actor, pair.Value.Frame, room); }
                        catch (Exception error) { DestroyStatueEyeView(pair.Key); StatueEyeFailed(error); }
                    }
                    else DestroyStatueEyeView(pair.Key);
                }
                return;
            }
            if (!hosting || now < statueEyeTailState.statueEyeAt) return;
            statueEyeTailState.statueEyeAt = now + BeholsterChargeWire.SampleInterval;
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
            {
                AIActor actor = pair.Value.actor;
                if (actor == null || pair.Value.floor != hostFloorCounter || actor.ParentRoom != room) continue;
                BossStatueController statue = actor.GetComponent<BossStatueController>();
                if (statue == null) continue;
                StatueEyeOwner owner;
                if (!statueEyeOwners.TryGetValue(pair.Key, out owner) || owner.actor != actor)
                {
                    if (statueEyeOwners.Count >= 8) continue;
                    statueEyeOwners[pair.Key] = owner = new StatueEyeOwner { actor = actor, statue = statue };
                }
                try { SampleStatueEye(pair.Key, owner, now); }
                catch (Exception error) { StatueEyeFailed(error); }
            }
            statueEyeTailState.statueEyeIds.Clear();
            foreach (KeyValuePair<int, StatueEyeOwner> pair in statueEyeOwners)
                if (!enemyStates.ContainsKey(pair.Key) || pair.Value.actor == null) statueEyeTailState.statueEyeIds.Add(pair.Key);
            foreach (int id in statueEyeTailState.statueEyeIds) statueEyeOwners.Remove(id);
        }
        private static bool StatueEyeReplicaInRoom(EnemyState state, RoomHandler room)
        {
            // Display-only replicas intentionally never call ConfigureOnPlacement,
            // hence ParentRoom is null. Resolve the authoritative position without
            // registering a native enemy or accepting nearest-room/out-of-map guesses.
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (room == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y));
            return gm.Dungeon.data.CheckInBoundsAndValid(cell)
                && gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) == room;
        }
        private void SampleStatueEye(int id, StatueEyeOwner owner, float now)
        {
            BossStatuesIntroDoer intro = owner.statue.GetComponentInParent<BossStatuesIntroDoer>();
            foreach (tk2dSprite source in new List<tk2dSprite>(owner.sources.Keys))
                if (source == null || !source.gameObject.activeInHierarchy
                    || source.GetComponentInParent<BossStatueController>() != owner.statue) owner.sources.Remove(source);
            bool alive = owner.actor.healthHaver != null && !owner.actor.healthHaver.IsDead;
            if (alive && intro != null && intro.eyeVfx != null && !intro.IsIntroFinished)
                intro.eyeVfx.ForEach(delegate(GameObject go) {
                    if (go == null || !go.activeInHierarchy) return;
                    foreach (tk2dSprite sprite in go.GetComponentsInChildren<tk2dSprite>(true))
                    {
                        if (sprite == null || sprite.IsOutlineSprite || owner.sources.ContainsKey(sprite)
                            || sprite.GetComponentInParent<BossStatueController>() != owner.statue) continue;
                        if (owner.sources.Count >= 8) throw new InvalidOperationException("Statue eye source capacity");
                        if (++owner.nextId == 0) ++owner.nextId;
                        owner.sources.Add(sprite, owner.nextId);
                    }
                });
            List<BeholsterChargeWire.Sprite> sprites = new List<BeholsterChargeWire.Sprite>();
            foreach (KeyValuePair<tk2dSprite, uint> pair in owner.sources)
            {
                tk2dSprite sprite = pair.Key;
                if (!alive || intro == null || intro.IsIntroFinished || sprite == null || !sprite.gameObject.activeInHierarchy
                    || sprite.renderer == null || !sprite.renderer.enabled || sprite.Collection == null
                    || sprite.spriteId < 0 || sprite.spriteId > ushort.MaxValue) continue;
                Vector3 pos = sprite.transform.position, scale = sprite.transform.lossyScale;
                Color32 color = sprite.color;
                sprites.Add(new BeholsterChargeWire.Sprite { Id = pair.Value, Kind = BeholsterChargeWire.Up,
                    Collection = BossChildrenWire.Key(sprite.Collection.name), Frame = (ushort)sprite.spriteId,
                    Flags = (byte)((sprite.FlipX ? 1 : 0) | (sprite.FlipY ? 2 : 0) | (sprite.IsPerpendicular ? 4 : 0)),
                    X = pos.x, Y = pos.y, Z = pos.z, Angle = sprite.transform.eulerAngles.z,
                    ScaleX = scale.x, ScaleY = scale.y, Height = sprite.HeightOffGround,
                    R = color.r, G = color.g, B = color.b, A = color.a });
            }
            if (sprites.Count > 0) owner.visibleAt = now;
            else if (now - owner.visibleAt > BeholsterChargeWire.EndReplayFor) return;
            if (++statueEyeTailState.statueEyeSequence == 0) ++statueEyeTailState.statueEyeSequence;
            byte[] packet = StatueEyeWire.Encode(new BeholsterChargeWire.Frame {
                Enemy = (ushort)id, Sequence = statueEyeTailState.statueEyeSequence, Sprites = sprites.ToArray() }, ProtocolRevision);
            if (packet == null) throw new InvalidOperationException("Statue eye frame rejected");
            if (BroadcastWorldPacket(packet) && ++statueEyeTailState.statueEyeSent <= 24)
                LogBoth("STATUE EYE emit enemy=" + id + " seq=" + statueEyeTailState.statueEyeSequence + " sprites=" + sprites.Count);
        }
        private void HandleStatueEye(byte[] packet)
        {
            // 0xB6 carries two payload shapes distinguished by the variant byte at [5];
            // route before decoding so a combat trail frame is never mis-read as intro
            // sprite eyes (and vice versa).
            if (!IsClient || !sessionStarted) return;
            if (StatueEyeWire.Variant(packet) == StatueTrailWire.Variant) { HandleStatueTrail(packet); return; }
            BeholsterChargeWire.Frame frame;
            if (StatueEyeWire.TryRead(packet, ProtocolRevision, out frame))
            {
                bool accepted = statueEyeReplay.Accept(frame, Time.unscaledTime, IsEnemyTombstoned(frame.Enemy));
                if (++statueEyeTailState.statueEyeReceived <= 24)
                    LogBoth("STATUE EYE rx enemy=" + frame.Enemy + " seq=" + frame.Sequence
                        + " sprites=" + frame.Sprites.Length + " accepted=" + accepted);
            }
        }
        private static ChargeTemplate StatueEyeTemplate(RoomHandler room)
        {
            ChargeTemplate template = new ChargeTemplate();
            BossStatuesIntroDoer intro = StatueEyeIntro(room);
            VFXPool pool = intro == null ? null : intro.eyeVfx;
            if (pool == null || pool.effects == null || pool.effects.Length != 1 || pool.effects[0] == null
                || pool.effects[0].effects == null || pool.effects[0].effects.Length != 1
                || pool.effects[0].effects[0] == null || pool.effects[0].effects[0].effect == null)
            { template.valid = false; return template; }
            tk2dBaseSprite[] sprites = pool.effects[0].effects[0].effect.GetComponentsInChildren<tk2dBaseSprite>(true);
            if (sprites.Length != 1 || !(sprites[0] is tk2dSprite) || sprites[0].renderer == null)
            { template.valid = false; return template; }
            template.source = (tk2dSprite)sprites[0];
            AddChargeCollection(template, template.source.Collection);
            tk2dSpriteAnimator animator = template.source.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) AddChargeCollection(template, frame.spriteCollection);
            return template;
        }
        private void DrawStatueEye(int id, AIActor actor, BeholsterChargeWire.Frame frame, RoomHandler room)
        {
            StatueEyeView view;
            if (!statueEyeTailState.statueEyeViews.TryGetValue(id, out view) || view.actor != actor)
            {
                DestroyStatueEyeView(id);
                statueEyeTailState.statueEyeViews[id] = view = new StatueEyeView { actor = actor, template = StatueEyeTemplate(room) };
            }
            if (view.sequence == frame.Sequence) return;
            ChargeTemplate template = view.template;
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                tk2dSpriteCollectionData collection;
                if (!template.valid || !template.collections.TryGetValue(part.Collection, out collection)
                    || collection == null || collection.spriteDefinitions == null || part.Frame >= collection.spriteDefinitions.Length
                    || collection.spriteDefinitions[part.Frame] == null || ChargeCreatesCollider(collection.spriteDefinitions[part.Frame]))
                    throw new InvalidOperationException("Statue eye resource rejected enemy=" + id);
            }
            HashSet<uint> used = new HashSet<uint>();
            foreach (BeholsterChargeWire.Sprite part in frame.Sprites)
            {
                used.Add(part.Id);
                tk2dSprite sprite;
                if (!view.sprites.TryGetValue(part.Id, out sprite) || sprite == null)
                {
                    GameObject go = new GameObject("EtgmStatueEye_" + id + "_" + part.Id);
                    go.layer = template.source.gameObject.layer;
                    sprite = go.AddComponent<tk2dSprite>();
                    sprite.renderer.enabled = false;
                    sprite.SetSprite(template.collections[part.Collection], part.Frame);
                    sprite.usesOverrideMaterial = template.source.usesOverrideMaterial;
                    if (sprite.usesOverrideMaterial) sprite.renderer.sharedMaterial = template.source.renderer.sharedMaterial;
                    sprite.ignoresTiltworldDepth = true;
                    view.sprites[part.Id] = sprite;
                }
                sprite.SetSprite(template.collections[part.Collection], part.Frame);
                sprite.transform.position = new Vector3(part.X, part.Y, part.Z);
                sprite.transform.rotation = Quaternion.Euler(0, 0, part.Angle);
                sprite.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1f);
                sprite.HeightOffGround = part.Height;
                sprite.FlipX = (part.Flags & 1) != 0; sprite.FlipY = (part.Flags & 2) != 0;
                ReplaySpriteMesh.For(view.meshes, part.Id).Apply(sprite, (part.Flags & 4) != 0);
                sprite.color = new Color32(part.R, part.G, part.B, part.A);
                sprite.UpdateZDepthAttached(part.Z + part.Height, part.Y, sprite.IsPerpendicular);
                sprite.renderer.enabled = true;
            }
            foreach (uint key in new List<uint>(view.sprites.Keys))
                if (!used.Contains(key)) { DestroyChargeSprite(view.sprites[key]); view.sprites.Remove(key); view.meshes.Remove(key); }
            view.sequence = frame.Sequence;
            if (++statueEyeTailState.statueEyeDrawn <= 24) LogBoth("STATUE EYE draw enemy=" + id + " seq=" + frame.Sequence + " sprites=" + frame.Sprites.Length);
        }
        private void DestroyStatueEyeView(int id)
        {
            StatueEyeView view;
            if (statueEyeTailState.statueEyeViews.TryGetValue(id, out view))
                foreach (tk2dSprite sprite in view.sprites.Values) DestroyChargeSprite(sprite);
            statueEyeTailState.statueEyeViews.Remove(id);
        }
        private void ClearStatueEyeGlow()
        {
            statueEyeTailState.statueEyeIds.Clear();
            statueEyeTailState.statueEyeIds.AddRange(statueEyeTailState.statueEyeViews.Keys);
            foreach (int id in statueEyeTailState.statueEyeIds) DestroyStatueEyeView(id);
            statueEyeOwners.Clear(); statueEyeReplay.Clear(); statueEyeTailState.statueEyeAt = 0;
            ClearStatueTrailGlow();
        }
    }
}
