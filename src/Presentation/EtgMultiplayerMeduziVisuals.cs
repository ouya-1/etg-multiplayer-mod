using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgMeduziVisual = MeduziPresentationWire.StateMessage;
        private const byte MsgMeduziEvent = MeduziPresentationWire.EventMessage;
        // All Meduzi event families share one wrapping wire sequence per plugin instance.
        private sealed class MeduziEventSequenceCore
        {
            private uint lastMeduziEventSequence;

            internal uint Current { get { return lastMeduziEventSequence; } }

            internal uint Next()
            {
                return unchecked(++lastMeduziEventSequence);
            }
        }

        private readonly MeduziEventSequenceCore meduziEventSequenceCore = new MeduziEventSequenceCore();
        private uint meduziSequence { get { return meduziEventSequenceCore.Current; } }

        [StructLayout(LayoutKind.Explicit)]
        private struct MeduziWord
        {
            [FieldOffset(0)] public uint Unsigned;
            [FieldOffset(0)] public int Signed;
            [FieldOffset(0)] public float Single;
            [FieldOffset(0)] public ushort ShortId;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;

            public void Write(byte[] packet, int offset, int count)
            {
                if (offset < 0) throw new ArgumentOutOfRangeException("offset");
                if ((count != 2 && count != 4) || offset > packet.Length - count)
                    throw new ArgumentException("Invalid Meduzi field size or destination.");
                packet[offset] = B0;
                packet[offset + 1] = B1;
                if (count == 2) return;
                packet[offset + 2] = B2;
                packet[offset + 3] = B3;
            }
        }

        private static void WriteMeduzi(byte[] packet, int offset, uint value)
        {
            new MeduziWord { Unsigned = value }.Write(packet, offset, 4);
        }

        private static void WriteMeduzi(byte[] packet, int offset, int value)
        {
            new MeduziWord { Signed = value }.Write(packet, offset, 4);
        }

        private static void WriteMeduzi(byte[] packet, int offset, float value)
        {
            new MeduziWord { Single = value }.Write(packet, offset, 4);
        }

        private static void WriteMeduzi(byte[] packet, int offset, ushort value)
        {
            new MeduziWord { ShortId = value }.Write(packet, offset, 2);
        }
        private const byte MedGunHand = MeduziPresentationWire.GunHand;
        private const byte MedTransparency = MeduziPresentationWire.Transparency;
        private const byte MedOutline = MeduziPresentationWire.Outline;
        private const byte MedShadow = MeduziPresentationWire.Shadow;
        private const byte MedCrawl = MeduziPresentationWire.Crawl;
        private const byte MedCrawlSprite = MeduziPresentationWire.CrawlSprite;
        private static readonly FieldInfo MeduziStateField = AccessTools.Field(typeof(MeduziUnderwaterBehavior), "m_state");
        private static readonly FieldInfo MeduziTransparencyField = AccessTools.Field(typeof(MeduziUnderwaterBehavior), "m_cachedShader");

        // SequentialAttackBehaviorGroup has AttackBehaviors but no IAttackBehaviorGroup.
        private static void PushMeduziAttacks(AttackBehaviorBase behavior, Stack<AttackBehaviorBase> pending)
        {
            if (behavior == null) return;
            // The shipped FullInspector object exposes this authored list directly; use it
            // before optional interface traversal so a proxy binding cannot hide children.
            if (behavior.GetType().Name == "AttackBehaviorGroup")
            {
                FieldInfo field = AccessTools.Field(behavior.GetType(), "AttackBehaviors");
                IList children = field == null ? null : field.GetValue(behavior) as IList;
                if (children != null && children.Count <= 256)
                    for (int i = 0; i < children.Count; i++)
                    {
                        object item = children[i];
                        if (item == null) continue;
                        FieldInfo child = AccessTools.Field(item.GetType(), "Behavior");
                        if (child != null) pending.Push(child.GetValue(item) as AttackBehaviorBase);
                    }
                return;
            }
            IAttackBehaviorGroup group = behavior is AttackBehaviorGroup ? null : behavior as IAttackBehaviorGroup;
            if (group != null)
            {
                int count = group.Count;
                if (count < 0 || count > 256) return;
                for (int i = 0; i < count; i++) pending.Push(group.GetAttackBehavior(i));
                return;
            }
            SequentialAttackBehaviorGroup sequential = behavior as SequentialAttackBehaviorGroup;
            if (sequential != null && sequential.AttackBehaviors != null)
                for (int i = 0; i < sequential.AttackBehaviors.Count; i++) pending.Push(sequential.AttackBehaviors[i]);
        }

        private static List<MeduziUnderwaterBehavior> FindMeduziUnderwaters(AIActor actor)
        {
            List<MeduziUnderwaterBehavior> result = new List<MeduziUnderwaterBehavior>();
            if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return result;
            Stack<AttackBehaviorBase> pending = new Stack<AttackBehaviorBase>(actor.behaviorSpeculator.AttackBehaviors);
            HashSet<AttackBehaviorBase> visited = new HashSet<AttackBehaviorBase>();
            while (pending.Count > 0)
            {
                AttackBehaviorBase behavior = pending.Pop();
                if (behavior == null || !visited.Add(behavior)) continue;
                if (visited.Count > 256) break;
                MeduziUnderwaterBehavior underwater = behavior as MeduziUnderwaterBehavior;
                if (underwater != null) result.Add(underwater);
                PushMeduziAttacks(behavior, pending);
            }
            return result;
        }

        private static tk2dBaseSprite FindMeduziCrawl(AIActor actor)
        {
            if (actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833") return null;
            return FindMeduziCrawl(FindMeduziUnderwaters(actor));
        }

        private static tk2dBaseSprite FindMeduziCrawl(List<MeduziUnderwaterBehavior> behaviors)
        {
            tk2dBaseSprite result = null;
            for (int i = 0; i < behaviors.Count; i++)
            {
                MeduziUnderwaterBehavior behavior = behaviors[i];
                if (behavior.crawlAnimator == null || behavior.crawlAnimator.sprite == null) continue;
                tk2dBaseSprite sprite = behavior.crawlAnimator.sprite;
                if (sprite.gameObject.activeInHierarchy) return sprite;
                if (result != null && result != sprite) return null;
                result = sprite;
            }
            return result;
        }

        private void BroadcastMeduziVisual(int id, AIActor actor)
        {
            if (actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833") return;
            CaptureMeduziBodyAnimatorState(id, actor);
            List<MeduziUnderwaterBehavior> underwaters = FindMeduziUnderwaters(actor);
            if (meduziVisualState.meduziProbeLogged.Add(-3000000 - id) && actor.behaviorSpeculator != null && actor.behaviorSpeculator.AttackBehaviors != null)
                for (int i = 0; i < actor.behaviorSpeculator.AttackBehaviors.Count; i++)
                {
                    AttackBehaviorBase behavior = actor.behaviorSpeculator.AttackBehaviors[i];
                    if (behavior == null) continue;
                    Type type = behavior.GetType(); string interfaces = "";
                    foreach (Type item in type.GetInterfaces()) interfaces += item.FullName + ";";
                    FieldInfo field = AccessTools.Field(type, "AttackBehaviors");
                    object value = field == null ? null : field.GetValue(behavior);
                    IList children = value as IList;
                    LogBoth("meduzi visual binding type=" + type.AssemblyQualifiedName + " interfaces=" + interfaces
                        + " isGroup=" + (behavior is IAttackBehaviorGroup) + " isUnderwater=" + (behavior is MeduziUnderwaterBehavior)
                        + " field=" + (field != null ? 1 : 0) + " list=" + (children != null ? children.Count : -1));
                }
            tk2dBaseSprite crawl = FindMeduziCrawl(underwaters);
            MeduziUnderwaterBehavior underwater = null;
            bool active = false;
            for (int i = 0; i < underwaters.Count; i++)
            {
                MeduziUnderwaterBehavior behavior = underwaters[i];
                bool ownActive = behavior.crawlSprite != null && behavior.crawlSprite.activeInHierarchy;
                if (ownActive) { underwater = behavior; active = true; }
                if (meduziVisualState.meduziProbeLogged.Add(-1000000 - id * 16 - i) && underwaters.Count <= 8)
                    LogBoth("meduzi visual instance id=" + id + " index=" + i + " active=" + (ownActive ? 1 : 0)
                        + " state=" + MeduziState(behavior) + " speed=" + behavior.crawlSpeed
                        + " crawl=" + (behavior.crawlSprite != null ? behavior.crawlSprite.name : "-")
                        + " sprite=" + (behavior.crawlAnimator != null && behavior.crawlAnimator.sprite != null ? behavior.crawlAnimator.sprite.spriteId : -1));
            }
            if (underwater == null)
                for (int i = 0; i < underwaters.Count; i++)
                {
                    MeduziUnderwaterBehavior behavior = underwaters[i];
                    if (behavior.crawlAnimator != null && behavior.crawlAnimator.sprite == crawl && MeduziState(behavior) != 0)
                    { underwater = behavior; break; }
                }
            if (underwater == null && underwaters.Count > 0) underwater = underwaters[0];
            byte state = underwater == null ? (byte)0 : MeduziState(underwater);
            tk2dSprite shadowSprite = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
            float shadow = shadowSprite != null ? Mathf.Clamp01(shadowSprite.color.a) : 0f;
            bool crawlActive = crawl != null && crawl.gameObject.activeInHierarchy;
            bool crawlVisible = crawlActive && crawl.renderer != null && crawl.renderer.enabled;
            Gun currentGun = actor.aiShooter != null ? actor.aiShooter.CurrentGun : null;
            bool gun = currentGun != null && currentGun.sprite != null && currentGun.sprite.renderer != null && currentGun.sprite.renderer.enabled;
            if (meduziVisualState.meduziProbeLogged.Add(-2000000 - id))
                LogBoth("meduzi shooter host id=" + id + " aiShooter=" + (actor.aiShooter != null ? 1 : 0)
                    + " equipped=" + (actor.aiShooter == null ? -2 : actor.aiShooter.equippedGunId)
                    + " current=" + (currentGun == null ? "-" : currentGun.name)
                    + " gunRenderer=" + (gun ? 1 : 0)
                    + " hand=" + (actor.aiShooter == null || actor.aiShooter.handObject == null ? "-" : actor.aiShooter.handObject.name));
            if (meduziVisualState.meduziProbeLogged.Add(-4000000 - id) && actor.bulletBank != null)
                for (int i = 0; i < actor.bulletBank.Bullets.Count; i++)
                {
                    AIBulletBank.Entry entry = actor.bulletBank.Bullets[i];
                    if (entry.PlayAudio || !string.IsNullOrEmpty(entry.AudioEvent))
                        LogBoth("meduzi bank resource id=" + id + " index=" + i + " name=" + entry.Name
                            + " playAudio=" + (actor.bulletBank.PlayAudio ? 1 : 0) + " enabled=" + (entry.PlayAudio ? 1 : 0)
                            + " event=" + entry.AudioEvent + " switch=" + entry.AudioSwitch);
                }
            bool transparent = false;
            try
            {
                Shader cached = MeduziTransparencyField != null && underwater != null ? MeduziTransparencyField.GetValue(underwater) as Shader : null;
                Material material = actor.sprite != null && actor.sprite.renderer != null ? actor.sprite.renderer.material : null;
                transparent = cached != null && material != null && material.shader != cached;
            } catch (Exception) { }
            bool outline = false;
            tk2dSprite[] outlines = SpriteOutlineManager.GetOutlineSprites(actor.sprite);
            if (outlines != null) for (int i = 0; i < outlines.Length; i++)
                if (outlines[i] != null && outlines[i].renderer != null) outline |= outlines[i].renderer.enabled;
            byte flags = (byte)((gun ? MedGunHand : 0) | (transparent ? MedTransparency : 0) | (outline ? MedOutline : 0)
                | (underwater != null && shadowSprite != null ? MedShadow : 0) | (crawlActive ? MedCrawl : 0)
                | (crawlVisible ? MedCrawlSprite : 0));
            byte[] packet = new byte[MeduziPresentationWire.StateSize];
            WriteMeduzi(packet, 0, MeduziPresentationWire.Magic);
            packet[4] = MeduziPresentationWire.StateMessage; packet[7] = ProtocolRevision;
            WriteMeduzi(packet, 8, meduziEventSequenceCore.Next());
            WriteMeduzi(packet, 12, (ushort)id);
            packet[14] = flags; packet[15] = state;
            WriteMeduzi(packet, 16, shadow);
            WriteMeduzi(packet, 20, crawlVisible ? crawl.spriteId : -1);
            WriteMeduzi(packet, 24, crawl != null ? crawl.transform.eulerAngles.z : 0f);
            TraceMeduziVisualBody(id, actor);
            BroadcastWorldPacket(packet);
            byte old;
            if (meduziVisualState.meduziProbeLogged.Add(id) || meduziVisualState.meduziLastCapturedFlags.TryGetValue(id, out old) && old != state)
            {
                string key = flags + ":" + state + ":" + (crawlVisible ? crawl.spriteId : -1) + ":" + shadow.ToString("F2");
                meduziVisualState.meduziLastCapturedFlags[id] = state;
                LogBoth("meduzi visual host id=" + id + " underwater=" + underwaters.Count + " active=" + (active ? 1 : 0)
                    + " state=" + state + " crawlActive=" + (crawlActive ? 1 : 0) + " crawlVisible=" + (crawlVisible ? 1 : 0)
                    + " sprite=" + (crawlVisible ? crawl.spriteId : -1) + " rot=" + (crawl != null ? crawl.transform.eulerAngles.z : 0f).ToString("F1")
                    + " shadow=" + shadow.ToString("F2") + " gun=" + (gun ? 1 : 0) + " transparency=" + (transparent ? 1 : 0)
                    + " outline=" + (outline ? 1 : 0) + " key=" + key);
            }
        }

        private static byte MeduziState(MeduziUnderwaterBehavior behavior)
        {
            try { return MeduziStateField == null || behavior == null ? (byte)0 : (byte)(int)MeduziStateField.GetValue(behavior); }
            catch (Exception) { return 0; }
        }

        private sealed class MeduziVisualState
        {
            internal readonly Dictionary<int, uint> meduziVisualSequences = new Dictionary<int, uint>();
            internal readonly Dictionary<int, bool> meduziGunApplied = new Dictionary<int, bool>();
            internal readonly Dictionary<int, byte> meduziLastCapturedFlags = new Dictionary<int, byte>();
            internal readonly HashSet<int> meduziProbeLogged = new HashSet<int>();
            internal readonly Dictionary<tk2dBaseSprite, Material> meduziNormalMaterials = new Dictionary<tk2dBaseSprite, Material>();
            internal readonly HashSet<tk2dBaseSprite> meduziTransparentApplied = new HashSet<tk2dBaseSprite>();
            internal readonly Dictionary<int, MeduziPendingVisual> meduziPendingVisuals = new Dictionary<int, MeduziPendingVisual>();
            internal readonly List<int> meduziPendingExpired = new List<int>();
            internal readonly Dictionary<int, byte> meduziVisualFrames = new Dictionary<int, byte>();
            internal readonly Dictionary<int, float> meduziShadowFrames = new Dictionary<int, float>();
            internal readonly Dictionary<int, float> meduziBodyTraceAt = new Dictionary<int, float>();
        }

        private readonly MeduziVisualState meduziVisualState = new MeduziVisualState();

        private void HandleMeduziVisual(byte[] packet)
        {
            if (!MeduziPresentationWire.ValidState(packet, ProtocolRevision)) return;
            int id = BitConverter.ToUInt16(packet, 12); uint sequence = BitConverter.ToUInt32(packet, 8);
            uint old;
            if (IsEnemyTombstoned(id) || meduziVisualState.meduziVisualSequences.TryGetValue(id, out old) && !BossChildrenWire.IsNewer(sequence, old)) return;
            meduziVisualState.meduziVisualSequences[id] = sequence;
            if (!TryApplyMeduziVisual(id, packet)) meduziVisualState.meduziPendingVisuals[id] = new MeduziPendingVisual { packet=packet, receivedAt=Time.unscaledTime };
            else
            {
                meduziVisualState.meduziPendingVisuals.Remove(id);
                TraceMeduziVisualBody(id, actorForTrace(id));
            }
        }

        private sealed class MeduziPendingVisual
        {
            public byte[] packet;
            public float receivedAt;
        }
        private void EnsureMeduziShooterVisual(AIActor actor)
        {
            if (actor == null || actor.aiShooter == null) return;
            try
            {
                // AIActor.Awake owns this initialization in native code. A replica may have
                // skipped it; create only the authored gun/hands, never run the shooter's Update.
                if (actor.aiShooter.Inventory == null && actor.aiShooter.EquippedGun != null)
                    actor.aiShooter.Initialize();
                actor.aiShooter.enabled = false;
            }
            catch (Exception exception) { if (meduziVisualState.meduziProbeLogged.Add(idForLog(actor))) LogBoth("meduzi shooter visual init failed: " + exception.Message); }
        }

        private static int idForLog(AIActor actor) { return actor == null ? 0 : actor.GetInstanceID(); }

        private void TraceMeduziVisualBody(int id, AIActor actor)
        {
            if (!MeduziAnimationTraceEnabled) return;
            if (actor == null) return;
            float previous;
            if (meduziVisualState.meduziBodyTraceAt.TryGetValue(id, out previous) && Time.unscaledTime - previous < 0.05f) return;
            meduziVisualState.meduziBodyTraceAt[id] = Time.unscaledTime;
            LogMeduziBodyFrame(id, actor, new MeduziAnimationSample { kind=0, name="body" });
        }

        private AIActor actorForTrace(int id)
        {
            AIActor actor;
            return TryGetBossChildrenActor(id, out actor) ? actor : null;
        }

        private bool TryApplyMeduziVisual(int id, byte[] packet)
        {
            AIActor actor;
            if (!TryGetBossChildrenActor(id, out actor) || actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833") return false;
            byte flags = packet[14];
            ApplyMeduziVisual(id, actor, flags, (flags & MedGunHand) != 0, BitConverter.ToSingle(packet, 16));
            MeduziPendingEvent pending;
            if (meduziPendingEvents.TryGetValue(id, out pending))
            {
                meduziPendingEvents.Remove(id);
                if (Time.unscaledTime - pending.receivedAt <= 5f) HandleMeduziEvent(pending.packet);
            }
            return true;
        }

        private void TickMeduziVisuals()
        {
            TickClientMeduziStoneWaves();
            TickMeduziAnimations();
            foreach (KeyValuePair<int, MeduziPendingVisual> entry in meduziVisualState.meduziPendingVisuals)
                if (TryApplyMeduziVisual(entry.Key, entry.Value.packet) || Time.unscaledTime - entry.Value.receivedAt > 5f)
                    meduziVisualState.meduziPendingExpired.Add(entry.Key);
            for (int i = 0; i < meduziVisualState.meduziPendingExpired.Count; i++) meduziVisualState.meduziPendingVisuals.Remove(meduziVisualState.meduziPendingExpired[i]);
            meduziVisualState.meduziPendingExpired.Clear();
            foreach (KeyValuePair<int, byte> entry in meduziVisualState.meduziVisualFrames)
            {
                AIActor actor;
                if (!TryGetBossChildrenActor(entry.Key, out actor) || actor == null) continue;
                bool body = actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled;
                SpriteOutlineManager.ToggleOutlineRenderers(actor.sprite, body && (entry.Value & MedOutline) != 0);
                TraceMeduziVisualBody(entry.Key, actor);
                float alpha;
                tk2dSprite shadowSprite = actor.ShadowObject != null ? actor.ShadowObject.GetComponent<tk2dSprite>() : null;
                if ((entry.Value & MedShadow) != 0 && shadowSprite != null && meduziVisualState.meduziShadowFrames.TryGetValue(entry.Key, out alpha))
                {
                    Color color = shadowSprite.color; color.a = alpha; shadowSprite.color = color;
                }
            }
        }

        private void ApplyMeduziVisual(int id, AIActor actor)
        {
            byte flags;
            if (!meduziVisualState.meduziVisualFrames.TryGetValue(id, out flags)) return;
            float shadow;
            if (!meduziVisualState.meduziShadowFrames.TryGetValue(id, out shadow)) shadow = 1f;
            ApplyMeduziVisual(id, actor, flags, (flags & MedGunHand) != 0, shadow);
        }

        private void ApplyMeduziVisual(int id, AIActor actor, byte flags, bool gunHand, float shadowAlpha)
        {
            EnsureMeduziShooterVisual(actor);
            bool gun;
            if (!meduziVisualState.meduziGunApplied.TryGetValue(id, out gun) || gun != gunHand)
            {
                if (actor.aiShooter != null) actor.aiShooter.ToggleGunAndHandRenderers(gunHand, "EtgmMeduziVisual");
                meduziVisualState.meduziGunApplied[id] = gunHand;
            }
            bool changed = !meduziVisualState.meduziVisualFrames.ContainsKey(id) || meduziVisualState.meduziVisualFrames[id] != flags;
            meduziVisualState.meduziVisualFrames[id] = flags; meduziVisualState.meduziShadowFrames[id] = shadowAlpha;
            if (changed)
            {
                bool body = actor.sprite != null && actor.sprite.renderer != null && actor.sprite.renderer.enabled;
                SpriteOutlineManager.ToggleOutlineRenderers(actor.sprite, body && (flags & MedOutline) != 0);
                ApplyMeduziTransparency(actor, (flags & MedTransparency) != 0);
            }
            BossChildren parts;
            if (bossChildren != null && bossChildren.TryGetValue(id, out parts) && parts.actor == actor)
                foreach (KeyValuePair<uint, BossChildView> pair in parts.parts)
                {
                    BossChildView view = pair.Value;
                    if (view.path == "$etgm-meduzi/crawl/" && view.sprite != null)
                        view.sprite.gameObject.SetActive((flags & MedCrawl) != 0);
                }
            if (changed)
                LogBoth("meduzi visual client id=" + id + " flags=" + flags + " crawl=" + ((flags & MedCrawl) != 0 ? 1 : 0)
                    + " shadow=" + shadowAlpha.ToString("F2") + " gun=" + (gunHand ? 1 : 0)
                    + " transparent=" + ((flags & MedTransparency) != 0 ? 1 : 0) + " outline=" + ((flags & MedOutline) != 0 ? 1 : 0));
        }

        private void ApplyMeduziTransparency(AIActor actor, bool enabled)
        {
            if (actor == null || actor.sprite == null || actor.sprite.renderer == null) return;
            tk2dBaseSprite sprite = actor.sprite;
            if (enabled)
            {
                if (meduziVisualState.meduziTransparentApplied.Add(sprite)) meduziVisualState.meduziNormalMaterials[sprite] = sprite.renderer.material;
                Material material = sprite.renderer.material;
                Shader shader = ShaderCache.Acquire("Brave/LitBlendUber");
                if (shader != null && material.shader != shader) { sprite.usesOverrideMaterial = true; material.shader = shader; }
                return;
            }
            Material original;
            if (!meduziVisualState.meduziTransparentApplied.Remove(sprite) || !meduziVisualState.meduziNormalMaterials.TryGetValue(sprite, out original)) return;
            Material material2 = sprite.renderer.material;
            if (original != null && original.shader != null && material2 != null) material2.shader = original.shader;
            sprite.usesOverrideMaterial = false;
            meduziVisualState.meduziNormalMaterials.Remove(sprite);
        }

        private sealed class MeduziPendingEvent
        {
            public byte[] packet;
            public float receivedAt;
        }
        private sealed class ClientMeduziStoneWave
        {
            public Vector2 center;
            public float maxRadius;
            public float duration;
            public float remaining;
            public float prevWaveDist;
            public float stoneDuration;
        }

        private readonly List<ClientMeduziStoneWave> clientMeduziStoneWaves = new List<ClientMeduziStoneWave>();
        private readonly Dictionary<int, uint> meduziEventSeen = new Dictionary<int, uint>();
        private readonly Dictionary<int, MeduziPendingEvent> meduziPendingEvents = new Dictionary<int, MeduziPendingEvent>();

        private void InstallMeduziPresentationHooks(Harmony harmony)
        {
            // #916: a missing visual hook must not silently skip the intro/bank relay.
            // Native music stays on the boss music channel, never a second local PostEvent.
            TryInstallStartupHook("InstallMeduziBankAudio", () => InstallMeduziBankAudio(harmony));
            InstallMeduziCorpseHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(MeduziStoneEyesBehavior), "AnimationEventTriggered",
                new Type[] { typeof(tk2dSpriteAnimator), typeof(tk2dSpriteAnimationClip), typeof(int) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziStoneEyeEventPostfix"));
            InstallMeduziAnimationHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(Exploder), "DoDistortionWave",
                new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MeduziDistortionExecutionPostfix"));
        }

        private static void MeduziStoneEyeEventPostfix(MeduziStoneEyesBehavior __instance,
            tk2dSpriteAnimationClip clip, int frame)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting) return;
            if (clip == null || frame < 0 || frame >= clip.frames.Length || clip.GetFrame(frame).eventInfo != "fire") return;
            FieldInfo timer = AccessTools.Field(typeof(MeduziStoneEyesBehavior), "m_timer");
            if (__instance.shootPoint == null || timer == null || (float)timer.GetValue(__instance) <= 0f) return;
            plugin.CaptureMeduziDistortion(__instance, __instance.shootPoint.transform.position.XY(),
                __instance.distortionIntensity, __instance.distortionThickness,
                __instance.distortionMaxRadius, __instance.distortionDuration);
        }

        private static void MeduziDistortionExecutionPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && !plugin.hosting && plugin.verboseLogs)
                plugin.LogBoth("meduzi distortion execution: native visual coroutine entered");
        }

        private void CaptureMeduziDistortion(MeduziStoneEyesBehavior behavior, Vector2 center,
            float intensity, float thickness, float radius, float duration)
        {
            if (!hosting || behavior == null || behavior.shootPoint == null) return;
            AIActor actor = behavior.shootPoint.GetComponentInParent<AIActor>();
            int id;
            if (actor == null || !TryFindEnemyActor(actor, out id) || id < 0 || id > ushort.MaxValue) return;
            byte[] packet = new byte[MeduziPresentationWire.EventSize];
            WriteMeduzi(packet, 0, MeduziPresentationWire.Magic);
            packet[4] = MeduziPresentationWire.EventMessage; packet[7] = ProtocolRevision;
            WriteMeduzi(packet, 8, meduziEventSequenceCore.Next());
            WriteMeduzi(packet, 12, (ushort)id);
            packet[14] = MeduziPresentationWire.StoneDistortion;
            WriteMeduzi(packet, 16, duration);
            WriteMeduzi(packet, 20, center.x);
            WriteMeduzi(packet, 24, center.y);
            WriteMeduzi(packet, 28, intensity);
            WriteMeduzi(packet, 32, thickness);
            WriteMeduzi(packet, 36, radius);
            BroadcastWorldPacket(packet);
            LogBoth("meduzi event host id=" + id + " kind=stone seq=" + meduziSequence);
        }

        private void HandleMeduziEvent(byte[] packet)
        {
            if (packet != null && packet.Length == MeduziPresentationWire.AnimationSize)
            {
                HandleMeduziAnimation(packet);
                return;
            }
            if (!MeduziPresentationWire.ValidEvent(packet, ProtocolRevision)) return;
            int id = BitConverter.ToUInt16(packet, 12); uint sequence = BitConverter.ToUInt32(packet, 8);
            uint previous;
            if (IsEnemyTombstoned(id) || meduziEventSeen.TryGetValue(id, out previous) && sequence <= previous) return;
            AIActor actor;
            if (!TryGetBossChildrenActor(id, out actor) || actor == null)
            {
                meduziPendingEvents[id] = new MeduziPendingEvent { packet=packet, receivedAt=Time.unscaledTime };
                return;
            }
            meduziEventSeen[id] = sequence;
            Vector2 stoneCenter = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
            float stoneDuration = BitConverter.ToSingle(packet, 16);
            float stoneMaxRadius = BitConverter.ToSingle(packet, 36);
            Exploder.DoDistortionWave(stoneCenter, BitConverter.ToSingle(packet, 28), BitConverter.ToSingle(packet, 32),
                stoneMaxRadius, stoneDuration);
            if (stoneDuration > 0f && stoneMaxRadius > 0f && clientMeduziStoneWaves.Count < 8)
                clientMeduziStoneWaves.Add(new ClientMeduziStoneWave
                {
                    center = stoneCenter,
                    maxRadius = stoneMaxRadius,
                    duration = stoneDuration,
                    remaining = stoneDuration,
                    prevWaveDist = 0f,
                    stoneDuration = 3f
                });
            LogBoth("meduzi event client id=" + id + " kind=stone seq=" + sequence);
        }

        private void ClearMeduziVisuals()
        {
            ClearMeduziCorpses();
            clientMeduziStoneWaves.Clear();
            meduziVisualState.meduziVisualSequences.Clear(); meduziVisualState.meduziVisualFrames.Clear(); meduziVisualState.meduziShadowFrames.Clear();
            meduziVisualState.meduziGunApplied.Clear(); meduziVisualState.meduziLastCapturedFlags.Clear(); meduziVisualState.meduziProbeLogged.Clear();
            meduziVisualState.meduziNormalMaterials.Clear(); meduziVisualState.meduziTransparentApplied.Clear(); meduziVisualState.meduziPendingVisuals.Clear();
            meduziVisualState.meduziPendingExpired.Clear(); meduziEventSeen.Clear(); meduziPendingEvents.Clear(); meduziVisualState.meduziBodyTraceAt.Clear();
            ClearMeduziProjectileVisuals(); ClearMeduziAnimations();
        }
    }
}
