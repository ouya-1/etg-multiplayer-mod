using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using UnityEngine;

// Native containers and observable call boundaries, not a native event-engine emulation.
public sealed class AIActor
{
    public object gameObject = new object();
    public tk2dSpriteAnimator animator;
    public bool throwLookup;
    public T GetComponent<T>() where T : class
    {
        if (throwLookup) throw new InvalidOperationException("injected native lookup");
        return animator as T;
    }
    public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
    public int GetInstanceID() { return GetHashCode(); }
}
public sealed class tk2dSpriteAnimator
{
    public object gameObject;
    public tk2dSpriteAnimation Library;
    public int nativeCalls;
    public void SetFrame(int frame) { nativeCalls++; }
    public void SetFrame(int frame, bool events) { nativeCalls++; }
    public void Play(string name) { nativeCalls++; }
}
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public sealed class tk2dSpriteAnimationFrame
{
    public tk2dSpriteCollectionData spriteCollection;
    public int spriteId;
    public bool triggerEvent;
    public string eventInfo, eventAudio, eventVfx, eventStopVfx;
}
public sealed class tk2dSpriteCollectionData { public object[] spriteDefinitions; }
public sealed class tk2dBaseSprite
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId, writes;
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    { Collection = collection; spriteId = id; writes++; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private long replicaAnimatorLookups, enemyBodyFrameInvalid;
        private float enemyBodyDiagAt;
        private readonly HashSet<int> enemyBodyDiagReported = new HashSet<int>();
        private static tk2dSpriteAnimator Animation(AIActor actor, tk2dSpriteAnimationFrame frame)
        {
            tk2dSpriteAnimator result = new tk2dSpriteAnimator {
                gameObject = actor.gameObject,
                Library = new tk2dSpriteAnimation { clips = new[] {
                    new tk2dSpriteAnimationClip { frames = new[] { frame } } } } };
            actor.animator = result; return result;
        }
        private static void AuthorityChecks(string[] args)
        {
            JavaScriptSerializer json = new JavaScriptSerializer();
            Dictionary<string, object>[] events =
                json.Deserialize<Dictionary<string, object>[]>(File.ReadAllText(args[0]));
            int mixed = 0, fire = 0, nullScript = 0;
            foreach (Dictionary<string, object> row in events)
            {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                EnemyState state = plugin.Add(1);
                tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData {
                    spriteDefinitions = new object[4] };
                tk2dSpriteAnimationFrame frame = new tk2dSpriteAnimationFrame {
                    spriteCollection = collection, spriteId = 2, triggerEvent = true,
                    eventInfo = (string)row["info"], eventAudio = (string)row["audio"],
                    eventVfx = (string)row["vfx"], eventStopVfx = (string)row["stop"] };
                tk2dSpriteAnimator animator = Animation(state.actor, frame);
                tk2dBaseSprite sprite = new tk2dBaseSprite { Collection = collection };
                plugin.Receive(1, 1, 0, 1, 1);
                plugin.ApplyEnemyBodyFrame(1, state, sprite);
                Check(sprite.spriteId == 2 && sprite.writes == 1 && animator.nativeCalls == 0,
                    "authored-frame-is-presentation-only " + row["id"]);
                plugin.Receive(1, 1, 0, 2, 2);
                plugin.ApplyEnemyBodyFrame(1, state, sprite);
                Check(sprite.writes == 1 && animator.nativeCalls == 0, "duplicate-frame-no-native-event-replay");
                if (frame.eventInfo == "fire") fire++;
                if (frame.eventInfo == "fire" && (frame.eventAudio != "" || frame.eventVfx != "")) mixed++;
                if (row["script"] == null || (string)row["script"] == "") nullScript++;
            }
            Check(fire > 0 && mixed > 0 && nullScript > 0, "resource-fixture-includes-mixed-fire-and-null-script-exception");

            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            EnemyState st = p.Add(7);
            tk2dSpriteCollectionData c = new tk2dSpriteCollectionData { spriteDefinitions = new object[4] };
            tk2dSpriteAnimationFrame f = new tk2dSpriteAnimationFrame { spriteId = 2, spriteCollection = c };
            tk2dSpriteAnimator original = Animation(st.actor, f);
            tk2dBaseSprite target = new tk2dBaseSprite { Collection = c, spriteId = 3 };
            p.Receive(7, 1, 0, 1, 1, 0, 255); p.ApplyEnemyBodyFrame(7, st, target);
            Check(target.spriteId == 3 && original.nativeCalls == 0, "no-clip-sentinel-holds-current-sprite");
            p.Receive(7, 2, 0, 2, 2, 9); p.ApplyEnemyBodyFrame(7, st, target);
            Check(target.spriteId == 3 && p.enemyBodyFrameInvalid == 1, "missing-clip-fails-with-diagnostic");
            p.Receive(7, 3, 0, 3, 3); f.spriteId = 8; p.ApplyEnemyBodyFrame(7, st, target);
            Check(target.spriteId == 3 && p.enemyBodyFrameInvalid == 2, "missing-frame-resource-cannot-substitute");
            f.spriteId = 1; st.actor = new AIActor();
            tk2dSpriteAnimator replacement = Animation(st.actor, f);
            p.ApplyEnemyBodyFrame(7, st, target);
            Check(st.animator == replacement && target.spriteId == 1
                && original.nativeCalls == 0 && replacement.nativeCalls == 0, "pooled-owner-invalidates-animation-cache");
            st.actor = null; p.ApplyEnemyBodyFrame(7, st, target);
            Check(target.spriteId == 1, "missing-owner-does-not-apply-frame");
            st.actor = new AIActor { throwLookup = true }; st.animator = null;
            p.ApplyEnemyBodyFrame(7, st, target);
            Check(target.spriteId == 1 && st.animator == null, "native-lookup-exception-leaves-presentation-unchanged");
            Console.WriteLine("AUTHORITY nativeUnityExecution=false audioVfxTransport=separate-not-proven-here");
        }
    }
}
