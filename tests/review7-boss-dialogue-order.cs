using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public sealed class GameObject { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
    }
    public sealed class Transform
    {
        public Vector3 position;
        public AIActor actor;
        public T GetComponentInParent<T>() where T : class
        {
            if (typeof(T) == typeof(AIActor)) return actor as T;
            return new ResourcefulRatIntroDoer() as T;
        }
    }
}

namespace HarmonyLib
{
    public sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public sealed class Harmony { public void Patch(MethodInfo method, HarmonyMethod prefix) { } }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name)
        { return type.GetMethod(name, BindingFlags.Public | BindingFlags.Static); }
    }
}

public sealed class ResourcefulRatIntroDoer { }
public sealed class AIActor
{
    public readonly UnityEngine.Transform transform = new UnityEngine.Transform();
    public readonly UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public AIActor() { transform.actor = this; }
}

public static class TextBoxManager
{
    public static bool TIME_INVARIANT;
    public static int shows, clears, immediateClears;
    public static readonly Dictionary<UnityEngine.Transform, string> boxes =
        new Dictionary<UnityEngine.Transform, string>();
    public static bool HasTextBox(UnityEngine.Transform parent) { return boxes.ContainsKey(parent); }
    public static void ShowTextBox(UnityEngine.Vector3 position, UnityEngine.Transform parent,
        float seconds, string text, string audioTag, bool instant)
    { boxes[parent] = text; shows++; }
    public static void ClearTextBox(UnityEngine.Transform parent) { boxes.Remove(parent); clears++; }
    public static void ClearTextBoxImmediate(UnityEngine.Transform parent)
    { boxes.Remove(parent); immediateClears++; }
    public static void Reset()
    { boxes.Clear(); shows = clears = immediateClears = 0; TIME_INVARIANT = false; }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const int MaxInnerPayload = 1164;
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<byte[]> sent = new List<byte[]>();
        public static EtgMultiplayerPlugin Instance;
        private bool hosting, clientBossIntro = true;
        private static int checks, failures;
        private void LogBoth(string message) { }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }

        private static void Check(bool condition, string label)
        {
            checks++;
            if (condition) return;
            failures++;
            Console.WriteLine("FAIL " + label);
        }

        private AIActor AddActor(int id)
        {
            var actor = new AIActor();
            enemyStates[id] = new EnemyState { actor = actor };
            return actor;
        }

        private void Deliver(int id, uint sequence, string text)
        {
            byte[] packet = BossDialogueWire.Encode(new BossDialogueWire.Frame {
                Enemy = (ushort)id, Sequence = sequence,
                Flags = text == null ? (byte)0 : BossDialogueWire.FlagVisible,
                Text = text ?? "", Seconds = 5f, X = 2.25f, Y = 7.5f
            }, ProtocolRevision);
            BossDialogueWire.Frame decoded;
            Check(BossDialogueWire.TryRead(packet, ProtocolRevision, out decoded)
                && decoded.Enemy == id && decoded.Sequence == sequence && decoded.Text == (text ?? ""),
                "real wire round trip enemy=" + id + " sequence=" + sequence);
            HandleBossDialogue(packet);
        }

        private static bool Shows(AIActor actor, string text)
        {
            string actual;
            return TextBoxManager.boxes.TryGetValue(actor.transform, out actual) && actual == text;
        }

        private static EtgMultiplayerPlugin Client()
        {
            TextBoxManager.Reset();
            return new EtgMultiplayerPlugin();
        }

        private static void NormalLines()
        {
            var plugin = Client();
            AIActor actor = plugin.AddActor(0);
            plugin.Deliver(0, 1, "鼠王第一句");
            Check(Shows(actor, "鼠王第一句") && TextBoxManager.TIME_INVARIANT,
                "normal first line uses native text box boundary and invariant reveal");
            plugin.Deliver(0, 2, "鼠王第一句");
            Check(TextBoxManager.shows == 1 && plugin.bossDialogueApplied == 1,
                "normal refresh preserves existing reveal");
            plugin.Deliver(0, 3, null);
            Check(!TextBoxManager.HasTextBox(actor.transform) && !TextBoxManager.TIME_INVARIANT,
                "normal advance clears prior line");
            plugin.Deliver(0, 4, "鼠王第二句");
            Check(Shows(actor, "鼠王第二句"), "normal next line can follow terminal");
            plugin.Deliver(0, 5, "鼠王第三句");
            Check(Shows(actor, "鼠王第三句") && TextBoxManager.immediateClears == 1,
                "new line replaces existing line through original native call");
            plugin.Deliver(0, 6, null);
            Check(plugin.bossDialogueCleared == 2 && plugin.bossDialogueShown.Count == 0,
                "normal final line clears shown bookkeeping");
        }

        private static void DelayedShows()
        {
            var plugin = Client();
            AIActor actor = plugin.AddActor(7);
            plugin.Deliver(7, 10, "旧台词");
            plugin.Deliver(7, 12, null);
            plugin.Deliver(7, 11, "旧台词");
            Check(!TextBoxManager.HasTextBox(actor.transform), "late show cannot reopen cleared dialogue");
            Check(!TextBoxManager.TIME_INVARIANT && plugin.bossDialogueApplied == 1,
                "late show cannot reacquire invariant reveal or apply count");
            plugin.Deliver(7, 12, null);
            Check(plugin.bossDialogueCleared == 1 && TextBoxManager.clears == 1,
                "duplicate clear leaves terminal bookkeeping unchanged");
            plugin.Deliver(7, 13, "新台词");
            plugin.Deliver(7, 11, "旧台词");
            Check(Shows(actor, "新台词"), "late previous line cannot overwrite current line");
            plugin.Deliver(7, 13, "新台词");
            Check(TextBoxManager.shows == 2 && plugin.bossDialogueApplied == 2,
                "duplicate current show remains idempotent");
        }

        private static void DelayedClears()
        {
            var plugin = Client();
            AIActor actor = plugin.AddActor(7);
            plugin.Deliver(7, 20, "第一句");
            plugin.Deliver(7, 22, "第二句");
            plugin.Deliver(7, 21, null);
            Check(Shows(actor, "第二句") && TextBoxManager.TIME_INVARIANT,
                "late clear cannot delete newer line or release invariant reveal");
            Check(plugin.bossDialogueCleared == 0, "stale clear does not count as applied");
            plugin.Deliver(7, 23, null);
            Check(!TextBoxManager.HasTextBox(actor.transform), "newer clear still terminates dialogue");
        }

        private static void IndependentActorsAndWrap()
        {
            var plugin = Client();
            AIActor first = plugin.AddActor(1), second = plugin.AddActor(2);
            plugin.Deliver(1, 100, "一");
            plugin.Deliver(2, 90, "二");
            Check(Shows(first, "一") && Shows(second, "二"), "different actors accept independent sequence progress");
            plugin.Deliver(1, 101, null);
            Check(!TextBoxManager.HasTextBox(first.transform) && Shows(second, "二")
                && TextBoxManager.TIME_INVARIANT, "one terminal preserves other actor and invariant reveal");
            plugin.Deliver(2, 91, null);
            Check(!TextBoxManager.TIME_INVARIANT, "last actor terminal releases invariant reveal");

            plugin = Client();
            AIActor actor = plugin.AddActor(0);
            plugin.Deliver(0, uint.MaxValue - 1, "回绕前");
            plugin.Deliver(0, uint.MaxValue, null);
            plugin.Deliver(0, 1, "回绕后");
            Check(Shows(actor, "回绕后"), "sequence wrap accepts next nonzero show");
            plugin.Deliver(0, uint.MaxValue, null);
            plugin.Deliver(0, uint.MaxValue - 1, "回绕前");
            Check(Shows(actor, "回绕后"), "pre-wrap packets cannot roll back post-wrap dialogue");
        }

        private static void ActorCreationOrder()
        {
            var plugin = Client();
            plugin.Deliver(9, 3, null);
            AIActor actor = plugin.AddActor(9);
            plugin.Deliver(9, 2, "创建前的旧显示");
            Check(!TextBoxManager.HasTextBox(actor.transform),
                "clear before actor creation still prevents late old show");
            plugin.Deliver(9, 4, "当前显示");
            Check(Shows(actor, "当前显示"), "fresh show after actor creation remains accepted");

            plugin = Client();
            plugin.Deliver(9, 1, "首个显示");
            actor = plugin.AddActor(9);
            plugin.Deliver(9, 2, "首个显示");
            Check(Shows(actor, "首个显示"), "periodic newer refresh recovers show received before actor");
        }

        private static void ScopeCleanup()
        {
            var plugin = Client();
            AIActor actor = plugin.AddActor(0);
            plugin.Deliver(0, 100, "旧层显示");
            plugin.RecordBossDialogueShow(actor.transform, "主机采样边界");
            plugin.bossDialogueSequence = 100;
            plugin.ClearBossDialogues();
            Check(plugin.bossDialogues.Count == 0 && plugin.bossDialogueShown.Count == 0
                && plugin.bossDialogueSequence == 0 && !TextBoxManager.TIME_INVARIANT,
                "scope cleanup retains existing host shown counter and reveal reset");
            TextBoxManager.Reset();
            actor = plugin.AddActor(0);
            plugin.Deliver(0, 1, "新层显示");
            Check(Shows(actor, "新层显示"), "scope cleanup permits same enemy id with new sequence space");
            byte[] invalid = BossDialogueWire.Encode(new BossDialogueWire.Frame {
                Enemy = 0, Sequence = 200, Flags = BossDialogueWire.FlagVisible,
                Seconds = 5, Text = "非法版本"
            }, 254);
            plugin.HandleBossDialogue(invalid);
            plugin.Deliver(0, 2, "合法后续");
            Check(Shows(actor, "合法后续"), "invalid wire does not consume valid sequence progress");
        }

        public static int Main()
        {
            NormalLines();
            DelayedShows();
            DelayedClears();
            IndependentActorsAndWrap();
            ActorCreationOrder();
            ScopeCleanup();
            Console.WriteLine("REVIEW7_BOSS_DIALOGUE_ORDER checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
