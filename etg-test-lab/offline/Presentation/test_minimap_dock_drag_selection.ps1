#requires -Version 7.0
param([string]$CoreDir = $env:ETGM_BEPINEX_CORE, [string]$NativeSource = $env:ETGM_DECOMPILED_ROOT)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$ui = Join-Path $root 'src/Gameplay/ItemsAndOther/UI'
if (!$NativeSource) { $NativeSource = Join-Path $root 'decompiled' }
$nativePath = Join-Path $NativeSource 'MinimapUIController.cs'
if (!$CoreDir -or ![IO.File]::Exists($nativePath)) {
    Write-Output 'BLOCKED: requires ETGM_BEPINEX_CORE (-CoreDir) and MinimapUIController.cs under ETGM_DECOMPILED_ROOT (-NativeSource)'
    exit 2
}
$CoreDir = (Resolve-Path -LiteralPath $CoreDir).Path
$native = [IO.File]::ReadAllText($nativePath)
$start = $native.IndexOf('Vector2 vector3 = BraveUtility.GetMinimapViewportPosition(vector2);')
$release = $native.Substring($start, $native.IndexOf('m_isPanning = false;', $start) - $start)
$mapFixture = & (Join-Path $PSScriptRoot '../World/test_plan_2359_f3_map_teleport.ps1') -DockFixture
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles (Join-Path $ui 'EtgMultiplayerMinimapDockDrop.cs')
$methods = $index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -in 'MinimapUpdateDockDragPrefix','MinimapSelectDockItemPostfix','ClearMinimapDockDragState','ContainDockItem'
} | ForEach-Object ToString
$fixture = @"
using System.Runtime.CompilerServices;
$mapFixture
public struct Vector2 {
    public float x,y;
    public static implicit operator Vector2(Vector3 point) { return new Vector2 { x=point.x,y=point.y }; }
    public static float Distance(Vector2 left,Vector2 right) { return (float)Math.Sqrt(Math.Pow(left.x-right.x,2)+Math.Pow(left.y-right.y,2)); }
}
public struct Vector3 {
    public float x,y,z;
    public Vector3(float horizontal,float vertical,float depth) { x=horizontal;y=vertical;z=depth; }
    public Vector2 XY() { return this; }
}
static class Input {
    public static Vector3 mousePosition;
    public static int phase;
    public static bool GetMouseButtonDown(int button) { return phase==0; }
    public static bool GetMouseButton(int button) { return phase==1; }
    public static bool GetMouseButtonUp(int button) { return phase==2; }
}
public class View {
    public bool IsEnabled;
    public Vector3 ScreenToWorldPoint(Vector3 point) { return point; }
    public float PixelsToUnits() { return 1; }
}
public class tk2dSprite {
    public Vector3 localPosition,position;
    public tk2dSprite transform { get { return this; } }
    public Vector2 WorldCenter { get { return position; } }
}
public class PassiveItem {
    public PlayerController Owner;
    public bool allowed=true;
    public bool CanActuallyBeDropped(PlayerController player) { return allowed && Owner==player; }
}
public partial class PlayerController {
    public bool IsGhost,IsInputOverridden;
    public List<PassiveItem> passiveItems=new List<PassiveItem>();
    public PassiveItem dropped;
    public int drops;
    public void DropPassiveItem(PassiveItem item) { drops++; dropped=item; passiveItems.Remove(item); }
}
public partial class GameManager {
    public bool IsPaused;
}
public partial class Minimap {
    public static bool HasInstance=true;
    public bool IsFullscreen=true,HeldOpen=true;
}
class Pixelator {
    public static bool HasInstance=true;
    public static Pixelator Instance=new Pixelator();
    public float CurrentTileScale=1;
}
class BraveInput {
    public BraveInput ActiveActions,MapAction;
    public bool IsPressed;
    public bool IsKeyboardAndMouse() { return true; }
}
static class Screen { public static int width=1000,height=1000; }
static class BraveUtility {
    public static Vector2 GetMinimapViewportPosition(Vector2 point) { return new Vector2 { x=point.x/Screen.width,y=point.y/Screen.height }; }
}
public class dfSprite {}
public class Tuple<TFirst,TSecond> { public TFirst First; public TSecond Second; }
public partial class MinimapUIController {
    public View minimapCamera=new View(),DockPanel=new View(),DropItemButton,DropItemButtonForeign;
    public bool m_active=true;
    public int m_targetDockIndex,m_selectedDockItemIndex=-1;
    public List<Tuple<tk2dSprite,PassiveItem>> dockItems=new List<Tuple<tk2dSprite,PassiveItem>>();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void SelectDockItem(int index,int panel) { m_selectedDockItemIndex=index; m_targetDockIndex=panel; }
    public float m_panPixelDistTravelled;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update() {
        if (Input.GetMouseButtonUp(0)) {
            Vector2 vector2=Input.mousePosition;
            $release
        }
    }
}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    bool personalPauseActive;
    static void MinimapUpdateDockHoverPostfix() {}
    static void TryGetBraveInput(int slot,out BraveInput input) { input=new BraveInput(); }
    static bool IsMinimapDockTooltipBlocked() { return false; }
    static void ClearMinimapDockHoverState() {}
    static void SuppressMinimapDockHoverThisFrame() {}
    static void ArrangeDockItemsAfterDrop(MinimapUIController map) {}
    static float DockTopScreenY(MinimapUIController map) { return 0; }
    $($methods -join "`n")
    static bool nearest,skip;
    static int releaseErrors;
    public static bool SelectPrefix(ref int index) {
        if (nearest && Input.mousePosition.x>9) index=1;
        return !skip;
    }
    static void Check(string label,float cursor,bool rewrite,int expected,int panel=0,bool veto=false,bool blocked=false,bool click=false) {
        ClearMinimapDockDragState(false);
        nearest=rewrite; skip=veto;
        var map=new MinimapUIController { m_selectedDockItemIndex=0 };
        var player=GameManager.Instance.AllPlayers[0]=new PlayerController();
        for(int slot=0;slot<2;slot++) {
            var item=new PassiveItem { Owner=player,allowed=!blocked };
            player.passiveItems.Add(item);
            map.dockItems.Add(new Tuple<tk2dSprite,PassiveItem> { First=new tk2dSprite {position=new Vector3(slot*18,0,slot)},Second=item });
        }
        PassiveItem intended=expected<0 ? null : player.passiveItems[expected];
        Input.phase=0; Input.mousePosition=new Vector3(cursor,0,0);
        map.Update();
        map.SelectDockItem(0,panel);
        if (minimapDockDragging!=(expected>=0)) throw new Exception(label+": wrong drag state");
        if (expected>=0 && (minimapDockDraggedItem!=intended || minimapDockDraggedSprite!=map.dockItems[expected].First || minimapDockDragWorldZ!=expected))
            throw new Exception(label+": drag disagrees with selection");
        map.dockItems.Reverse();
        Input.phase=1; Input.mousePosition=new Vector3(cursor,click ? 0 : 90,0);
        map.Update();
        Input.phase=2;
        map.Update();
        if (player.dropped!=(blocked || click ? null : intended) || minimapDockDragging) throw new Exception(label+": wrong release");
    }
    static void Release(bool client,string gesture) {
        var plugin=New();
        plugin.Receive(16);
        plugin.HasManualPeer=client;
        var map=plugin.controller;
        var player=plugin.one;
        var item=new PassiveItem { Owner=player,allowed=gesture!="blocked" };
        player.passiveItems.Add(item);
        map.dockItems.Add(new Tuple<tk2dSprite,PassiveItem> { First=new tk2dSprite { position=new Vector3(400,50,0) }, Second=item });
        bool normal=gesture=="map";
        var start=new Vector3(400,normal ? 350 : 50,0);
        var end=new Vector3(400,gesture=="click" ? 50 : 350,0);
        Input.phase=0; Input.mousePosition=start; map.Update();
        if (!normal) map.SelectDockItem(0,0);
        if (gesture=="still" || gesture=="drag") {
            Input.phase=1; Input.mousePosition=gesture=="still" ? start : end; map.Update();
        }
        Input.phase=2; Input.mousePosition=end; map.Update();
        string result=(client ? "client " : "host ")+gesture+" dropped="+(player.dropped==item)+" requests="+plugin.sent.Count+" native="+map.nativeEntries;
        Console.WriteLine(result);
        bool drop=!normal && gesture!="click" && gesture!="blocked";
        if (player.drops!=(drop ? 1 : 0) || (player.dropped==item)!=drop || minimapDockDragging || plugin.sent.Count!=(normal && client ? 1 : 0)
            || (plugin.sent.Count!=0 && !plugin.SentRequest(0,1)) || map.nativeEntries!=(normal && !client ? 1 : 0)) releaseErrors++;
        if (normal) return;
        Check(!ConsumeMinimapDockTeleportSuppression(),result+": suppression survived release");
        Input.phase=0; Input.mousePosition=new Vector3(400,350,0); map.Update();
        Input.phase=2; map.Update();
        Check(client ? plugin.sent.Count==1 && plugin.SentRequest(0,1) && map.nativeEntries==0
                     : plugin.sent.Count==0 && map.nativeEntries==1,result+": next map click");
    }
    static int Main(string[] args) {
        try { Run(args); return 0; }
        catch (Exception error) { Console.Error.WriteLine(args[0]+": "+error.Message); return 1; }
    }
    static void Run(string[] args) {
        var method=typeof(MinimapUIController).GetMethod("SelectDockItem");
        var peer=new Harmony("fixture.dock.select");
        if(args[0]=="drag-first") New();
        var prior=Harmony.GetPatchInfo(method);
        Check((prior!=null && prior.Postfixes.Count==1)==(args[0]=="drag-first"),"dock registration order");
        peer.Patch(method,prefix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"SelectPrefix"));
        if(args[0]=="select-first") New();
        Check("vanilla first",9.5f,false,0);
        Check("nearest",9.5f,true,1);
        Check("tie",9,true,0);
        Check("outside",-10,false,-1);
        Check("secondary",9.5f,true,-1,1);
        Check("veto",9.5f,true,-1,0,true);
        Check("not droppable",9.5f,true,1,blocked:true);
        Check("click only",9.5f,true,1,click:true);
        nearest=skip=false;
        foreach (bool client in new[] { false,true })
            foreach (string gesture in new[] { "map","click","drag","fast","still","blocked","map" }) Release(client,gesture);
        Check(releaseErrors==0,"wrong releases: "+releaseErrors);
        Console.WriteLine("PASS dock selection: "+args[0]);
    }
}
}
"@
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($name in 'mscorlib.dll','System.dll','System.Core.dll') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework $name))
    }
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $CoreDir '0Harmony.dll'))
)
$options = $index.Compilation.SyntaxTrees[0].Options
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture,$options)
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $ui 'EtgMultiplayerMinimapDockDragRules.cs')),$options)
)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Dock',$trees,$references,
    [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('ConsoleApplication'))
