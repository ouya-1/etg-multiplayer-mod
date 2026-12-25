#requires -Version 7.0
param([string]$CoreDir, [switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
if (!$ProjectionOnly -and !$CoreDir) { throw 'Explicit -CoreDir required for both Harmony patch orders' }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$ui = Join-Path $root 'src/Gameplay/ItemsAndOther/UI'
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles (Join-Path $ui 'EtgMultiplayerMinimapDockDrop.cs')
$methods = $index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -in 'MinimapUpdateDockDragPrefix','MinimapSelectDockItemPostfix','ClearMinimapDockDragState','ContainDockItem','ConsumeMinimapDockTeleportSuppression'
} | ForEach-Object ToString
$dockTypes = @'
struct Vector2 {
    public float x,y;
    public static implicit operator Vector2(Vector3 point) { return new Vector2 { x=point.x,y=point.y }; }
    public static float Distance(Vector2 left,Vector2 right) { return Math.Abs(left.x-right.x); }
}
struct Vector3 {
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
class View {
    public bool IsEnabled;
    public Vector3 ScreenToWorldPoint(Vector3 point) { return point; }
    public float PixelsToUnits() { return 1; }
}
class tk2dSprite {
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
    public void DropPassiveItem(PassiveItem item) { dropped=item; passiveItems.Remove(item); }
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
static class Screen { public static float height=1000; }
class Tuple<TFirst,TSecond> { public TFirst First; public TSecond Second; }
public partial class MinimapUIController {
    internal View minimapCamera=new View(),DockPanel=new View(),DropItemButton,DropItemButtonForeign;
    public bool m_active=true;
    public int m_targetDockIndex,m_selectedDockItemIndex=-1;
    internal List<Tuple<tk2dSprite,PassiveItem>> dockItems=new List<Tuple<tk2dSprite,PassiveItem>>();
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public void SelectDockItem(int index,int panel) { m_selectedDockItemIndex=index; m_targetDockIndex=panel; }
}
'@
$dockMembers = @"
    bool personalPauseActive;
    static FieldInfo minimapUiActiveField=typeof(MinimapUIController).GetField("m_active"),
        minimapUiDockItemsField=typeof(MinimapUIController).GetField("dockItems",BindingFlags.Instance|BindingFlags.NonPublic),
        minimapUiSelectedIndexField=typeof(MinimapUIController).GetField("m_selectedDockItemIndex"), minimapUiIsPanningField;
    static MethodInfo minimapUiDeselectMethod;
    static bool minimapDockDragging,minimapDockDragMoved,minimapDockSuppressTeleport;
    static PassiveItem minimapDockDraggedItem;
    static tk2dSprite minimapDockDraggedSprite;
    static Vector2 minimapDockDragStartMouse;
    static Vector3 minimapDockDragOriginLocal;
    static float minimapDockDragWorldZ;
    static MinimapUIController minimapDockDragController;
    static void TryGetBraveInput(int slot,out BraveInput input) { input=new BraveInput(); }
    static bool IsMinimapDockTooltipBlocked() { return false; }
    static void ClearMinimapDockHoverState() {}
    static void SuppressMinimapDockHoverThisFrame() {}
    static void ArrangeDockItemsAfterDrop(MinimapUIController map) {}
    static float DockTopScreenY(MinimapUIController map) { return 0; }
    $($methods -join "`n")
"@
if ($ProjectionOnly) { return [pscustomobject]@{ Types=$dockTypes; Members=$dockMembers } }
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
$dockTypes
public partial class GameManager {
    public static bool HasInstance=true;
    public static GameManager Instance=new GameManager();
    public PlayerController PrimaryPlayer;
}
public partial class Minimap { public static Minimap Instance=new Minimap(); }
namespace EtgMultiplayer {
class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool localDowned;
    $dockMembers
    static bool nearest,skip;
    public static bool SelectPrefix(ref int index) {
        if (nearest && Input.mousePosition.x>9) index=1;
        return !skip;
    }
    static void Check(string label,float cursor,bool rewrite,int expected,int panel=0,bool veto=false,bool blocked=false,bool click=false) {
        ClearMinimapDockDragState(false);
        nearest=rewrite; skip=veto;
        var map=new MinimapUIController { m_selectedDockItemIndex=0 };
        var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
        for(int slot=0;slot<2;slot++) {
            var item=new PassiveItem { Owner=player,allowed=!blocked };
            player.passiveItems.Add(item);
            map.dockItems.Add(new Tuple<tk2dSprite,PassiveItem> { First=new tk2dSprite {position=new Vector3(slot*18,0,slot)},Second=item });
        }
        PassiveItem intended=expected<0 ? null : player.passiveItems[expected];
        Input.phase=0; Input.mousePosition=new Vector3(cursor,0,0);
        MinimapUpdateDockDragPrefix(map);
        map.SelectDockItem(0,panel);
        if (minimapDockDragging!=(expected>=0)) throw new Exception(label+": wrong drag state");
        if (expected>=0 && (minimapDockDraggedItem!=intended || minimapDockDraggedSprite!=map.dockItems[expected].First || minimapDockDragWorldZ!=expected))
            throw new Exception(label+": drag disagrees with selection");
        map.dockItems.Reverse();
        Input.phase=1; Input.mousePosition=new Vector3(cursor,click ? 0 : 90,0);
        MinimapUpdateDockDragPrefix(map);
        Input.phase=2;
        MinimapUpdateDockDragPrefix(map);
        if (player.dropped!=(blocked || click ? null : intended) || minimapDockDragging) throw new Exception(label+": wrong release");
        if (ConsumeMinimapDockTeleportSuppression()!=(intended!=null && !click) || ConsumeMinimapDockTeleportSuppression())
            throw new Exception(label+": release suppression not single-use");
    }
    static int Main(string[] args) {
        try { Run(args); return 0; }
        catch (Exception error) { Console.Error.WriteLine(args[0]+": "+error.Message); return 1; }
    }
    static void Run(string[] args) {
        var method=typeof(MinimapUIController).GetMethod("SelectDockItem");
        var ours=new Harmony("fixture.dock.drag");
        var peer=new Harmony("fixture.dock.select");
        Action observe=()=>ours.Patch(method,postfix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"MinimapSelectDockItemPostfix"));
        if(args[0]=="drag-first") observe();
        peer.Patch(method,prefix:new HarmonyMethod(typeof(EtgMultiplayerPlugin),"SelectPrefix"));
        if(args[0]=="select-first") observe();
        Check("vanilla first",9.5f,false,0);
        Check("nearest",9.5f,true,1);
        Check("tie",9,true,0);
        Check("outside",-10,false,-1);
        Check("secondary",9.5f,true,-1,1);
        Check("veto",9.5f,true,-1,0,true);
        Check("not droppable",9.5f,true,1,blocked:true);
        Check("click only",9.5f,true,1,click:true);
        Console.WriteLine("PASS dock selection: "+args[0]);
    }
}
}
"@
$scratch = [IO.Directory]::CreateTempSubdirectory('dock-selection-').FullName
try {
    foreach ($library in '0Harmony','MonoMod.RuntimeDetour','MonoMod.Utils','Mono.Cecil') {
        $inputFile = Get-TestInputPlainItem (Join-Path $CoreDir "$library.dll")
        [IO.File]::Copy($inputFile.FullName, (Join-Path $scratch "$library.dll"))
    }
    $source = Join-Path $scratch 'Dock.cs'
    $exe = Join-Path $scratch 'Dock.exe'
    [IO.File]::WriteAllText($source,$fixture)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /nowarn:0649,0414 "/out:$exe" "/reference:$scratch\0Harmony.dll" $source (Join-Path $ui 'EtgMultiplayerMinimapDockDragRules.cs')
    if ($LASTEXITCODE) { throw 'Dock fixture compilation failed' }
    $failed = foreach ($order in 'drag-first','select-first') {
        & $exe $order | Out-Host
        if ($LASTEXITCODE) { $order }
    }
    if ($failed) { throw "Dock selection failed: $failed" }
} finally {
    [IO.Directory]::Delete($scratch,$true)
}
