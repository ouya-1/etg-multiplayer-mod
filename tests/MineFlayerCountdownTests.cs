using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine {
    public sealed class GameObject {
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class { return new T[0]; }
    }
}
public sealed class Transform {
    public string name; public Transform parent;
    public readonly List<Transform> children = new List<Transform>();
    public int GetSiblingIndex() { return parent == null ? 0 : parent.children.IndexOf(this); }
    public Transform GetChild(int i) { return children[i]; }
}
public sealed class tk2dSpriteCollectionData { public string name; }
public class tk2dBaseSprite {
    public Transform transform = new Transform();
    public tk2dSpriteCollectionData Collection;
    public bool IsOutlineSprite;
    public bool ignoresTiltworldDepth;
}
public sealed class tk2dSpriteAnimator { public tk2dBaseSprite sprite; }
public sealed class AIAnimator { public tk2dBaseSprite sprite; }
public sealed class HighPriestIntroDoer { public AIAnimator head; }
public sealed class BossStatuesIntroDoer { public List<GameObject> eyeVfx; }
public sealed class BossStatueController {
    public tk2dSpriteAnimator landVfx, attackVfx;
    public T GetComponentInParent<T>() where T : class { return null; }
}
public sealed class AIActor {
    public string EnemyGuid = "566ecca5f3b04945ac6ce1f26dedbf4f";
    public Transform transform = new Transform();
    public tk2dBaseSprite sprite;
    public bool IncludedInactive;
    public readonly List<tk2dBaseSprite> children = new List<tk2dBaseSprite>();
    public T GetComponent<T>() where T : class { return null; }
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class {
        IncludedInactive = inactive;
        var list = new List<T>();
        foreach (var source in children) list.Add(source as T);
        return list.ToArray();
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private sealed class BossChildView {
            public string path;
            public tk2dBaseSprite source, sprite;
        }
        private static tk2dBaseSprite FindMeduziCrawl(AIActor actor) { return null; }
        private static tk2dBaseSprite FindHighPriestAmulet(AIActor actor) { return null; }
        private static int checks, failures;
        private static void Check(bool value, string label) {
            checks++;
            if (!value) { failures++; Console.WriteLine("FAIL " + label); }
        }
        private static tk2dBaseSprite Ring(AIActor actor) {
            return new tk2dBaseSprite {
                transform = new Transform { name = "vfx ring", parent = actor.transform },
                Collection = new tk2dSpriteCollectionData { name = "VFX_Enemy_Collection" }
            };
        }
        public static int Main() {
            Check(FindMineFlayerCountdown(null) == null, "missing actor rejected");
            var actor = new AIActor();
            Check(FindMineFlayerCountdown(actor) == null, "missing child rejected");
            var ring = Ring(actor);
            actor.children.Add(ring);
            Check(FindMineFlayerCountdown(actor) == ring, "authored ring resolved");
            Check(actor.IncludedInactive, "inactive intro child included");
            actor.EnemyGuid = "ordinary";
            Check(FindMineFlayerCountdown(actor) == null, "ordinary actor rejected");
            actor.EnemyGuid = "566ecca5f3b04945ac6ce1f26dedbf4f";
            actor.children.Add(ring);
            Check(FindMineFlayerCountdown(actor) == ring, "duplicate reference deduplicated");
            var second = Ring(actor);
            actor.children.Add(second);
            Check(FindMineFlayerCountdown(actor) == null, "ambiguous references rejected");
            actor.children.Remove(second);
            ring.transform.parent = new Transform { parent = actor.transform };
            Check(FindMineFlayerCountdown(actor) == null, "nested lookalike rejected");
            ring.transform.parent = actor.transform;
            ring.transform.name = "shadow";
            Check(FindMineFlayerCountdown(actor) == null, "unrelated child rejected");
            ring.transform.name = "vfx ring";
            ring.Collection.name = "Other_Collection";
            Check(FindMineFlayerCountdown(actor) == null, "wrong collection rejected");
            ring.Collection = null;
            Check(FindMineFlayerCountdown(actor) == null, "missing collection rejected");
            ring.Collection = new tk2dSpriteCollectionData { name = "VFX_Enemy_Collection" };
            ring.IsOutlineSprite = true;
            Check(FindMineFlayerCountdown(actor) == null, "outline rejected");
            ring.IsOutlineSprite = false;
            actor.sprite = ring;
            Check(FindMineFlayerCountdown(actor) == null, "body excluded");
            actor.sprite = null;
            actor.children.Add(null);
            Check(FindMineFlayerCountdown(actor) == ring, "null child ignored");
            var reused = new AIActor();
            reused.children.Add(ring);
            Check(FindMineFlayerCountdown(reused) == null, "old actor child rejected");
            var newRing = Ring(reused);
            reused.children.Add(newRing);
            Check(FindMineFlayerCountdown(reused) == newRing, "new actor resolved independently");
            actor.children.Add(new tk2dBaseSprite());
            actor.sprite = new tk2dBaseSprite();
            actor.children.Add(actor.sprite);
            var sources = BossChildSources(actor);
            Check(sources.Count == 1 && sources[0] == ring, "B6 admits only exact countdown child");
            Check(BossChildSourcePath(ring, actor) == "$etgm-mine-flayer/countdown/", "semantic countdown identity");
            Check(BossChildSourcePath(newRing, reused) == BossChildSourcePath(ring, actor), "replica countdown identity matches");
            actor.children.Clear();
            Check(BossChildSources(actor).Count == 0, "B6 never substitutes missing countdown");
            actor.EnemyGuid = "c367f00240a64d5d9f3c26484dc35833";
            actor.children.Add(ring);
            Check(BossChildSources(actor).Count == 0, "Meduzi keeps its authored resolver");
            actor.EnemyGuid = "ordinary";
            Check(BossChildSources(actor).Contains(ring), "ordinary child path unchanged");
            var part = new BossChildView {
                path = "$etgm-mine-flayer/countdown/", source = ring, sprite = new tk2dBaseSprite()
            };
            ring.ignoresTiltworldDepth = false;
            ApplyExtractedTilt(part);
            Check(!part.sprite.ignoresTiltworldDepth, "countdown native tilt preserved");
            ring.ignoresTiltworldDepth = true;
            ApplyExtractedTilt(part);
            Check(part.sprite.ignoresTiltworldDepth, "countdown authored tilt can be true");
            ring.ignoresTiltworldDepth = false;
            part.path = "$etgm-meduzi/crawl/";
            ApplyExtractedTilt(part);
            Check(!part.sprite.ignoresTiltworldDepth, "Meduzi tilt exception preserved");
            foreach (string path in new[] { "$etgm-cannonbalrog/left-eye/", "$etgm-cannonbalrog/right-eye/" })
            {
                part.path = path;
                ring.ignoresTiltworldDepth = false;
                ApplyExtractedTilt(part);
                Check(!part.sprite.ignoresTiltworldDepth, "Cannonbalrog native tilt preserved " + path);
                ring.ignoresTiltworldDepth = true;
                ApplyExtractedTilt(part);
                Check(part.sprite.ignoresTiltworldDepth, "Cannonbalrog authored tilt can be true " + path);
            }
            ring.ignoresTiltworldDepth = false;
            part.path = "ordinary/";
            ApplyExtractedTilt(part);
            Check(part.sprite.ignoresTiltworldDepth, "ordinary boss tilt behavior unchanged");
            Console.WriteLine("MINE_FLAYER_COUNTDOWN checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
