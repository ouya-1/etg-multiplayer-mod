using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte DeathFlagsStreamedBoss = 0x02;
        private const float BossChildrenRepeatSeconds = 0.5f;

        private struct BossChildSample
        {
            public uint key, collection, crackTexture;
            public ushort sprite;
            public byte flags, material;
            public Vector3 offset, scale;
            public float angle, height, charAmount, crackAmount;
            public Color32 tint;
            public Color crackColor;

            public bool SameAs(ref BossChildSample other)
            {
                return key == other.key && collection == other.collection && sprite == other.sprite
                    && flags == other.flags && material == other.material && crackTexture == other.crackTexture
                    && offset.x == other.offset.x && offset.y == other.offset.y && offset.z == other.offset.z
                    && scale.x == other.scale.x && scale.y == other.scale.y && angle == other.angle && height == other.height
                    && tint.r == other.tint.r && tint.g == other.tint.g && tint.b == other.tint.b && tint.a == other.tint.a
                    && charAmount == other.charAmount && crackAmount == other.crackAmount
                    && SameBossChildColor(crackColor, other.crackColor);
            }
        }

        private sealed class BossChildView
        {
            public ReplaySpriteMesh mesh;
            public string path;
            public uint key;
            public tk2dBaseSprite source;
            public tk2dSprite sprite;
            public tk2dSprite[] outlines;
            public tk2dSprite outlineOwner;
            public tk2dBaseSprite[] replicaOutlineChildren;
            public Material material;
            public Material statusMaterial; // Owned normal material for the seven visible Beholster bodies.
            public Material overrideColorMaterial;
            public Material overrideColorBaseline;
            public bool roarDummy;
            // #116: owned phantom copy for this view while the host boss is jammed. Null means the
            // view is showing its baseline material (the pre-#116 path).
            public Material phantomMaterial;
        }

        private sealed class BossChildren
        {
            public AIActor actor;
            public BossChildView dragunHead;
            public BossChildSample[] sentSamples;
            public Color sentColor;
            public byte[][] sendChunks;
            public float nextSendAt;
            public bool sentHasColor, sendPending;
            public readonly Dictionary<uint, BossChildView> parts = new Dictionary<uint, BossChildView>();
            public readonly List<BossChildView> statusViews = new List<BossChildView>();
            public readonly Dictionary<uint, tk2dSpriteCollectionData> collections =
                new Dictionary<uint, tk2dSpriteCollectionData>();
            public readonly Dictionary<uint, Texture> crackTextures = new Dictionary<uint, Texture>();
            public bool valid = true;
        }

        private sealed class BossChildrenFrame
        {
            public byte[] packet;
            public AIActor dragunHeadActor;
            public uint sequence;
            public float receivedAt;
            public readonly BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
        }

        private sealed class BossChildrenRetirement
        {
            public AIActor actor;
            public BossPresentationLifetime lifetime;
            public int token;
            public IntVector2 room;
            public bool viewEnded;
        }

        private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
        private readonly Dictionary<int, BossChildrenFrame> bossChildrenFrames = new Dictionary<int, BossChildrenFrame>();
        private readonly Dictionary<int, BossChildrenRetirement> bossChildrenRetirements =
            new Dictionary<int, BossChildrenRetirement>();
        private readonly List<int> bossChildrenExpired = new List<int>();
        private BossChildSample[] bossChildrenSampleScratch;
        private readonly Dictionary<tk2dSpriteCollectionData, uint> bossChildCollectionKeys =
            new Dictionary<tk2dSpriteCollectionData, uint>();

        private uint BossChildCollectionKey(tk2dSpriteCollectionData collection)
        {
            if (collection == null) return 0u;
            uint key;
            if (!bossChildCollectionKeys.TryGetValue(collection, out key))
            {
                key = BossChildrenWire.Key(collection.name);
                bossChildCollectionKeys[collection] = key;
            }
            return key;
        }
        private byte[] bossChildrenEncodeScratch;
        private uint bossChildrenSequence;
        private int bossChildrenRejectedLogs;

        private static bool HasMirroredBossChildren(AIActor actor)
        {
            return actor != null && (actor.GetComponent<BulletKingIntroDoer>() != null
                || actor.EnemyGuid == "5729c8b5ffa7415bb3d01205663a33ef"
                || actor.EnemyGuid == "c367f00240a64d5d9f3c26484dc35833"
                || actor.EnemyGuid == "566ecca5f3b04945ac6ce1f26dedbf4f"
                || actor.EnemyGuid == "5e0af7f7d9de4755a68d2fd3bbc15df4"
                || actor.GetComponent<BossDoorMimicIntroDoer>() != null
                || actor.GetComponent<DraGunIntroDoer>() != null
                // #93：高级枪龙的入场/死亡控制器是另两个类型（`AdvancedDraGunIntroDoer` /
                // `AdvancedDraGunDeathController`，`decompiled/AdvancedDraGunIntroDoer.cs:7`、
                // `decompiled/AdvancedDraGunDeathController.cs`）。高级体的 RoarDummy、双臂、
                // 头、IntroDummy(baby/vfx) 都是这些预制体上的子精灵，不纳入镜像的话客机从入场
                // 起就缺这些子件，死亡演出也无精灵可放。
                || actor.GetComponent<AdvancedDraGunIntroDoer>() != null
                // #95 N2：机甲的两具部件（`MetalGearRatController.Tailgun/Radome`）是独立
                // `AIAnimator` + 独立 sprite 的子对象（UnityPy 直读 prefab：
                // `MetalGearRat/TailGun` 与 `TailGun/Radome` 各带一套），原生由
                // `MetalGearRatController.Update` 按部件血量播 `destroy_tailgun`/`destroy_radome`
                // （`decompiled/MetalGearRatController.cs:64/:81`）。客机副本的 MonoBehaviour 全关，
                // 这两具不靠 0xAD 就没有任何驱动源——实测两具全程无剪辑、`AutoAim=0`。
                || actor.GetComponent<MetalGearRatController>() != null
                || actor.GetComponent<HighPriestIntroDoer>() != null
                || actor.GetComponent<TankTreaderController>() != null
                || actor.GetComponent<BossStatueController>() != null);
        }

        // #93：高级体与普通体只差"预制体自带哪一个死亡控制器"——普通枪龙是
        // `DraGunDeathController`，高级枪龙是 `AdvancedDraGunDeathController`；金化/裂纹材质
        // 仍由同一个 `DragunCracktonMap` 提供（`decompiled/DragunCracktonMap.cs:100-154`）。
        // 判据因此收紧成"有 crack 图集 + 有本族死亡控制器"，两条腿都取自预制体，不新增协议：
        // 高级体走的是和普通枪龙同一条 0xAD 子件镜像 + 死亡视图/退休通道。
        private static bool HasStreamedBossDeath(AIActor actor)
        {
            if (actor == null || actor.GetComponent<DragunCracktonMap>() == null) return false;
            return actor.GetComponent<DraGunDeathController>() != null
                || actor.GetComponent<AdvancedDraGunDeathController>() != null;
        }

        private bool TryRetainStreamedBossTerminal(int id, AIActor actor, byte flags)
        {
            if ((flags & DeathFlagsStreamedBoss) == 0 || !RetainBossChildrenForDeath(id, actor, true)) return false;
            BeginBossDeathView(id, actor);
            return true;
        }

        private bool RetainBossChildrenForDeath(int id, AIActor actor, bool replica)
        {
            if (replica && id == dragunClientHeadId) ClearDragunHeadFocus();
            if (!HasStreamedBossDeath(actor)) return false;
            if (bossChildrenRetirements.ContainsKey(id)) return true;
            if (bossChildrenRetirements.Count >= 32 || !GetBossChildren(id, actor).valid) return false;
            int token = replica ? actor.gameObject.GetInstanceID() : 0;
            if (replica)
            {
                if (!retiringVisuals.Begin(token, Time.unscaledTime)) return false;
                foreach (SpeculativeRigidbody body in actor.GetComponentsInChildren<SpeculativeRigidbody>(true))
                {
                    body.Velocity = Vector2.zero;
                    body.CollideWithOthers = false;
                    body.CollideWithTileMap = false;
                    body.enabled = false;
                }
            }
            BossChildrenRetirement retirement = new BossChildrenRetirement { actor = actor, token = token,
                room = actor.ParentRoom != null ? actor.ParentRoom.area.basePosition : new IntVector2(),
                lifetime = new BossPresentationLifetime(replica, Time.unscaledTime, BraveTime.ScaledTimeSinceStartup) };
            bossChildrenRetirements.Add(id, retirement);
            BossChildrenFrame frame;
            // The unreliable end frame can overtake the reliable gameplay terminal.
            if (replica && bossChildrenFrames.TryGetValue(id, out frame)
                && frame.packet != null && frame.packet[6] == 0)
                retirement.lifetime.AcceptFrame(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup, false);
            LogBoth("boss children death retained id=" + id + " replica=" + replica
                + " advanced=" + (actor.GetComponent<AdvancedDraGunDeathController>() != null ? 1 : 0));
            return true;
        }

        private bool TryGetBossChildrenActor(int id, out AIActor actor)
        {
            actor = null;
            BossChildrenRetirement retirement;
            if (bossChildrenRetirements.TryGetValue(id, out retirement))
            {
                if (!retirement.lifetime.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup)) actor = retirement.actor;
                return actor != null;
            }
            EnemyState state;
            if (!IsEnemyTombstoned(id) && enemyStates.TryGetValue(id, out state)) actor = state.actor;
            return actor != null;
        }

        private static string BossChildPath(Transform child, Transform root)
        {
            string path = "";
            while (child != null && child != root)
            {
                int ordinal = 0;
                if (child.parent != null)
                    for (int i = 0; i < child.GetSiblingIndex(); i++)
                        if (child.parent.GetChild(i).name == child.name) ordinal++;
                path = child.name + "[" + ordinal + "]/" + path;
                child = child.parent;
            }
            return path;
        }

        // The High Priest carries an authored amulet child that runs its own animator
        // ("vfx_amulet_*") independently of the root body, exactly like the head. Native
        // exposes head as a serialized field but the amulet only as an authored child, so
        // resolve it by identity (direct child named "amulet" on the boss collection) and
        // never guess. Host capture (real-play-20261007-161135-942) shows it live
        // (uncloak/idle/attack frames) while the replica is frozen on one frame.
        private static tk2dBaseSprite FindHighPriestAmulet(AIActor actor)
        {
            if (actor == null || actor.GetComponent<HighPriestIntroDoer>() == null) return null;
            tk2dBaseSprite result = null;
            foreach (tk2dBaseSprite source in actor.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                if (source == null || source == actor.sprite || source.IsOutlineSprite
                    || source.transform.parent != actor.transform || source.transform.name != "amulet"
                    || source.Collection == null || source.Collection.name != "Boss_High_Priest_Collection") continue;
                if (result != null && result != source) return null;
                result = source;
            }
            return result;
        }

        private static List<tk2dBaseSprite> BossChildSources(AIActor actor)
        {
            if (actor.EnemyGuid == "5e0af7f7d9de4755a68d2fd3bbc15df4")
            {
                // Only the two authored eyes. Transient eye effects and smoke have
                // independent lifetimes and must not enter this cached child map.
                tk2dBaseSprite left = null, right = null;
                foreach (tk2dBaseSprite eye in actor.GetComponentsInChildren<tk2dBaseSprite>(true))
                {
                    if (eye == null || eye == actor.sprite || eye.IsOutlineSprite
                        || eye.transform.parent != actor.transform || eye.Collection == null
                        || eye.Collection.name != "Boss_Giant_Powderskull_Collection") continue;
                    if (eye.transform.name == "left eye")
                    {
                        if (left != null && left != eye) return new List<tk2dBaseSprite>();
                        left = eye;
                    }
                    else if (eye.transform.name == "right eye")
                    {
                        if (right != null && right != eye) return new List<tk2dBaseSprite>();
                        right = eye;
                    }
                }
                return left != null && right != null
                    ? new List<tk2dBaseSprite> { left, right } : new List<tk2dBaseSprite>();
            }
            if (actor.EnemyGuid == "566ecca5f3b04945ac6ce1f26dedbf4f")
            {
                tk2dBaseSprite ring = MineFlayerVisuals.FindMineFlayerCountdown(actor);
                return ring == null ? new List<tk2dBaseSprite>() : new List<tk2dBaseSprite> { ring };
            }
            HighPriestIntroDoer priest = actor.GetComponent<HighPriestIntroDoer>();
            if (priest != null)
            {
                // The authored head runs separately from the root body animator, and the
                // authored amulet runs a third animator. Mirror both by identity; shadow,
                // outline and any other descendant stay on their existing paths.
                List<tk2dBaseSprite> priestSources = new List<tk2dBaseSprite>();
                if (priest.head != null && priest.head.sprite != null) priestSources.Add(priest.head.sprite);
                tk2dBaseSprite amulet = FindHighPriestAmulet(actor);
                if (amulet != null && !priestSources.Contains(amulet)) priestSources.Add(amulet);
                return priestSources;
            }
            if (actor.EnemyGuid == "c367f00240a64d5d9f3c26484dc35833")
            {
                // Only the authored underwater image. Ordinary shadow, guns and
                // arbitrary descendants remain on their existing presentation paths.
                tk2dBaseSprite crawl = FindMeduziCrawl(actor);
                return crawl == null ? new List<tk2dBaseSprite>() : new List<tk2dBaseSprite> { crawl };
            }
            MetalGearRatController mech = actor.GetComponent<MetalGearRatController>();
            if (mech != null)
            {
                // #95 N2：只有 `MetalGearRatController` 自己引用的这两具。它们各有独立
                // `AIAnimator` + 独立 sprite（UnityPy 直读：`MetalGearRat/TailGun`、
                // `TailGun/Radome`），原生由 `Update` 按部件血量播 destroy 剪辑。
                // 本体、`intro dummy`、`VFX` 各有自己的通道，不能靠全量枚举顺带镜像。
                List<tk2dBaseSprite> mechParts = new List<tk2dBaseSprite>();
                if (mech.Tailgun != null && mech.Tailgun.AIAnimator != null
                    && mech.Tailgun.AIAnimator.sprite != null) mechParts.Add(mech.Tailgun.AIAnimator.sprite);
                if (mech.Radome != null && mech.Radome.AIAnimator != null
                    && mech.Radome.AIAnimator.sprite != null) mechParts.Add(mech.Radome.AIAnimator.sprite);
                return mechParts;
            }
            List<tk2dBaseSprite> sources = new List<tk2dBaseSprite>(
                actor.GetComponentsInChildren<tk2dBaseSprite>(true));
            BossStatueController statue = actor.GetComponent<BossStatueController>();
            if (statue != null)
            {
                // Native intro eye objects are dynamic retained pool instances, now
                // owned by 0xB6. Exclude exact instances even if this map is first built
                // mid-intro; otherwise host-only children break identity/count parity.
                BossStatuesIntroDoer intro = statue.GetComponentInParent<BossStatuesIntroDoer>();
                if (intro != null && intro.eyeVfx != null)
                {
                    HashSet<tk2dBaseSprite> eyes = new HashSet<tk2dBaseSprite>();
                    intro.eyeVfx.ForEach(delegate(GameObject go) {
                        if (go != null) foreach (tk2dBaseSprite eye in go.GetComponentsInChildren<tk2dBaseSprite>(true)) eyes.Add(eye);
                    });
                    sources.RemoveAll(delegate(tk2dBaseSprite source) { return eyes.Contains(source); });
                }
                // Native Start reparents these two exact serialized references to SpawnManager.VFX.
                // Mirror Start is disabled. Follow identity, not either endpoint's current hierarchy.
                tk2dSpriteAnimator[] effects = { statue.landVfx, statue.attackVfx };
                foreach (tk2dSpriteAnimator effect in effects)
                    if (effect != null && effect.sprite != null && !sources.Contains(effect.sprite))
                        sources.Add(effect.sprite);
            }
            return sources;
        }

        private static string BossChildSourcePath(tk2dBaseSprite source, AIActor actor)
        {
            if (actor.EnemyGuid == "5e0af7f7d9de4755a68d2fd3bbc15df4"
                && source.transform.parent == actor.transform && source.Collection != null
                && source.Collection.name == "Boss_Giant_Powderskull_Collection")
            {
                if (source.transform.name == "left eye") return "$etgm-cannonbalrog/left-eye/";
                if (source.transform.name == "right eye") return "$etgm-cannonbalrog/right-eye/";
            }
            if (actor.EnemyGuid == "566ecca5f3b04945ac6ce1f26dedbf4f" && source == MineFlayerVisuals.FindMineFlayerCountdown(actor))
                return "$etgm-mine-flayer/countdown/";
            HighPriestIntroDoer priest = actor.GetComponent<HighPriestIntroDoer>();
            if (priest != null)
            {
                if (priest.head != null && source == priest.head.sprite) return "$etgm-high-priest/head/";
                if (source == FindHighPriestAmulet(actor)) return "$etgm-high-priest/amulet/";
            }
            if (actor.EnemyGuid == "c367f00240a64d5d9f3c26484dc35833" && source == FindMeduziCrawl(actor))
                return "$etgm-meduzi/crawl/";
            MetalGearRatController mech = actor.GetComponent<MetalGearRatController>();
            if (mech != null)
            {
                // #95 N2：按控制器引用认这两具，不用 GameObject 名（`TailGun`/`Radome` 是
                // 预制体里的名字，改名或换 prefab 就会静默失效）。
                if (mech.Tailgun != null && mech.Tailgun.AIAnimator != null
                    && source == mech.Tailgun.AIAnimator.sprite) return "$etgm-metal-gear-rat/tailgun/";
                if (mech.Radome != null && mech.Radome.AIAnimator != null
                    && source == mech.Radome.AIAnimator.sprite) return "$etgm-metal-gear-rat/radome/";
            }
            BossStatueController statue = actor.GetComponent<BossStatueController>();
            if (statue != null)
            {
                if (statue.landVfx != null && source == statue.landVfx.sprite) return "$etgm-statue/land-vfx/";
                if (statue.attackVfx != null && source == statue.attackVfx.sprite) return "$etgm-statue/attack-vfx/";
            }
            return BossChildPath(source.transform, actor.transform);
        }

        private static void AddBossChildCollection(BossChildren children, tk2dSpriteCollectionData collection)
        {
            if (collection == null) return;
            uint key = BossChildrenWire.Key(collection.name);
            tk2dSpriteCollectionData prior;
            if (children.collections.TryGetValue(key, out prior) && prior.name != collection.name)
                children.valid = false;
            else children.collections[key] = collection;
        }

        private BossChildren GetBossChildren(int id, AIActor actor)
        {
            BossChildren children;
            if (bossChildren.TryGetValue(id, out children) && children.actor == actor) return children;
            DropBossChildren(id, false);
            children = new BossChildren { actor = actor };
            bossChildren[id] = children;
            DragunCracktonMap crackMap = actor.GetComponent<DragunCracktonMap>();
            if (crackMap != null && crackMap.crackSprites != null)
                foreach (Texture texture in crackMap.crackSprites) AddBossCrackTexture(children, texture);
            DraGunController dragun = actor.GetComponent<DraGunController>();
            Transform head = dragun != null && dragun.head != null ? dragun.head.transform : null;
            Transform roarDummy = actor.GetComponent<AdvancedDraGunDeathController>() != null
                ? actor.transform.Find("RoarDummy") : null;
            foreach (tk2dBaseSprite source in BossChildSources(actor))
            {
                // Dragun's body uses the same crack material as its transition/death dummies.
                if (source == null || (source == actor.sprite && crackMap == null) || source.IsOutlineSprite
                    || source.Collection == null || source.renderer == null
                    || (actor.ShadowObject != null && source.gameObject == actor.ShadowObject)) continue;
                string path = BossChildSourcePath(source, actor);
                // A component ordinal disambiguates multiple sprites on one transform.
                tk2dBaseSprite[] siblings = source.GetComponents<tk2dBaseSprite>();
                int ordinal = Array.IndexOf(siblings, source);
                uint key = BossChildrenWire.Key(path + "#" + ordinal);
                if (children.parts.ContainsKey(key)) { children.valid = false; continue; }
                BossChildView view = new BossChildView { path = path, key = key, source = source,
                    outlines = SpriteOutlineManager.GetOutlineSprites(source),
                    roarDummy = roarDummy != null && source.transform == roarDummy };
                children.parts.Add(key, view);
                if (head != null && source.transform == head && !view.roarDummy && children.dragunHead == null)
                    children.dragunHead = view;
                AddBossChildCollection(children, source.Collection);
                Material material = source.renderer.sharedMaterial;
                if (material != null && material.HasProperty("_CracksTex"))
                    AddBossCrackTexture(children, material.GetTexture("_CracksTex"));
                tk2dSpriteAnimator animator = source.GetComponent<tk2dSpriteAnimator>();
                if (animator != null && animator.Library != null && animator.Library.clips != null)
                    foreach (tk2dSpriteAnimationClip clip in animator.Library.clips)
                        if (clip != null && clip.frames != null)
                            foreach (tk2dSpriteAnimationFrame frame in clip.frames)
                                if (frame != null) AddBossChildCollection(children, frame.spriteCollection);
            }
            if (children.parts.Count > BossChildrenWire.MaxParts) children.valid = false;
            LogBoth("boss children mapped id=" + id + " guid=" + actor.EnemyGuid
                + " count=" + children.parts.Count + " valid=" + children.valid);
            return children;
        }

        private static void AddBossCrackTexture(BossChildren children, Texture texture)
        {
            if (texture == null) return;
            uint key = BossChildrenWire.Key(texture.name);
            Texture previous;
            if (key == 0 || (children.crackTextures.TryGetValue(key, out previous) && previous != texture))
                children.valid = false;
            else children.crackTextures[key] = texture;
        }

        private static void SampleBossChildMaterial(tk2dBaseSprite sprite, ref BossChildSample sample)
        {
            Material material = sprite.renderer.sharedMaterial;
            if (material == null || !material.HasProperty("_CharAmount") || !material.HasProperty("_CrackAmount")
                || !material.HasProperty("_CracksTex") || !material.HasProperty("_CrackBaseColor")) return;
            sample.material = BossChildrenWire.CrackMaterial;
            Texture texture = material.GetTexture("_CracksTex");
            sample.crackTexture = texture != null ? BossChildrenWire.Key(texture.name) : 0u;
            sample.charAmount = material.GetFloat("_CharAmount");
            sample.crackAmount = material.GetFloat("_CrackAmount");
            sample.crackColor = material.GetColor("_CrackBaseColor");
        }

        private static Color SampleBossChildOverrideColor(BossChildView part)
        {
            if (!part.roarDummy || part.source == null || part.source.renderer == null) return default(Color);
            Material material = part.source.renderer.sharedMaterial;
            return material != null && material.HasProperty("_OverrideColor")
                ? material.GetColor("_OverrideColor") : default(Color);
        }

        private static bool SameBossChildColor(Color left, Color right)
        {
            return left.r == right.r && left.g == right.g && left.b == right.b && left.a == right.a;
        }

        private static void WriteBossChildColor(Color color, byte[] packet, int at)
        {
            ProjectileWire.WriteSingle(packet, at, color.r);
            ProjectileWire.WriteSingle(packet, at + 4, color.g);
            ProjectileWire.WriteSingle(packet, at + 8, color.b);
            ProjectileWire.WriteSingle(packet, at + 12, color.a);
        }

        private static void WriteBossChildMaterial(ref BossChildSample sample, byte[] packet, int at)
        {
            if (sample.material == 0) return;
            packet[at + 11] = sample.material;
            ProjectileWire.WriteUInt32(packet, at + 44, sample.crackTexture);
            ProjectileWire.WriteSingle(packet, at + 48, sample.charAmount);
            ProjectileWire.WriteSingle(packet, at + 52, sample.crackAmount);
            WriteBossChildColor(sample.crackColor, packet, at + 56);
        }

        private static bool ResolveBossChildMaterial(BossChildren children, BossChildView part,
            byte[] packet, int at, out Texture texture)
        {
            texture = null;
            if ((packet[at + 11] & BossChildrenWire.CrackMaterial) == 0) return true;
            Material material = part.source != null && part.source.renderer != null
                ? ScopedPresentationTint.BaselineForCopy(part.source.renderer) : null;
            if (material == null || !material.HasProperty("_CharAmount") || !material.HasProperty("_CrackAmount")
                || !material.HasProperty("_CracksTex") || !material.HasProperty("_CrackBaseColor")) return false;
            uint key = BitConverter.ToUInt32(packet, at + 44);
            return key == 0 || children.crackTextures.TryGetValue(key, out texture);
        }

        private static void ApplyBossChildMaterial(BossChildView part, Texture texture, byte[] packet, int at)
        {
            if ((packet[at + 11] & BossChildrenWire.CrackMaterial) == 0) return;
            if (part.material == null)
            {
                Material baseline = part.source != null && part.source.renderer != null
                    ? ScopedPresentationTint.BaselineForCopy(part.source.renderer) : null;
                if (baseline == null || !baseline.HasProperty("_CharAmount") || !baseline.HasProperty("_CrackAmount")
                    || !baseline.HasProperty("_CracksTex") || !baseline.HasProperty("_CrackBaseColor")) return;
                // Own the material: neither a prefab nor another replica may inherit these values.
                part.material = new Material(baseline);
                part.sprite.usesOverrideMaterial = true;
                part.sprite.renderer.sharedMaterial = part.material;
                part.sprite.GenerateUV2 = true;
                part.sprite.ForceBuild();
            }
            part.material.SetTexture("_CracksTex", texture);
            part.material.SetFloat("_CharAmount", BitConverter.ToSingle(packet, at + 48));
            part.material.SetFloat("_CrackAmount", BitConverter.ToSingle(packet, at + 52));
            part.material.SetColor("_CrackBaseColor", new Color(BitConverter.ToSingle(packet, at + 56),
                BitConverter.ToSingle(packet, at + 60), BitConverter.ToSingle(packet, at + 64),
                BitConverter.ToSingle(packet, at + 68)));
        }

        private static void ApplyBossChildOverrideColor(BossChildView part, byte[] packet, int at)
        {
            if (!part.roarDummy) return;
            if (part.sprite == null || part.sprite.renderer == null) return;
            bool present = packet.Length == at + BossChildrenWire.OverrideColorSize;
            if (!present)
            {
                if (part.overrideColorMaterial == null) return;
                if (part.sprite.renderer.sharedMaterial == part.overrideColorMaterial)
                    part.sprite.renderer.sharedMaterial = part.overrideColorBaseline;
                UnityEngine.Object.Destroy(part.overrideColorMaterial);
                part.overrideColorMaterial = null;
                part.overrideColorBaseline = null;
                return;
            }
            if (part.overrideColorMaterial == null)
            {
                part.overrideColorBaseline = ScopedPresentationTint.BaselineForCopy(part.sprite.renderer);
                if (part.overrideColorBaseline == null || !part.overrideColorBaseline.HasProperty("_OverrideColor"))
                    return;
                part.overrideColorMaterial = new Material(part.overrideColorBaseline);
            }
            part.overrideColorMaterial.SetColor("_OverrideColor", new Color(
                BitConverter.ToSingle(packet, at), BitConverter.ToSingle(packet, at + 4),
                BitConverter.ToSingle(packet, at + 8), BitConverter.ToSingle(packet, at + 12)));
            part.sprite.renderer.material = part.overrideColorMaterial;
        }

        // #116 / #318: the host's phantom shader reaches every sprite in `healthHaver.bodySprites`
        // (`AIActor.UpdateBlackPhantomShaders`, decompiled/AIActor.cs:1304-1373).  Which sprites are in
        // that list is decided by the boss controllers' own `Start`:
        //   * `AIAnimator.cs:368-370` -- the child animator sprite;
        //   * `TankTreaderController.cs:38-39` -- hatch / guy;
        //   * `BeholsterController.cs:82,87` -- eye / pupil;
        //   * `BeholsterTentacleController.cs:181` -- the six tentacle bodies.
        // A Beholster written off as "not eligible" leaves seven non-root phantom sprites on the host
        // with no client counterpart: `build/_318beh2` measured host bodies=9 (8 phantom, one of them
        // the root, which `MirrorJammedShader` handles separately) against a client
        // `children=14 eligible=0 phantom=0`.
        //
        // The eye is registered like the others but is *not* phantom on the host: `BeholsterController
        // .LateUpdate` (:146) clears `eyeSprite.usesOverrideMaterial` every frame, so the shader that
        // `UpdateBlackPhantomShaders` writes into the sprite's own material never reaches the renderer --
        // `build/_318beh3` measured host `body1=tk2d/CutoutVertexColorTintableTilted@eye` next to eight
        // phantom bodies.  Admitting it would paint a client-only phantom the host never draws, so it is
        // deliberately left out.
        //
        // Eligibility is replayed from the same serialized prefab fields the native `Start` methods read
        // (never from what the host happens to be drawing at this instant); registering anything else
        // would show a client-only phantom the host never draws.
        private static bool BossChildIsNativeBodySprite(AIActor actor, BossChildView part)
        {
            if (actor == null || part == null || part.source == null) return false;
            AIAnimator animator = actor.aiAnimator;
            if (animator != null && animator.ChildAnimator != null && animator.ChildAnimator.IsBodySprite
                && animator.ChildAnimator.sprite == part.source) return true;
            TankTreaderController tank = actor.GetComponent<TankTreaderController>();
            if (tank != null && ((tank.hatch != null && tank.hatch.sprite == part.source)
                || (tank.guy != null && tank.guy.sprite == part.source))) return true;
            BeholsterController beholster = actor.GetComponent<BeholsterController>();
            if (beholster != null && beholster.pupilSprite == part.source) return true;
            BeholsterTentacleController[] tentacles =
                actor.GetComponentsInChildren<BeholsterTentacleController>(true);
            for (int i = 0; i < tentacles.Length; i++)
                if (tentacles[i] != null && tentacles[i].sprite == part.source) return true;
            return false;
        }

        // Native applies `_ApplyFade=0` to every non-main body sprite (`AIActor.cs:1331-1334`);
        // the same parameters go to the mirrored view. Unjam/death restore the view's own material.
        private static void ApplyBossChildJammedMaterial(AIActor actor, BossChildView part)
        {
            if (part == null || part.sprite == null || part.sprite.renderer == null) return;
            Material baseline = part.material != null ? part.material
                : (part.source != null && part.source.renderer != null
                    ? ScopedPresentationTint.BaselineForCopy(part.source.renderer) : null);
            if (baseline == null) return;
            bool jammed = actor != null && actor.IsBlackPhantom && BossChildIsNativeBodySprite(actor, part);
            Shader desired = null;
            if (jammed)
            {
                desired = actor.OverrideBlackPhantomShader != null ? actor.OverrideBlackPhantomShader
                    : ShaderCache.Acquire("Brave/LitCutoutUberPhantom");
                if (desired == null) jammed = false;
                else if (actor.OverrideBlackPhantomShader == null && actor.BlackPhantomProperties == null)
                    jammed = false;
            }
            if (!jammed)
            {
                if (part.phantomMaterial != null)
                {
                    if (part.statusMaterial != null)
                    {
                        baseline = part.statusMaterial;
                        if (part.sprite.renderer.sharedMaterial != baseline)
                            baseline.SetColor("_OverrideColor", actor.CurrentOverrideColor);
                    }
                    part.sprite.renderer.sharedMaterial = baseline;
                }
                return;
            }
            if (part.phantomMaterial == null) part.phantomMaterial = new Material(baseline);
            if (part.statusMaterial != null && part.sprite.renderer.sharedMaterial != part.phantomMaterial)
                part.phantomMaterial.SetColor("_OverrideColor", actor.CurrentOverrideColor);
            Material phantom = part.phantomMaterial;
            phantom.shader = desired;
            if (actor.OverrideBlackPhantomShader == null)
            {
                BlackPhantomProperties properties = actor.BlackPhantomProperties;
                if (phantom.HasProperty("_PhantomGradientScale"))
                    phantom.SetFloat("_PhantomGradientScale", properties.GradientScale);
                if (phantom.HasProperty("_PhantomContrastPower"))
                    phantom.SetFloat("_PhantomContrastPower", properties.ContrastPower);
                if (phantom.HasProperty("_ApplyFade")) phantom.SetFloat("_ApplyFade", 0f);
            }
            // Native mutates one material per sprite: keep the crack/reflection values the view's
            // own material currently carries (Dragun #93 / Meduzi crawl paths own these copies).
            if (part.material != null)
            {
                if (phantom.HasProperty("_CracksTex") && part.material.HasProperty("_CracksTex"))
                    phantom.SetTexture("_CracksTex", part.material.GetTexture("_CracksTex"));
                if (phantom.HasProperty("_CharAmount") && part.material.HasProperty("_CharAmount"))
                    phantom.SetFloat("_CharAmount", part.material.GetFloat("_CharAmount"));
                if (phantom.HasProperty("_CrackAmount") && part.material.HasProperty("_CrackAmount"))
                    phantom.SetFloat("_CrackAmount", part.material.GetFloat("_CrackAmount"));
                if (phantom.HasProperty("_CrackBaseColor") && part.material.HasProperty("_CrackBaseColor"))
                    phantom.SetColor("_CrackBaseColor", part.material.GetColor("_CrackBaseColor"));
                if (phantom.HasProperty("_ReflectionYOffset") && part.material.HasProperty("_ReflectionYOffset"))
                    phantom.SetFloat("_ReflectionYOffset", part.material.GetFloat("_ReflectionYOffset"));
            }
            part.sprite.usesOverrideMaterial = true;
            part.sprite.renderer.sharedMaterial = phantom;
        }

        private void BroadcastBossChildren()
        {
            if (IsClient || !hosting || !sessionStarted) return;
            if (HasLiveBosses)
            {
                foreach (KeyValuePair<int, EnemyState> entry in hostBossCandidates)
                {
                    AIActor actor = entry.Value.actor;
                    if (!HasMirroredBossChildren(actor) || bossChildrenRetirements.ContainsKey(entry.Key)) continue;
                    BroadcastBossChildrenFrame(entry.Key, actor, false);
                }
            }
            foreach (KeyValuePair<int, BossChildrenRetirement> entry in bossChildrenRetirements)
            {
                entry.Value.lifetime.ObserveSource(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup, entry.Value.actor != null);
                if (!entry.Value.lifetime.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup))
                {
                    BroadcastBossChildrenFrame(entry.Key, entry.Value.actor, entry.Value.lifetime.Ended);
                    BroadcastBossDeathView(entry.Key, entry.Value);
                }
            }
            PruneBossChildren();
        }

        private void BroadcastBossChildrenFrame(int id, AIActor actor, bool ended)
        {
            BossChildren children;
            if (ended)
            {
                if (!bossChildren.TryGetValue(id, out children)) return;
            }
            else children = GetBossChildren(id, actor);
            if (!children.valid) return;
            int count = ended ? 0 : children.parts.Count;
            if (bossChildrenSampleScratch == null) bossChildrenSampleScratch = new BossChildSample[BossChildrenWire.MaxParts];
            bool changed = children.sendChunks == null || children.sendChunks[0][5] != count;
            int sampled = 0, colorParts = 0;
            BossChildView colorPart = null;
            if (!ended)
            foreach (BossChildView part in children.parts.Values)
            {
                BossChildSample sample = new BossChildSample { key = part.key };
                tk2dBaseSprite sprite = part.source;
                if (sprite != null && sprite.Collection != null && sprite.renderer != null)
                {
                    sample.collection = BossChildCollectionKey(sprite.Collection);
                    sample.sprite = (ushort)sprite.spriteId;
                    sample.flags = (byte)((sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? 1 : 0)
                        | (sprite.FlipX ? 2 : 0) | (sprite.FlipY ? 4 : 0) | (sprite.IsPerpendicular ? 8 : 0));
                    sample.offset = sprite.transform.position - actor.transform.position;
                    sample.scale = sprite.transform.lossyScale;
                    sample.angle = sprite.transform.eulerAngles.z;
                    sample.height = sprite.HeightOffGround;
                    sample.tint = sprite.color;
                    if (!part.roarDummy) SampleBossChildMaterial(sprite, ref sample);
                }
                if (part.roarDummy) { colorParts++; colorPart = part; }
                if (!changed && !sample.SameAs(ref children.sentSamples[sampled])) changed = true;
                bossChildrenSampleScratch[sampled++] = sample;
            }
            bool hasColor = colorParts == 1;
            Color color = hasColor ? SampleBossChildOverrideColor(colorPart) : default(Color);
            changed = changed || hasColor != children.sentHasColor || !SameBossChildColor(color, children.sentColor);
            float now = Time.unscaledTime;
            if (changed)
            {
                byte[][] chunks = EncodeBossChildren(id, count, hasColor, color, NextBossChildrenSequence());
                foreach (byte[] chunk in chunks)
                    if (!BossChildrenWire.Valid(chunk, ProtocolRevision)) return;
                if (count != 0)
                {
                    if (children.sentSamples == null || children.sentSamples.Length < count)
                        children.sentSamples = new BossChildSample[count];
                    Array.Copy(bossChildrenSampleScratch, children.sentSamples, count);
                }
                children.sentColor = color;
                children.sentHasColor = hasColor;
                children.sendChunks = chunks;
            }
            else if (!children.sendPending)
            {
                if (now < children.nextSendAt) return;
                uint sequence = NextBossChildrenSequence();
                byte[][] chunks = new byte[children.sendChunks.Length][];
                for (int index = 0; index < chunks.Length; index++)
                {
                    byte[] chunk = (byte[])children.sendChunks[index].Clone();
                    ProjectileWire.WriteUInt32(chunk, 8, sequence);
                    chunks[index] = chunk;
                }
                children.sendChunks = chunks;
            }
            children.sendPending = false;
            foreach (byte[] chunk in children.sendChunks)
                if (!BroadcastWorldPacket(chunk)) children.sendPending = true;
            children.nextSendAt = now + BossChildrenRepeatSeconds;
        }

        private uint NextBossChildrenSequence()
        {
            if (++bossChildrenSequence == 0) bossChildrenSequence++;
            return bossChildrenSequence;
        }

        private byte[][] EncodeBossChildren(int id, int count, bool hasColor, Color color, uint sequence)
        {
            if (bossChildrenEncodeScratch == null)
                bossChildrenEncodeScratch = new byte[BossChildrenWire.HeaderSize
                    + BossChildrenWire.MaxParts * BossChildrenWire.RecordSize + BossChildrenWire.OverrideColorSize];
            byte[] packet = bossChildrenEncodeScratch;
            int length = BossChildrenWire.HeaderSize + count * BossChildrenWire.RecordSize
                + (hasColor ? BossChildrenWire.OverrideColorSize : 0);
            Array.Clear(packet, 0, length);
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = BossChildrenWire.MsgBossChildren; packet[7] = ProtocolRevision;
            packet[5] = packet[6] = (byte)count;
            ProjectileWire.WriteUInt32(packet, 8, sequence);
            ProjectileWire.WriteUInt16(packet, 12, (ushort)id);
            int at = BossChildrenWire.HeaderSize;
            for (int index = 0; index < count; index++)
            {
                BossChildSample sample = bossChildrenSampleScratch[index];
                ProjectileWire.WriteUInt32(packet, at, sample.key);
                ProjectileWire.WriteUInt32(packet, at + 4, sample.collection);
                ProjectileWire.WriteUInt16(packet, at + 8, sample.sprite);
                packet[at + 10] = sample.flags;
                ProjectileWire.WriteSingle(packet, at + 12, sample.offset.x);
                ProjectileWire.WriteSingle(packet, at + 16, sample.offset.y);
                ProjectileWire.WriteSingle(packet, at + 20, sample.offset.z);
                ProjectileWire.WriteSingle(packet, at + 24, sample.angle);
                ProjectileWire.WriteSingle(packet, at + 28, sample.scale.x);
                ProjectileWire.WriteSingle(packet, at + 32, sample.scale.y);
                ProjectileWire.WriteSingle(packet, at + 36, sample.height);
                packet[at + 40] = sample.tint.r; packet[at + 41] = sample.tint.g;
                packet[at + 42] = sample.tint.b; packet[at + 43] = sample.tint.a;
                WriteBossChildMaterial(ref sample, packet, at);
                at += BossChildrenWire.RecordSize;
            }
            if (hasColor) WriteBossChildColor(color, packet, at);
            return BossChildrenWire.Split(packet, length);
        }

        private void HandleBossChildren(byte[] packet)
        {
            if (!IsClient) return;
            int id = BitConverter.ToUInt16(packet, 12);
            BossChildrenRetirement retirement;
            bool retiring = bossChildrenRetirements.TryGetValue(id, out retirement);
            if (retiring && retirement.lifetime.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup)) return;
            if (IsEnemyTombstoned(id) && !retiring) return;
            BossChildrenFrame frame;
            if (!bossChildrenFrames.TryGetValue(id, out frame))
            {
                if (bossChildrenFrames.Count >= 32) return;
                bossChildrenFrames[id] = frame = new BossChildrenFrame();
            }
            byte[] complete = frame.assembler.AcceptValidated(packet);
            if (complete == null)
            {
                if (frame.packet == null && frame.receivedAt == 0f) frame.receivedAt = Time.unscaledTime;
                return;
            }
            if (retiring && !retirement.lifetime.AcceptFrame(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup, complete[6] != 0)) return;
            frame.packet = complete; frame.sequence = BitConverter.ToUInt32(complete, 8);
            frame.dragunHeadActor = null;
            frame.receivedAt = Time.unscaledTime;
        }

        private static void SetBossChildOutlineVisibility(BossChildView part, bool shown)
        {
            // Only this view creates these children; rebuild the cache on view replacement.
            if (part.outlineOwner != part.sprite)
            {
                part.replicaOutlineChildren = part.sprite.GetComponentsInChildren<tk2dBaseSprite>(true);
                part.outlineOwner = part.sprite;
            }
            foreach (tk2dBaseSprite child in part.replicaOutlineChildren)
                if (child != null && child.IsOutlineSprite) child.renderer.enabled = shown;
        }

        private bool ReplayDragunHeadFocus(int id, BossChildren children, BossChildrenFrame frame, int at, Vector3 position)
        {
            // GetBossChildren keeps the last packet when replacing a replica. Do
            // not rebase a pose consumed by the old actor onto the new actor.
            if (ReferenceEquals(frame.dragunHeadActor, null)) frame.dragunHeadActor = children.actor;
            if (frame.dragunHeadActor != children.actor || children.dragunHead.source == null) return false;
            // Hidden parts need not carry a collection. A zeroed missing-source
            // record isn't a sampled head, even though it passes the sprite skip.
            uint key = BitConverter.ToUInt32(frame.packet, at + 4);
            tk2dSpriteCollectionData collection;
            return key != 0 && children.collections.TryGetValue(key, out collection) && collection != null
                && collection.spriteDefinitions != null
                && BitConverter.ToUInt16(frame.packet, at + 8) < collection.spriteDefinitions.Length
                && UpdateDragunHeadFocus(id, position);
        }

        private void TickBossChildren()
        {
            if (!IsClient) { ClearDragunHeadFocus(); return; }
            bool headFocused = false;
            foreach (KeyValuePair<int, BossChildrenFrame> entry in bossChildrenFrames)
            {
                AIActor actor;
                if (entry.Value.packet == null || !TryGetBossChildrenActor(entry.Key, out actor)
                    || !HasMirroredBossChildren(actor)) continue;
                BossChildren children = GetBossChildren(entry.Key, actor);
                byte[] packet = entry.Value.packet;
                if (!children.valid) continue;
                bool valid = packet[6] == children.parts.Count;
                // Resolve the entire pose before changing renderers: no partial frames on a bad map.
                int at = BossChildrenWire.HeaderSize, overrideAt = at + packet[6] * BossChildrenWire.RecordSize;
                for (int i = 0; valid && i < packet[6]; i++)
                {
                    tk2dSpriteCollectionData collection;
                    valid = children.parts.ContainsKey(BitConverter.ToUInt32(packet, at));
                    if ((packet[at + 10] & 1) != 0)
                        valid = valid && children.collections.TryGetValue(BitConverter.ToUInt32(packet, at + 4), out collection)
                            && BitConverter.ToUInt16(packet, at + 8) < collection.spriteDefinitions.Length;
                    Texture texture;
                    if (valid) valid = ResolveBossChildMaterial(children, children.parts[BitConverter.ToUInt32(packet, at)],
                        packet, at, out texture);
                    at += BossChildrenWire.RecordSize;
                }
                if (!valid)
                {
                    if (bossChildrenRejectedLogs++ < 8) LogBoth("boss children rejected map id=" + entry.Key);
                    continue;
                }
                at = BossChildrenWire.HeaderSize;
                Vector3 actorPosition = actor.transform.position;
                for (int i = 0; i < packet[6]; i++)
                {
                    BossChildView part = children.parts[BitConverter.ToUInt32(packet, at)];
                    // Heart transition hides the sprite, not the sampled head offset.
                    Vector3 position = actorPosition + new Vector3(
                        BitConverter.ToSingle(packet, at + 12), BitConverter.ToSingle(packet, at + 16),
                        BitConverter.ToSingle(packet, at + 20));
                    if (part == children.dragunHead && !headFocused)
                        headFocused = ReplayDragunHeadFocus(entry.Key, children, entry.Value, at, position);
                    bool shown = (packet[at + 10] & 1) != 0 && actor.gameObject.activeInHierarchy;
                    // Flatten visibility onto pure sprites. Never activate a native dummy's parents,
                    // run an animator, or alter a child transform used by gameplay hitboxes.
                    if (part.source != null) part.source.renderer.enabled = false;
                    if (part.outlines != null)
                        foreach (tk2dSprite outline in part.outlines)
                            if (outline != null) outline.renderer.enabled = false;
                    if (shown && part.sprite == null && part.source != null)
                    {
                        part.sprite = CreateRocketSprite(part.source, "EtgmBossChild_" + entry.Key + "_" + part.key);
                        part.mesh = new ReplaySpriteMesh();
                        // Start is frozen. Track the seven drawn status bodies here, not in HealthHaver:
                        // native BecomeBlackPhantom must not also swap the view shader owned by #318.
                        if (part.path == BeholsterChildPathRoot + "pupil/" || (part.path.StartsWith(BeholsterChildPathRoot, StringComparison.Ordinal)
                            && part.path.EndsWith("/body/", StringComparison.Ordinal)))
                        {
                            part.sprite.usesOverrideMaterial = true;
                            part.statusMaterial = part.sprite.renderer.material;
                            part.statusMaterial.SetColor("_OverrideColor", actor.CurrentOverrideColor);
                            children.statusViews.Add(part);
                        }
                        part.sprite.ignoresTiltworldDepth = (part.path == "$etgm-meduzi/crawl/"
                            || part.path == "$etgm-mine-flayer/countdown/"
                            || part.path == "$etgm-cannonbalrog/left-eye/"
                            || part.path == "$etgm-cannonbalrog/right-eye/")
                            ? part.source.ignoresTiltworldDepth : true;
                        if (part.outlines != null && part.outlines.Length > 0 && part.outlines[0] != null)
                        {
                            tk2dSprite outline = part.outlines[0];
                            // The hidden Beholster gun has a native SinglePassOutline: its material
                            // carries the black edge, independently of its white vertex color.
                            Color color = part.path.StartsWith(BeholsterChildPathRoot, StringComparison.Ordinal)
                                && part.path.EndsWith("/gun/", StringComparison.Ordinal)
                                ? outline.renderer.sharedMaterial.GetColor("_OverrideColor") : outline.color;
                            SpriteOutlineManager.AddOutlineToSprite(part.sprite, color, outline.transform.localPosition.z);
                        }
                    }
                    tk2dSprite sprite = part.sprite;
                    int next = at + BossChildrenWire.RecordSize;
                    if (sprite == null) { at = next; continue; }
                    sprite.renderer.enabled = shown;
                    SetBossChildOutlineVisibility(part, shown);
                    if (!shown) { at = next; continue; }
                    Texture crackTexture;
                    ResolveBossChildMaterial(children, part, packet, at, out crackTexture);
                    ApplyBossChildMaterial(part, crackTexture, packet, at);
                    sprite.SetSprite(children.collections[BitConverter.ToUInt32(packet, at + 4)],
                        BitConverter.ToUInt16(packet, at + 8));
                    MeduziCrawl.ApplyMaterial(part.path, part.sprite, part.source, ref part.material);
                    ApplyBossChildJammedMaterial(actor, part);
                    sprite.transform.position = position;
                    sprite.transform.rotation = Quaternion.Euler(0f, 0f, BitConverter.ToSingle(packet, at + 24));
                    sprite.transform.localScale = new Vector3(BitConverter.ToSingle(packet, at + 28),
                        BitConverter.ToSingle(packet, at + 32), 1f);
                    sprite.HeightOffGround = BitConverter.ToSingle(packet, at + 36);
                    sprite.FlipX = (packet[at + 10] & 2) != 0;
                    sprite.FlipY = (packet[at + 10] & 4) != 0;
                    bool perpendicular = (packet[at + 10] & 8) != 0;
                    part.mesh.Apply(sprite, perpendicular);
                    sprite.color = new Color32(packet[at + 40], packet[at + 41], packet[at + 42], packet[at + 43]);
                    // #623: the copied RoarDummy has OverrideMaterialMode.NONE (native clears it before
                    // the death clip starts).  IsPerpendicular above rebuilds through ForceBuild ->
                    // UpdateMaterial, which replaces the material with the shared materialInst, so the
                    // override color must be the last write of this tick.
                    ApplyBossChildOverrideColor(part, packet, overrideAt);
                    ApplyEnemyFlashToBossChild(entry.Key, actor, part);
                    // The source can be attached to a perpendicular parent. Recalculating depth as
                    // a standalone sprite puts the king behind his throne. Keep its sampled Z and
                    // propagate that exact depth to the outline using tk2d's attachment path.
                    sprite.UpdateZDepthAttached(position.z + sprite.HeightOffGround,
                        position.y, sprite.IsPerpendicular);
                    at = next;
                }
            }
            if (!headFocused) ClearDragunHeadFocus();
            PruneBossChildren();
        }

        private void PruneBossChildren()
        {
            bossChildrenExpired.Clear();
            foreach (KeyValuePair<int, BossChildrenRetirement> entry in bossChildrenRetirements)
            {
                entry.Value.lifetime.ObserveSource(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup, entry.Value.actor != null);
                if (entry.Value.lifetime.Finished(Time.unscaledTime, BraveTime.ScaledTimeSinceStartup)) bossChildrenExpired.Add(entry.Key);
            }
            foreach (int id in bossChildrenExpired) DropBossChildren(id, true);
            bossChildrenExpired.Clear();
            foreach (KeyValuePair<int, BossChildren> entry in bossChildren)
            {
                if (bossChildrenRetirements.ContainsKey(entry.Key)) continue;
                AIActor actor;
                if (!TryGetBossChildrenActor(entry.Key, out actor) || actor != entry.Value.actor)
                    bossChildrenExpired.Add(entry.Key);
            }
            foreach (int id in bossChildrenExpired) DropBossChildren(id, true);
            bossChildrenExpired.Clear();
            foreach (KeyValuePair<int, BossChildrenFrame> entry in bossChildrenFrames)
            {
                if (bossChildrenRetirements.ContainsKey(entry.Key)) continue;
                if (IsEnemyTombstoned(entry.Key) || (!enemyStates.ContainsKey(entry.Key)
                    && Time.unscaledTime - entry.Value.receivedAt > 10f)) bossChildrenExpired.Add(entry.Key);
            }
            foreach (int id in bossChildrenExpired) DropBossChildren(id, true);
        }

        private void DropBossChildren(int id, bool dropFrame)
        {
            if (id == dragunClientHeadId) ClearDragunHeadFocus();
            BossChildrenRetirement retirement;
            if (bossChildrenRetirements.TryGetValue(id, out retirement))
            {
                bossChildrenRetirements.Remove(id);
                if (retirement.lifetime.IsReplica)
                {
                    if (retirement.actor != null) UnityEngine.Object.Destroy(retirement.actor.gameObject);
                    retiringVisuals.Dispose(retirement.token, retirement.lifetime.Ended
                        ? RetiringVisualReason.ClipDone : RetiringVisualReason.Timeout, Time.unscaledTime);
                }
                LogBoth("boss children death released id=" + id + " ended=" + retirement.lifetime.Ended);
            }
            BossChildren children;
            if (bossChildren.TryGetValue(id, out children))
                foreach (BossChildView part in children.parts.Values)
                {
                    if (part.sprite != null)
                    {
                        if (part.overrideColorMaterial != null
                            && part.sprite.renderer.sharedMaterial == part.overrideColorMaterial)
                            part.sprite.renderer.sharedMaterial = part.overrideColorBaseline;
                        UnityEngine.Object.Destroy(part.sprite.gameObject);
                    }
                    if (part.statusMaterial != null) UnityEngine.Object.Destroy(part.statusMaterial);
                    if (part.material != null) UnityEngine.Object.Destroy(part.material);
                    if (part.phantomMaterial != null) UnityEngine.Object.Destroy(part.phantomMaterial);
                    if (part.overrideColorMaterial != null) UnityEngine.Object.Destroy(part.overrideColorMaterial);
                }
            bossChildren.Remove(id);
            if (dropFrame) bossChildrenFrames.Remove(id);
        }

        // #116 evidence only (`ETGM_JAMMED_PROBE=1`): one bounded line per id describing how many
        // mirrored parts exist, how many are native body sprites on the host, and how many actually
        // carry the phantom copy. Never written unless the env switch is on.
        internal string BossChildrenJammedProbe(int id)
        {
            BossChildren children;
            if (!bossChildren.TryGetValue(id, out children) || children == null)
                return "children=0";
            AIActor actor = children.actor;
            int parts = 0, eligible = 0, phantom = 0;
            foreach (BossChildView part in children.parts.Values)
            {
                parts++;
                if (BossChildIsNativeBodySprite(actor, part)) eligible++;
                if (part.phantomMaterial != null) phantom++;
            }
            return "children=" + parts + " eligible=" + eligible + " phantom=" + phantom;
        }

        private void ClearBossChildren()
        {
            ClearDragunHeadFocus();
            foreach (int id in new List<int>(bossChildren.Keys)) DropBossChildren(id, true);
            foreach (int id in new List<int>(bossChildrenRetirements.Keys)) DropBossChildren(id, true);
            bossChildrenFrames.Clear();
            bossChildCollectionKeys.Clear();
            bossChildrenSequence = 0;
        }

        private sealed class MineFlayerTrailHostState
        {
            internal readonly MineFlayerTrailSender mineFlayerTrailSender = new MineFlayerTrailSender();
            internal readonly List<uint> mineFlayerTrailQueued = new List<uint>();
            internal readonly List<PeerHandle> mineFlayerTrailPeers = new List<PeerHandle>();
            internal object mineFlayerTrailWorld;
            internal Guid mineFlayerTrailSession;
            internal uint mineFlayerTrailEpoch, mineFlayerTrailPumpFrame;
            internal int mineFlayerTrailFloor, mineFlayerTrailHostErrors;
            internal bool mineFlayerTrailBound, mineFlayerTrailPumped;
            internal float mineFlayerTrailHostClock;
            internal Func<PeerHandle, byte[], SendResult> mineFlayerTrailSend;
        }

        private readonly MineFlayerTrailHostState mineFlayerTrailHostState = new MineFlayerTrailHostState();
        private readonly Dictionary<uint, MineFlayerTrailCapture> mineFlayerTrailPending =
            new Dictionary<uint, MineFlayerTrailCapture>();

        private bool MineFlayerTrailHostScope()
        {
            var gm = GameManager.Instance;
            return mineFlayerTrailHostState.mineFlayerTrailBound && CanCaptureMineFlayerTrails()
                && gm != null && !gm.IsLoadingLevel && gm.Dungeon != null
                && MineFlayerTrailScopeMatches(gm);
        }

        private bool MineFlayerTrailScopeMatches(GameManager gm)
        {
            return object.ReferenceEquals(mineFlayerTrailHostState.mineFlayerTrailWorld, gm.Dungeon)
                && mineFlayerTrailHostState.mineFlayerTrailFloor == hostFloorCounter
                && mineFlayerTrailHostState.mineFlayerTrailEpoch == sessionEpoch && mineFlayerTrailHostState.mineFlayerTrailSession == wireSessionId;
        }

        // The EOF capture type stays private. Only read its wire frame after work is admitted.
        private struct MineFlayerTrailPumpPort : MineFlayerTrailHostPump.IPort<MineFlayerTrailCapture>
        {
            private readonly EtgMultiplayerPlugin owner;
            internal MineFlayerTrailPumpPort(EtgMultiplayerPlugin owner) { this.owner = owner; }

            public bool Ended(MineFlayerTrailCapture c) { return c.ended; }
            public bool OnHostFloor(MineFlayerTrailCapture c) { return c.floor == owner.hostFloorCounter; }
            public float SampledAt(MineFlayerTrailCapture c) { return c.sampledAt; }
            public MineFlayerTrailWire.Frame Frame(MineFlayerTrailCapture c)
            {
                return new MineFlayerTrailWire.Frame {
                    ProjectileId = c.id, Sequence = c.sequence, Owner = (ushort)c.owner,
                    Template = c.template, Ended = c.ended, Mesh = c.frame
                };
            }

            public Func<PeerHandle, byte[], SendResult> Send
            {
                get
                {
                    var state = owner.mineFlayerTrailHostState;
                    if (state.mineFlayerTrailSend == null) state.mineFlayerTrailSend = owner.SendMineFlayerTrailPacket;
                    return state.mineFlayerTrailSend;
                }
            }

            public void Failed(Exception error)
            {
                if (++owner.mineFlayerTrailHostState.mineFlayerTrailHostErrors <= 8)
                    try { owner.LogBoth("Mine Flayer trail send failed: " + error); } catch { }
            }
        }

        private void TickMineFlayerTrailSender()
        {
            var gm = GameManager.Instance;
            if (!CanCaptureMineFlayerTrails() || gm == null || gm.IsLoadingLevel || gm.Dungeon == null
                || sessionEpoch == 0 || wireSessionId == Guid.Empty)
            {
                if (mineFlayerTrailHostState.mineFlayerTrailBound) ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
                return;
            }
            float now = Time.unscaledTime;
            if (!MineFlayerTrailWire.Finite(now) || now < mineFlayerTrailHostState.mineFlayerTrailHostClock) return;
            if (mineFlayerTrailHostState.mineFlayerTrailBound && !MineFlayerTrailScopeMatches(gm))
            {
                ClearMineFlayerTrailCaptures();
                ClearMineFlayerTrailSender();
            }
            mineFlayerTrailHostState.mineFlayerTrailBound = true;
            mineFlayerTrailHostState.mineFlayerTrailWorld = gm.Dungeon;
            mineFlayerTrailHostState.mineFlayerTrailFloor = hostFloorCounter;
            mineFlayerTrailHostState.mineFlayerTrailEpoch = sessionEpoch;
            mineFlayerTrailHostState.mineFlayerTrailSession = wireSessionId;
            mineFlayerTrailHostState.mineFlayerTrailHostClock = now;
            if (mineFlayerTrailPending.Count == 0 && mineFlayerTrailHostState.mineFlayerTrailSender.ActiveCount == 0) return;
            if (mineFlayerTrailHostState.mineFlayerTrailPumped && mineFlayerTrailHostState.mineFlayerTrailPumpFrame == workGovernor.FrameId) return;
            mineFlayerTrailHostState.mineFlayerTrailPumped = true;
            mineFlayerTrailHostState.mineFlayerTrailPumpFrame = workGovernor.FrameId;
            mineFlayerTrailHostState.mineFlayerTrailPeers.Clear();
            foreach (var pair in peers)
                if (pair.Value.assignedSlot > 0 && pair.Value.assignedSlot <= MineFlayerTrailSender.MaxPeers
                    && pair.Value.lastRx < PeerTimeout)
                    mineFlayerTrailHostState.mineFlayerTrailPeers.Add(pair.Key);
            if (!mineFlayerTrailHostState.mineFlayerTrailSender.SetPeers(mineFlayerTrailHostState.mineFlayerTrailPeers))
            { ClearMineFlayerTrailSender(); return; }
            MineFlayerTrailHostPump.Run(new MineFlayerTrailPumpPort(this), mineFlayerTrailHostState.mineFlayerTrailSender,
                mineFlayerTrailPending, mineFlayerTrailHostState.mineFlayerTrailQueued,
                mineFlayerTrailHostState.mineFlayerTrailPeers, workGovernor, ProtocolRevision, now);
        }

        private SendResult SendMineFlayerTrailPacket(PeerHandle peer, byte[] packet)
        {
            double estimate, start;
            if (!MineFlayerTrailHostPump.Reserve(workGovernor, out estimate, out start)) return SendResult.WouldBlock;
            try { return TrySendWorldPacketToPeer(packet, peer); }
            finally { MineFlayerTrailHostPump.Settle(workGovernor, estimate, start); }
        }

        private void ClearMineFlayerTrailSender()
        {
            mineFlayerTrailHostState.mineFlayerTrailSender.Clear();
            mineFlayerTrailPending.Clear();
            mineFlayerTrailHostState.mineFlayerTrailQueued.Clear();
            mineFlayerTrailHostState.mineFlayerTrailPeers.Clear();
            mineFlayerTrailHostState.mineFlayerTrailWorld = null;
            mineFlayerTrailHostState.mineFlayerTrailSession = Guid.Empty;
            mineFlayerTrailHostState.mineFlayerTrailEpoch = 0;
            mineFlayerTrailHostState.mineFlayerTrailBound = mineFlayerTrailHostState.mineFlayerTrailPumped = false;
            mineFlayerTrailHostState.mineFlayerTrailHostClock = 0;
            mineFlayerTrailHostState.mineFlayerTrailHostErrors = 0;
        }
    }
}
