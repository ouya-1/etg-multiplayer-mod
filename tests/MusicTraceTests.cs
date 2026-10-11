using System;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine
{
    public class Object { }
    public static class Time { public static int frameCount = 12; }
}
public class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public UnityEngine.Object Dungeon = new UnityEngine.Object();
}
public class DungeonFloorMusicController
{
    public int m_currentState = 2;
    public bool m_overrideMusic = true, m_isVictoryState;
    public float m_cooldownTimerRemaining = -1;
    public void SwitchToBossMusic(string name, UnityEngine.Object source) { }
}
public sealed partial class RealPlayProbe
{
    private static RealPlayProbe instance;
    private List<string> lines = new List<string>();
    private bool throwLog;
    private void Log(string text) { if (throwLog) throw new Exception("log"); lines.Add(text); }
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception(name);
    }
    public static int Main()
    {
        RealPlayProbe p = instance = new RealPlayProbe();
        var controller = new DungeonFloorMusicController();
        MethodInfo method = typeof(DungeonFloorMusicController).GetMethod("SwitchToBossMusic");
        object[] args = { "Play_MUS_Test", null };
        Check(ObserveProbeMusic(controller, method, args, null) == null, "normal return unchanged");
        Check(p.lines[0].Contains("event=Play_MUS_Test") && p.lines[0].Contains("outcome=returned")
            && p.lines[0].Contains("m_overrideMusic=True"), "native call and state recorded");
        Exception original = new InvalidOperationException("native");
        Check(ReferenceEquals(ObserveProbeMusic(controller, method, args, original), original),
            "original exception identity preserved");
        Check(p.lines[1].Contains("outcome=threw"), "exception recorded");
        for (int i = 0; i < 600; i++) ObserveProbeMusic(controller, method, args, null);
        Check(p.lines.Count == 257 && p.lines[256].Contains("truncated"), "bounded with explicit truncation");
        GameManager.Instance.Dungeon = new UnityEngine.Object();
        ObserveProbeMusic(controller, method, args, null);
        Check(p.lines.Count == 258 && p.musicTraceCount == 1, "new dungeon resets bound");
        p.throwLog = true;
        Check(ReferenceEquals(ObserveProbeMusic(controller, method, args, original), original),
            "observer exception cannot replace native exception");
        instance = null;
        Check(ReferenceEquals(ObserveProbeMusic(controller, method, args, original), original),
            "absent probe preserves exception");
        Console.WriteLine("MUSIC-TRACE checks=" + checks + " failures=0 nativeUnityExecution=false");
        return 0;
    }
}
