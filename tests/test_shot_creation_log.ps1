#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$source = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerPlayerShots.cs'))
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
$methods = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
function Member([string]$name) {
    $m = @($methods | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($m.Length -ne 1) { throw "Expected one $name" }
    $m[0]
}
function LogCall([string]$name) {
    $calls = @((Member $name).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'ShotMakeLog'
    })
    if ($calls.Length -ne 1) { throw "Expected one new-shot log in $name" }
    $calls[0].ToString() + ';'
}
$fields = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Declaration.Variables[0].Identifier.ValueText -cmatch '^(?:ShotMakeLog|shotMake)'
} | ForEach-Object { $_.ToString() })
$fixture = @'
using System;
using System.Collections.Generic;
using System.Globalization;
public class ShotLogChecks {
    static class Time { internal static float unscaledTime; }
    static class PlayerShotModel { internal static bool Diag = false, Trace = false; }
    struct Position { public float x,y; }
    sealed class NetworkProjectile { public int owner; public uint id; public ushort template; public byte kind,module,variant,flags; public Position position; }
    sealed class PlayerShot { public NetworkProjectile frame; }
    readonly List<string> lines = new List<string>();
    bool verboseLogs;
    void LogBoth(string line) { lines.Add(line); }
    // PRODUCT_MEMBERS
    void Send(PlayerShot shot) { /*SEND*/ }
    void Receive(PlayerShot shot, int slot) { /*RECEIVE*/ }
    static void Check(bool ok,string label) { if (!ok) throw new Exception(label); }
    public static void Run() {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var shot = new PlayerShot {frame=new NetworkProjectile { owner=2,id=42,template=17,kind=1,module=3,variant=4,flags=5,position=new Position{x=1.5f,y=-2.5f} }};
        var quiet = new ShotLogChecks();
        Time.unscaledTime=1f;
        quiet.Send(shot);
        quiet.Receive(shot,2);
        Check(quiet.lines.Count==0,"default avoids shot detail");
        PlayerShotModel.Trace = true;
        quiet.Send(shot);
        Check(quiet.lines.Count==1,"existing trace switch restores shot detail");
        PlayerShotModel.Trace = false;
        var p=new ShotLogChecks { verboseLogs=true };
        string fields="id=42 tmpl=17 kind=1 mv=3:4 flags=5 pos=1.5,-2.5";
        Time.unscaledTime=.5f; p.Send(shot); p.Receive(shot,2);
        Time.unscaledTime=1f; p.Send(shot); p.Receive(shot,2);
        Check(p.lines.Count==2 && p.lines[0]=="[shots-make] send: "+fields+" (+2 suppressed)" && p.lines[1]=="[shots-make] recv: slot=2 "+fields,"direction gates, text and shared suppression");
        for(int i=2;i<=30;i++) {Time.unscaledTime=i; p.Send(shot); p.Receive(shot,2);}
        Time.unscaledTime=60f; p.Send(shot); p.Receive(shot,2);
        Check(p.lines.Count==60,"shared cap, exact 60s stays in old window");
        Time.unscaledTime=60.25f; p.Receive(shot,2);
        Check(p.lines.Count==61 && p.lines[60]=="[shots-make] recv: slot=2 "+fields+" (+2 suppressed)","next window and suppression suffix");
        // The actual two caller expressions are inside the measurement, not just the callee.
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1024;i++) {p.Receive(shot,2);}
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Console.WriteLine("suppressed receive=1024 allocated="+bytes);
        Check(bytes==0 && p.lines.Count==61,"suppressed receive formats no message");
        p.Send(shot);
        Check(p.lines.Count==62 && p.lines[61]=="[shots-make] send: "+fields+" (+1024 suppressed)","suppressed receive count retained");
        before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1024;i++) {p.Send(shot);}
        bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Console.WriteLine("suppressed send=1024 allocated="+bytes);
        Check(bytes==0 && p.lines.Count==62,"suppressed send formats no message");
        Time.unscaledTime+=1f; p.Receive(shot,2);
        Check(p.lines.Count==63 && p.lines[62]=="[shots-make] recv: slot=2 "+fields+" (+1024 suppressed)","suppressed send count retained");
    }
}
'@
$text = $fixture.Replace('// PRODUCT_MEMBERS', ($fields -join "`n") + "`n" + (Member ShotMakeLog).ToString()).Replace('/*SEND*/', (LogCall CapturePlayerShotNative)).Replace('/*RECEIVE*/', (LogCall HandlePlayerShots))
Add-Type -TypeDefinition $text
[ShotLogChecks]::Run()
'SHOT_MAKE_LOG PASS (offline logging path; no Steam or Unity)'
