using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class HostEnemyLaser
        {
            public int id;
            public AIActor actor;
            public Gun gun;
            public tk2dTiledSprite source;
            public EnemyLaserWire.Frame last;
            public float sentAt = -1000f;
            public float visibleAt = -1000f;
        }

        private sealed class EnemyLaserTemplate
        {
            public tk2dTiledSprite sprite;
            public bool valid = true;
            public readonly Dictionary<uint, tk2dSpriteCollectionData> collections =
                new Dictionary<uint, tk2dSpriteCollectionData>();
        }

        private sealed class EnemyLaserView
        {
            public tk2dTiledSprite sprite;
            public readonly ReplaySpriteMesh mesh = new ReplaySpriteMesh();
            public bool green;
            public float usedAt;
        }

        private readonly Dictionary<int, HostEnemyLaser> hostEnemyLasers = new Dictionary<int, HostEnemyLaser>();

        private sealed class EnemyLaserSightsState
        {
            internal readonly Dictionary<Gun, HostEnemyLaser> hostEnemyLaserGuns = new Dictionary<Gun, HostEnemyLaser>();
            internal readonly Dictionary<AIActor, int> hostEnemyLaserCandidates = new Dictionary<AIActor, int>();
            internal readonly List<AIActor> enemyLaserCandidateExpired = new List<AIActor>();
            internal readonly EnemyLaserWire.Replay enemyLaserReplay = new EnemyLaserWire.Replay();
            internal readonly PoseBufferSlot sendBuffer = new PoseBufferSlot(EnemyLaserWire.PacketSize);
            internal readonly Dictionary<bool, EnemyLaserTemplate> enemyLaserTemplates = new Dictionary<bool, EnemyLaserTemplate>();
            internal readonly List<int> enemyLaserExpired = new List<int>();
            internal uint enemyLaserSequence;
            internal float enemyLaserSampleTimer, enemyLaserDiagAt;
            internal int enemyLaserSent, enemyLaserReceived, enemyLaserRejected, enemyLaserCreated;
            internal int enemyLaserResourceMisses, enemyLaserBegins;
        }

        private readonly EnemyLaserSightsState laserState = new EnemyLaserSightsState();
        private readonly Dictionary<int, EnemyLaserView> enemyLaserViews = new Dictionary<int, EnemyLaserView>();

        private void InstallEnemyLaserHooks(Harmony harmony)
        {
            BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo aim = typeof(Gun).GetMethod("HandleAimRotation", flags);
            MethodInfo countdown = typeof(LaserSightController).GetMethod("UpdateCountdown", flags);
            MethodInfo reset = typeof(LaserSightController).GetMethod("ResetCountdown", flags);
            if (aim == null || countdown == null || reset == null)
                throw new MissingMethodException("Enemy laser sight native observation hooks");
            harmony.Patch(aim, postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyGunLaserPostfix"));
            HarmonyMethod visual = new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyLaserVisualPostfix");
            harmony.Patch(countdown, postfix: visual);
            harmony.Patch(reset, postfix: visual);
        }

        public static void EnemyGunLaserPostfix(Gun __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;
            plugin.ObserveEnemyLaserGun(__instance);
        }

        public static void EnemyLaserVisualPostfix(LaserSightController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || __instance == null) return;
            // Read AFTER the native countdown/flash/reset. No local countdown is
            // guessed and neither the native controller nor its animator is cloned.
            plugin.ObserveEnemyLaserGun(__instance.GetComponentInParent<Gun>());
        }

        private void RegisterEnemyLaserCandidate(int id, EnemyState state)
        {
            AIActor actor = state.actor;
            Gun gun = actor.aiShooter != null ? actor.aiShooter.CurrentGun : null;
            if (gun != null && gun.LaserSight != null) laserState.hostEnemyLaserCandidates[actor] = id;
        }

        private void ObserveEnemyLaserGun(Gun gun)
        {
            if (gun == null) return;
            HostEnemyLaser known;
            bool tracked = laserState.hostEnemyLaserGuns.TryGetValue(gun, out known);
            tk2dBaseSprite source = gun.LaserSight;
            if (!tracked && source == null) return;
            AIActor actor = gun.CurrentOwner as AIActor;
            if (actor == null || actor.CompanionOwner != null) return;
            int id;
            if (tracked && known.actor == actor) id = known.id;
            else if (!laserState.hostEnemyLaserCandidates.TryGetValue(actor, out id))
            {
                if (!TryFindEnemyActor(actor, out id)) return;
                laserState.hostEnemyLaserCandidates[actor] = id;
            }
            if ((tracked || (source.renderer != null && source.renderer.enabled)) && CanCreateEnemyDummies())
                CaptureEnemyLaser(id, actor, gun);
        }

        private void CaptureEnemyLaser(int id, AIActor actor, Gun gun)
        {
            EnemyState authority;
            if (IsClient || !hosting || !sessionStarted || id < 0 || id > ushort.MaxValue
                || !enemyStates.TryGetValue(id, out authority) || authority.actor != actor
                || authority.floor != hostFloorCounter) return;
            HostEnemyLaser state;
            bool tracked = hostEnemyLasers.TryGetValue(id, out state);
            bool alive = actor != null && actor.CompanionOwner == null && !actor.IsGone
                && actor.healthHaver != null && !actor.healthHaver.IsDead;
            tk2dTiledSprite source = alive && gun != null ? gun.LaserSight as tk2dTiledSprite : null;
            bool visible = source != null && source.Collection != null && source.renderer != null
                && source.renderer.enabled && source.gameObject.activeInHierarchy
                && source.spriteId >= 0 && source.spriteId <= ushort.MaxValue;
            if (!tracked)
            {
                if (!visible || hostEnemyLasers.Count >= EnemyLaserWire.MaxTracked) return;
                state = new HostEnemyLaser { id = id, actor = actor };
                hostEnemyLasers.Add(id, state);
            }
            if (state.gun != gun)
            {
                if (!ReferenceEquals(state.gun, null)) laserState.hostEnemyLaserGuns.Remove(state.gun);
                state.gun = gun;
                if (gun != null) laserState.hostEnemyLaserGuns[gun] = state;
            }
            state.actor = actor;
            float now = Time.unscaledTime;
            if (visible) state.visibleAt = now;
            byte flags = visible ? (byte)(EnemyLaserWire.Visible
                | (gun.LaserSightIsGreen ? EnemyLaserWire.Green : 0)
                | (source.FlipX ? EnemyLaserWire.FlipX : 0)
                | (source.FlipY ? EnemyLaserWire.FlipY : 0)
                | (source.IsPerpendicular ? EnemyLaserWire.Perpendicular : 0)) : (byte)0;
            bool edge = state.last.Sequence == 0 || state.last.Flags != flags
                || (visible && (state.source != source || state.last.SpriteId != source.spriteId));
            if (!edge && (now - state.sentAt < EnemyLaserWire.SampleInterval
                || (!visible && now - state.visibleAt > EnemyLaserWire.EndReplayFor))) return;

            EnemyLaserWire.Frame frame = new EnemyLaserWire.Frame { EnemyId = (ushort)id, Flags = flags };
            if (visible)
            {
                Vector3 offset = source.transform.position - actor.transform.position;
                Vector3 scale = source.transform.lossyScale;
                frame.X = offset.x; frame.Y = offset.y; frame.Z = offset.z;
                frame.Angle = source.transform.eulerAngles.z;
                frame.Length = source.dimensions.x; frame.Width = source.dimensions.y;
                frame.Height = source.HeightOffGround; frame.ScaleX = scale.x; frame.ScaleY = scale.y;
                frame.Collection = BossChildrenWire.Key(source.Collection.name);
                frame.SpriteId = (ushort)source.spriteId;
                Color32 color = source.color;
                frame.R = color.r; frame.G = color.g; frame.B = color.b; frame.A = color.a;
            }
            if (++laserState.enemyLaserSequence == 0) laserState.enemyLaserSequence++;
            frame.Sequence = laserState.enemyLaserSequence;
            byte[] packet = laserState.sendBuffer.Rent(EnemyLaserWire.PacketSize);
            try
            {
                if (EnemyLaserWire.EncodeInto(frame, ProtocolRevision, packet) == null || !BroadcastWorldPacket(packet)) return;
            }
            finally { laserState.sendBuffer.Return(packet); }
            if (visible && (state.last.Flags & EnemyLaserWire.Visible) == 0
                && ++laserState.enemyLaserBegins <= 24)
                LogBoth("Enemy laser begin id=" + id + " guid=" + actor.EnemyGuid
                    + " green=" + gun.LaserSightIsGreen + " length=" + frame.Length);
            state.last = frame; state.source = source; state.sentAt = now;
            laserState.enemyLaserSent++;
        }

        private void HandleEnemyLaser(byte[] packet)
        {
            if (!IsClient || !sessionStarted) return;
            EnemyLaserWire.Frame frame;
            if (!EnemyLaserWire.TryRead(packet, ProtocolRevision, out frame)
                || !laserState.enemyLaserReplay.Accept(frame, Time.unscaledTime, IsEnemyTombstoned(frame.EnemyId)))
            { laserState.enemyLaserRejected++; return; }
            laserState.enemyLaserReceived++;
        }

        private static void AddEnemyLaserCollection(EnemyLaserTemplate template, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            uint key = BossChildrenWire.Key(collection.name);
            tk2dSpriteCollectionData previous;
            if (key == 0 || (template.collections.TryGetValue(key, out previous) && previous.name != collection.name))
                template.valid = false;
            else template.collections[key] = collection;
        }

        private EnemyLaserTemplate GetEnemyLaserTemplate(bool green)
        {
            EnemyLaserTemplate template;
            if (laserState.enemyLaserTemplates.TryGetValue(green, out template)) return template;
            template = new EnemyLaserTemplate();
            laserState.enemyLaserTemplates[green] = template;
            string path = "Global VFX/VFX_LaserSight_Enemy" + (green ? "_Green" : "");
            GameObject prefab = BraveResources.Load(path) as GameObject;
            template.sprite = prefab != null ? prefab.GetComponent<tk2dTiledSprite>() : null;
            if (template.sprite == null) { template.valid = false; return template; }
            AddEnemyLaserCollection(template, template.sprite.Collection);
            tk2dSpriteAnimator animator = prefab.GetComponent<tk2dSpriteAnimator>();
            if (animator != null && animator.Library != null && animator.Library.clips != null)
                foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                    if (clip != null && clip.frames != null)
                        foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                            if (frame != null) AddEnemyLaserCollection(template, frame.spriteCollection);
            return template;
        }

        private bool DrawEnemyLaser(EnemyLaserWire.Frame frame, AIActor actor)
        {
            bool green = (frame.Flags & EnemyLaserWire.Green) != 0;
            EnemyLaserTemplate template = GetEnemyLaserTemplate(green);
            tk2dSpriteCollectionData collection;
            if (!template.valid || !template.collections.TryGetValue(frame.Collection, out collection)
                || collection == null || collection.spriteDefinitions == null
                || frame.SpriteId >= collection.spriteDefinitions.Length
                || collection.spriteDefinitions[frame.SpriteId] == null)
            {
                if (++laserState.enemyLaserResourceMisses <= 8)
                    LogBoth("Enemy laser resource rejected id=" + frame.EnemyId + " green=" + green
                        + " collection=" + frame.Collection + " sprite=" + frame.SpriteId);
                HideEnemyLaser(frame.EnemyId);
                return false;
            }
            EnemyLaserView view;
            if (!enemyLaserViews.TryGetValue(frame.EnemyId, out view) || view.sprite == null || view.green != green)
            {
                DestroyEnemyLaserView(frame.EnemyId);
                GameObject go = new GameObject("EtgmEnemyLaser_" + frame.EnemyId);
                go.layer = template.sprite.gameObject.layer;
                tk2dTiledSprite sprite = go.AddComponent<tk2dTiledSprite>();
                sprite.renderer.enabled = false;
                sprite.CreateBoxCollider = false;
                // Changing the anchor immediately rebuilds native tiled geometry.
                sprite.SetSprite(collection, frame.SpriteId);
                sprite.anchor = template.sprite.anchor;
                sprite.usesOverrideMaterial = template.sprite.usesOverrideMaterial;
                if (sprite.usesOverrideMaterial && template.sprite.renderer != null)
                    sprite.renderer.sharedMaterial = template.sprite.renderer.sharedMaterial;
                view = new EnemyLaserView { sprite = sprite, green = green };
                enemyLaserViews[frame.EnemyId] = view;
                laserState.enemyLaserCreated++;
            }
            // Only a fresh tiled sprite is created. No LaserSightController,
            // animator, projectile, rigidbody, native raycast or damage callback.
            tk2dTiledSprite sight = view.sprite;
            if (sight.Collection != collection || sight.spriteId != frame.SpriteId)
                sight.SetSprite(collection, frame.SpriteId);
            sight.transform.position = actor.transform.position + new Vector3(frame.X, frame.Y, frame.Z);
            sight.transform.rotation = Quaternion.Euler(0f, 0f, frame.Angle);
            sight.transform.localScale = new Vector3(frame.ScaleX, frame.ScaleY, 1f);
            sight.dimensions = new Vector2(frame.Length, frame.Width);
            sight.FlipX = (frame.Flags & EnemyLaserWire.FlipX) != 0;
            sight.FlipY = (frame.Flags & EnemyLaserWire.FlipY) != 0;
            view.mesh.Apply(sight, (frame.Flags & EnemyLaserWire.Perpendicular) != 0);
            sight.HeightOffGround = frame.Height;
            sight.color = new Color32(frame.R, frame.G, frame.B, frame.A);
            sight.UpdateZDepth();
            sight.renderer.enabled = true;
            view.usedAt = Time.unscaledTime;
            return true;
        }

        private void HideEnemyLaser(int id)
        {
            EnemyLaserView view;
            if (enemyLaserViews.TryGetValue(id, out view) && view.sprite != null && view.sprite.renderer != null)
                view.sprite.renderer.enabled = false;
        }

        private void DestroyEnemyLaserView(int id)
        {
            EnemyLaserView view;
            if (enemyLaserViews.TryGetValue(id, out view))
            {
                if (view.sprite != null)
                {
                    view.sprite.renderer.enabled = false;
                    UnityEngine.Object.Destroy(view.sprite.gameObject);
                }
                enemyLaserViews.Remove(id);
            }
        }

        private void TickEnemyLaserSights(float dt)
        {
            if (!sessionStarted || !CanCreateEnemyDummies())
            {
                foreach (int id in enemyLaserViews.Keys) HideEnemyLaser(id);
                return;
            }
            float now = Time.unscaledTime;
            if (!IsClient)
            {
                if (!hosting) return;
                laserState.enemyLaserSampleTimer += dt;
                if (laserState.enemyLaserSampleTimer < EnemyLaserWire.SampleInterval) return;
                laserState.enemyLaserSampleTimer = 0f;
                // Periodic samples repair dropped edges and catch gun visibility or
                // destruction paths which do not call ResetCountdown.
                laserState.enemyLaserCandidateExpired.Clear();
                foreach (KeyValuePair<AIActor, int> pair in laserState.hostEnemyLaserCandidates)
                {
                    EnemyState state;
                    if (!enemyStates.TryGetValue(pair.Value, out state) || !ReferenceEquals(state.actor, pair.Key))
                    { laserState.enemyLaserCandidateExpired.Add(pair.Key); continue; }
                    AIActor actor = state.actor;
                    Gun gun = actor != null && actor.aiShooter != null ? actor.aiShooter.CurrentGun : null;
                    CaptureEnemyLaser(pair.Value, actor, gun);
                }
                foreach (AIActor actor in laserState.enemyLaserCandidateExpired) laserState.hostEnemyLaserCandidates.Remove(actor);
                laserState.enemyLaserExpired.Clear();
                foreach (int id in hostEnemyLasers.Keys)
                    if (!enemyStates.ContainsKey(id)) laserState.enemyLaserExpired.Add(id);
                foreach (int id in laserState.enemyLaserExpired) DropEnemyLaser(id);
            }
            else
            {
                foreach (EnemyLaserWire.Replay.Entry entry in laserState.enemyLaserReplay)
                {
                    ushort enemyId = entry.Frame.EnemyId;
                    EnemyState state;
                    bool present = enemyStates.TryGetValue(enemyId, out state) && state.actor != null
                        && state.floor == myFloor && state.actor.gameObject.activeInHierarchy
                        && state.actor.healthHaver != null && !state.actor.healthHaver.IsDead && !state.actor.IsGone;
                    if (EnemyLaserWire.CanDraw(entry.Frame, entry.ReceivedAt, now, present,
                        IsEnemyTombstoned(enemyId), present && state.visible && !state.gunHidden))
                        DrawEnemyLaser(entry.Frame, state.actor);
                    else HideEnemyLaser(enemyId);
                }
                laserState.enemyLaserExpired.Clear();
                foreach (KeyValuePair<int, EnemyLaserView> pair in enemyLaserViews)
                    if (now - pair.Value.usedAt > 2f) laserState.enemyLaserExpired.Add(pair.Key);
                foreach (int id in laserState.enemyLaserExpired) DestroyEnemyLaserView(id);
            }
            if (verboseLogs && now - laserState.enemyLaserDiagAt > 10f && (laserState.enemyLaserSent != 0 || laserState.enemyLaserReceived != 0))
            {
                laserState.enemyLaserDiagAt = now;
                LogBoth("Enemy laser sync tx=" + laserState.enemyLaserSent + " rx=" + laserState.enemyLaserReceived
                    + " rejected=" + laserState.enemyLaserRejected + " created=" + laserState.enemyLaserCreated
                    + " views=" + enemyLaserViews.Count + " resources=" + laserState.enemyLaserResourceMisses);
            }
        }

        private void DropEnemyLaser(int id)
        {
            HostEnemyLaser state;
            if (hostEnemyLasers.TryGetValue(id, out state))
            {
                if (!ReferenceEquals(state.gun, null)) laserState.hostEnemyLaserGuns.Remove(state.gun);
                hostEnemyLasers.Remove(id);
            }
            if (id >= 0 && id <= ushort.MaxValue) laserState.enemyLaserReplay.Remove((ushort)id);
            DestroyEnemyLaserView(id);
        }

        private void ClearEnemyLaserSights()
        {
            foreach (EnemyLaserView view in enemyLaserViews.Values)
                if (view.sprite != null)
                {
                    view.sprite.renderer.enabled = false;
                    UnityEngine.Object.Destroy(view.sprite.gameObject);
                }
            enemyLaserViews.Clear(); laserState.enemyLaserReplay.Clear();
            hostEnemyLasers.Clear(); laserState.hostEnemyLaserGuns.Clear(); laserState.enemyLaserTemplates.Clear();
            laserState.hostEnemyLaserCandidates.Clear(); laserState.enemyLaserCandidateExpired.Clear();
            laserState.enemyLaserExpired.Clear(); laserState.enemyLaserSequence = 0; laserState.enemyLaserSampleTimer = 0f;
        }
    }
}
