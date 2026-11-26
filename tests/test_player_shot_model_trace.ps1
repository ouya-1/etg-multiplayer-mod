#requires -Version 7.0
param([string]$ProbeSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayPlayerShotModelTrace.cs')))
$ErrorActionPreference = 'Stop'
# Compile the whole probe partial in memory. Only its inputs and external API are stand-ins.
Add-Type -TypeDefinition ($ProbeSource + @'

namespace UnityEngine {
    public struct Vector2 { public float x, y; }
    public struct Vector3 {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public class Transform { public Vector3 position { get; set; } }
    public static class Time { public const int frameCount = 40; public const float unscaledTime = 2; }
}
public class tk2dSprite { public Transform transform { get; } = new Transform(); }
namespace EtgMultiplayer { public class EtgMultiplayerPlugin { public static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin(); } }
namespace HarmonyLib {
    public class Harmony { }
    public static class AccessTools {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name); }
        public static PropertyInfo Property(Type type, string name) { return type.GetProperty(name); }
    }
}
public sealed partial class RealPlayProbe {
    private string output = "", role = "source";
    private void Log(string text) { }
    private sealed class Frame {
        public uint id = 17, sourceMillis = 2000;
        public float lastPacket = 2;
        public Vector3 position;
        public Vector2 velocity = new Vector2 { x = 4, y = 8 };
    }
    private sealed class Model { public float x = 2, y = 2, time = 1; }
    private sealed class Clock { public float displayTime = 1.25f; }
    private sealed class Motion { public float NewestTime { get { return 1; } } }
    private sealed class Shot {
        public Frame frame = new Frame(); public tk2dSprite visual;
        public object model = new Model(); public bool modelLinear = true;
        public Clock clock = new Clock(); public Motion motion = new Motion();
    }
    public static string SampleShotModelCsv() {
        var probe = new RealPlayProbe { shotModelInstalled = true, shotModelRows = new ShotModelRow[5] };
        var shot = new Shot();
        using (var stream = new MemoryStream())
        using (probe.shotModelWriter = new StreamWriter(stream, new UTF8Encoding(false))) {
            probe.shotModelWriter.WriteLine(string.Join(",", ShotModelColumns));
            shot.frame.position = new Vector3(12, 18, 50);
            probe.RecordShotModelShot(0, shot, 0, null);
            probe.role = "receiver";
            shot.frame.position = new Vector3(20, 30, 40); // Latest received sample, not displayed yet.
            shot.visual = new tk2dSprite();
            shot.visual.transform.position = new Vector3(6, 8, 10);
            probe.RecordShotModelShot(1, shot, 0, null);
            shot.visual.transform.position = new Vector3(0, 0, 0);
            shot.model = new Model { x = -1, y = -2 }; // (anchor + v * .25) is also the origin.
            probe.RecordShotModelShot(1, shot, 0, null);
            shot.visual = null;
            probe.RecordShotModelShot(1, shot, 0, null);
            shot.visual = new tk2dSprite();
            shot.visual.transform.position = new Vector3(3, 4, 5);
            shot.model = new object(); // Missing model fields must not erase the position or invent an error.
            probe.RecordShotModelShot(1, shot, 0, null);
            probe.shotModelWriter.Flush();
            return Encoding.UTF8.GetString(stream.ToArray());
        }
    }
}
'@)
$csv = [RealPlayProbe]::SampleShotModelCsv()
$rows = @($csv | ConvertFrom-Csv)
$source, $shown, $origin, $missing, $partial = $rows
$checks = [ordered]@{
    'five rows, unchanged column order' = $rows.Count -eq 5 -and ($source.PSObject.Properties.Name -join ',') -ceq 'frame,tick,role,channel,id,sourceMillis,sourceTick,receivedAt,displayTime,model,decision,mode,anchorT,px,py,pz,ax,ay,errPx,budgetPx,intervalMs'
    'source still samples frame.position' = "$($source.channel):$($source.px),$($source.py),$($source.pz);$($source.errPx)" -ceq '0:12,18,50;10'
    'receiver samples visual.transform.position' = "$($shown.channel):$($shown.px),$($shown.py),$($shown.pz)" -ceq '1:6,8,10'
    'receiver-local residual to (3,4), not distance to source (12,18)' = $shown.errPx -ceq '5'
    'observed origin and exact model match are real zeros' = "$($origin.px),$($origin.py),$($origin.pz);$($origin.errPx)" -ceq '0,0,0;0'
    'no visual: model identity retained, coordinates missing, no error sample' = "$($missing.channel):$($missing.id):$($missing.model):$($missing.px),$($missing.py),$($missing.pz)" -ceq '1:17:1:NaN,NaN,NaN' -and $missing.errPx -ceq ''
    'missing model fields: position survives without a guessed zero error' = "$($partial.px),$($partial.py),$($partial.pz)" -ceq '3,4,5' -and $partial.errPx -ceq ''
}
foreach ($case in $checks.GetEnumerator()) { "$(if ($case.Value) { 'PASS' } else { 'FAIL' }) $($case.Key)" }
if ($checks.Values -contains $false) { throw "Shot-model trace regression failed. Actual CSV:`n$csv" }