$stream = [IO.MemoryStream]::new()
try {
    $result = $compilation.Emit($stream)
    if (!$result.Success) { throw ($result.Diagnostics -join "`n") }
    $image = [Convert]::ToBase64String($stream.ToArray())
} finally { $stream.Dispose() }
$entry = @'
using System;
using System.IO;
using System.Reflection;
class Entry {
    static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string file=Path.Combine(args[0],new AssemblyName(request.Name).Name+".dll");
            return File.Exists(file)?Assembly.LoadFrom(file):null;
        };
        var dock=Assembly.Load(Convert.FromBase64String(Console.ReadLine()));
        return (int)dock.EntryPoint.Invoke(null,new object[]{new[]{args[1]}});
    }
}
'@
$scratch = [IO.Directory]::CreateTempSubdirectory('dock-selection-').FullName
$source = Join-Path $scratch 'Entry.cs'
$exe = Join-Path $scratch 'Entry.exe'
try {
    [IO.File]::WriteAllText($source,$entry)
    & (Join-Path $framework 'csc.exe') /nologo /langversion:5 "/out:$exe" $source
    if ($LASTEXITCODE) { throw 'Dock entry compilation failed' }
    $failed = foreach ($order in 'drag-first','select-first') {
        $image | & $exe $CoreDir $order | Out-Host
        if ($LASTEXITCODE) { $order }
    }
    if ($failed) { throw "Dock selection failed: $failed" }
} finally {
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($scratch,$false)
}
