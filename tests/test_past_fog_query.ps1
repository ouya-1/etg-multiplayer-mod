#requires -Version 7
param([string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'), [switch]$NegativeControl)
$ErrorActionPreference = 'Stop'
# Exercise the original host sampling statements. Unity's scene search and the send boundary are spies.
$source = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPastScene.cs'))
$tick = $source.IndexOf('private void TickPastScene()', [StringComparison]::Ordinal)
$first = $source.IndexOf('if (!hosting) return;', $tick, [StringComparison]::Ordinal)
$after = $source.IndexOf('foreach (TitleDioramaController ', $first, [StringComparison]::Ordinal)
if ($tick -lt 0 -or $first -lt $tick -or $after -le $first) { throw 'Host sampling section not found.' }
$sample = $source.Substring($first, $after - $first)
if ($NegativeControl) {
    $target = 'if (marine)'; if ([regex]::Matches($sample, [regex]::Escape($target)).Count -ne 1) { throw 'Wrong early-return mutation target.' }
    $sample = $sample.Replace($target, "if (!marine) return;`n            if (marine)")
}
$code = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace FogQueryFixture {
class Component { }
class PastLabMarineController : Component { }
class Transform { public string name; public Transform root { get { return this; } } }
class DimensionFogController {
    public Transform transform = new Transform(); public object gameObject { get { return this; } }
    public float radius, targetRadius; private int m_state;
    public DimensionFogController(string name, float r, float t, int state) { transform.name=name; radius=r; targetRadius=t; m_state=state; }
}
namespace UnityEngine { static class Object {
    public static object fogs; public static int scans;
    public static T[] FindObjectsOfType<T>() { scans++; return (T[])fogs; }
} }
static class Time { public static float unscaledTime; }
static class AccessTools { public static FieldInfo Field(Type t, string name) { return t.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance); } }
static class PastSceneWire {
    public const byte Fog = 1; public class Frame { public byte Kind; public uint Id; public string Source; public float[] Values; }
}
public class Probe {
    bool hosting = true; float pastSceneSampleAt;
    Dictionary<Component,string> pastSceneControllers = new Dictionary<Component,string>();
    List<string> registers = new List<string>(); List<PastSceneWire.Frame> frames = new List<PastSceneWire.Frame>();
    Dictionary<string,uint> ids = new Dictionary<string,uint>(); int sends, afterFog, failures;
    void CollectPastSceneController(Component c, string name) { }
    void SendPastSceneStates() { sends++; }
    string BossChildPath(Transform t, Transform root) { return t.name; }
    void RegisterPastSceneObject(object o, string key) { registers.Add(key); }
    uint PastSceneId(string key) { uint n; if(!ids.TryGetValue(key,out n)) ids.Add(key,n=(uint)ids.Count+1); return n; }
    void PublishPastScene(PastSceneWire.Frame f, bool control) {
        if (control || registers.Count != frames.Count+1 || registers[frames.Count] != f.Source) throw new Exception("fog publication precedes registration or uses wrong channel");
        frames.Add(f);
    }
    void Sample() { /* PRODUCT */ afterFog++; }
    void Expect(bool ok, string label) { if(!ok) { Console.WriteLine("FAIL "+label); failures++; } }
    void CheckFrame(int i, string path, float r, float target, int state) {
        string key="marine-fog/"+path;
        Expect(i<frames.Count && i<registers.Count && registers[i]==key && frames[i].Kind==PastSceneWire.Fog && frames[i].Source==key
            && ids.ContainsKey(key+"/state") && frames[i].Id==ids[key+"/state"] && frames[i].Values.Length==3 && frames[i].Values[0]==r
            && frames[i].Values[1]==target && frames[i].Values[2]==state, "frame "+key);
    }
    public static int Run() {
        var p=new Probe(); var a=new DimensionFogController("fog-a",8,13,1); var b=new DimensionFogController("fog-b",3,5,2);
        UnityEngine.Object.fogs=new[]{a}; p.pastSceneControllers.Add(new Component(),"other");
        for(int i=0;i<20;i++){Time.unscaledTime=i; p.Sample();}
        int irrelevant=UnityEngine.Object.scans;
        p.Expect(irrelevant==0,"non-Marine query count="+irrelevant); p.Expect(p.frames.Count==0 && p.registers.Count==0 && p.sends==20 && p.afterFog==20,"other host sampling continues");
        p.pastSceneControllers.Add(new PastLabMarineController(),"marine"); p.pastSceneControllers.Add(new PastLabMarineController(),"second marine");
        UnityEngine.Object.fogs=new DimensionFogController[0]; Time.unscaledTime=20; p.Sample();
        UnityEngine.Object.fogs=new[]{a,b}; Time.unscaledTime=20.01f; p.Sample();
        p.Expect(UnityEngine.Object.scans==irrelevant+1 && p.frames.Count==0,"sample gate after empty search");
        Time.unscaledTime=20.06f; p.Sample(); p.Expect(UnityEngine.Object.scans==irrelevant+2 && p.frames.Count==2,"late fogs sampled only once");
        p.CheckFrame(0,"fog-a",8,13,1); p.CheckFrame(1,"fog-b",3,5,2);
        a.radius=11; a.targetRadius=17; UnityEngine.Object.fogs=new[]{a}; Time.unscaledTime=21; p.Sample(); p.CheckFrame(2,"fog-a",11,17,1);
        p.pastSceneControllers.Clear(); Time.unscaledTime=22; p.Sample();
        p.Expect(UnityEngine.Object.scans==irrelevant+3 && p.frames.Count==3 && p.registers.Count==3,"no scan after clearing controllers");
        Console.WriteLine("FOG_QUERY nonMarineSamples=20 nonMarineQueries="+irrelevant+" marineFrames="+p.frames.Count+" failures="+p.failures+" native=false"); return p.failures;
    }
} }
'@
Add-Type -TypeDefinition $code.Replace('/* PRODUCT */', $sample) -CompilerOptions '/optimize+'
if ([FogQueryFixture.Probe]::Run()) { exit 1 }
