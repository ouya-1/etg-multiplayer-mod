using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7.0
param([Parameter(Mandatory)][string]$CoreDir)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../../src'
$items = Join-Path $src 'Gameplay/ItemsAndOther'
$CoreDir = (Resolve-Path -LiteralPath $CoreDir).Path
$harmony = Join-Path $CoreDir '0Harmony.dll'
if ([Reflection.AssemblyName]::GetAssemblyName($harmony).Version -ne [version]'2.9.0.0') { throw 'Expected HarmonyX 2.9' }

function Project([string]$path, [string[]]$members) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $tree.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -or $_ -is [NamespaceDeclarationSyntax] } | ForEach-Object {
        foreach ($member in $_.Members) {
            if ($member -is [FieldDeclarationSyntax]) { $name = $member.Declaration.Variables[0].Identifier.ValueText }
            else { $name = $member.Identifier.ValueText }
            if ($name -cin $members) { $member.ToString() }
        }
    }
}
$friendly = Join-Path $items 'Goop/EtgMultiplayerGoopFriendly.cs'
$scope = Project $friendly ('goopFriendlyAuthorDepth FriendlyGoopReplayGuardCore friendlyGoopReplayGuard friendlyGoopCells SetFriendlyGoopCell TrackFriendlyGoopCellAdd PatchFriendlyAlways GoopFriendlyAlwaysPrefix GoopFriendlyAlwaysFinalizer'.Split())
$owner = Project (Join-Path $items 'Goop/EtgMultiplayerGoopReplayApply.cs') 'SetGoopCaptureCellOwner'
$capture = Project (Join-Path $items 'Goop/EtgMultiplayerGoopCaptureReplayCore.cs') 'TrackOwnership'
$rule = Project (Join-Path $items 'Traversal/EtgMultiplayerMasteryHiddenFloorRules.cs') 'ShouldSendClientThrownGoopRequest'
$jar = Project (Join-Path $src 'Runtime/EtgMultiplayerMasteryHiddenFloor.cs') 'ClientBeeJar'
$actions = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerEnvActionSendSynergies.cs'))).GetRoot()
$plugin = $actions.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' }
$bounce = foreach ($member in $plugin.Members) {
    if ($member.ToString() -match 'ClientThrownGoopBounced(Prefix|Postfix)\(') { $member.ToString() }
}
$install = Project (Join-Path $items 'Quest/EtgMultiplayerMasteryActiveItemHooks.cs') 'InstallMasteryActiveItemHooks'
$bind = [regex]::Match($install, '(?s)MethodInfo thrownGoopBounce = .*?harmony\.Patch\(thrownGoopBounce,.*?;\s*}').Value
$always = (Project $friendly 'InstallGoopFriendlyAuthorHooks') -split '\r?\n' | Where-Object { $_ -match 'HarmonyMethod always|PatchFriendlyAlways\(harmony, typeof\(ThrownGoopItem\)' }
$fixture = @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using IntVector2 = System.Int32;
namespace UnityEngine { static class Random { public static float Range(float min,float max) { return min; } } }
namespace EtgMultiplayer {
class MonoBehaviour {}
$jar
struct Vector2 {}
class DebrisObject { public DebrisObject sprite; public Vector2 WorldCenter; }
class PlayerController {
    public object specRigidbody = new object();
    public bool HasActiveBonusSynergy(int id) { return false; }
}
class GameManager {
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer = new PlayerController();
}
class Projectile {
    public GameObject gameObject; public object Owner, Shooter; public bool collidesWithPlayer, collidesWithEnemies;
}
class GameObject { public T GetComponent<T>() where T:new() { return new T(); } }
class Quaternion { public static int Euler(float pitch,float yaw,float roll) { return 0; } }
class SpawnManager {
    public static int shots;
    public static GameObject SpawnProjectile(GameObject source, Vector2 center, int angle) { shots++; return new GameObject(); }
}
class ThrownGoopItem {
    public bool CreatesProjectiles=true, UsesSynergyOverrideProjectile;
    public object goop = new object(); public int NumProjectiles=3, SynergyToCheck;
    public Projectile SynergyProjectile, SourceProjectile=new Projectile();
    public ClientBeeJar jar = new ClientBeeJar();
    public T GetComponent<T>() where T:class { return jar as T; }
    public Action effect; public int native;
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnBounced(DebrisObject debris) { native++; effect(); }
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnHitGround(DebrisObject debris) { OnBounced(debris); }
}
class DeadlyDeadlyGoopManager {
    public class GoopPositionData {}
    public Dictionary<int,GoopPositionData> cells=new Dictionary<int,GoopPositionData>();
}
class MasteryHiddenFloorRules { $rule }
class CaptureState {
    public DeadlyDeadlyGoopManager.GoopPositionData refreshed; public bool ownershipChanged;
    public CaptureState Capture { get { return this; } }
    public CaptureState AddObservation { get { return this; } }
    CaptureState goopAddObservation { get { return this; } }
    $capture
}
public partial class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool IsClient, hosting, sessionStarted, goopNativeInstalling;
    int requests; const byte ThrownGoopTrapAction=1;
    static int ResolveThrownGoopPickupId(ThrownGoopItem item) { return 432; }
    void SendCustomEnvironmentTrapRequest(int id, Vector2 center, byte action) { requests++; }
    CaptureState goopState=new CaptureState();
    static IEqualityComparer<int> GoopCellComparer=EqualityComparer<int>.Default;
    static Dictionary<int,DeadlyDeadlyGoopManager.GoopPositionData> GoopNativeCells(DeadlyDeadlyGoopManager manager) { return manager.cells; }
    $($scope -join "`n")
    $owner
    $($bounce -join "`n")
    static void Friendly(Harmony harmony) { $($always -join "`n") }
    static void Bee(Harmony harmony) { Type hooks=typeof(EtgMultiplayerPlugin); $bind }
    static int failures;
    static void Check(bool ok,string label) { if (!ok) { Console.Error.WriteLine(label); failures++; } }
    void Exercise(string mode, bool throws) {
        Instance=this; hosting=mode=="host"; IsClient=mode=="client"; sessionStarted=mode!="offline";
        SpawnManager.shots=0;
        var item=new ThrownGoopItem(); var debris=new DebrisObject { sprite=new DebrisObject() };
        if (IsClient && throws) item.goop=null;
        var manager=new DeadlyDeadlyGoopManager(); manager.cells[7]=new DeadlyDeadlyGoopManager.GoopPositionData();
        var sentinel=new InvalidOperationException();
        string label=mode+(throws?" throwing":" normal");
        goopFriendlyAuthorDepth=3;
        item.effect=delegate {
            Check(goopFriendlyAuthorDepth==(hosting?5:3),label+" nested depth");
            TrackFriendlyGoopCellAdd(manager,7);
            if (throws) throw sentinel;
        };
        try { item.OnHitGround(debris); Check(!throws,label+" lost exception"); }
        catch (InvalidOperationException error) { Check(throws && error==sentinel,label+" original exception"); }
        Check(goopFriendlyAuthorDepth==3,label+" restored depth="+goopFriendlyAuthorDepth);
        Check(friendlyGoopCells.ContainsKey(manager)==hosting,label+" nested ownership");
        goopFriendlyAuthorDepth=0;
        item.effect=delegate { if (throws) throw sentinel; };
        try { item.OnBounced(debris); Check(!throws || IsClient,label+" lost bounce exception"); }
        catch (InvalidOperationException error) { Check(!IsClient && throws && error==sentinel,label+" bounce exception"); }
        Check(goopFriendlyAuthorDepth==0,label+" final depth="+goopFriendlyAuthorDepth);
        TrackFriendlyGoopCellAdd(manager,7);
        Check(!friendlyGoopCells.ContainsKey(manager)||!friendlyGoopCells[manager].Contains(7),label+" enemy cell marked friendly");
        Check(item.native==(IsClient?(throws?1:0):2) && SpawnManager.shots==(IsClient && !throws?3:0),label+" burst/native");
        Check(requests==(IsClient && !throws?1:0),label+" requests="+requests);
    }
    public static int Run(string order) {
        var harmony=new Harmony("fixture.thrown.goop");
        if (order=="bee-first") Bee(harmony);
        Friendly(harmony);
        if (order=="friendly-first") Bee(harmony);
        var info=Harmony.GetPatchInfo(typeof(ThrownGoopItem).GetMethod("OnBounced"));
        Check(info.Prefixes.Count==2 && info.Postfixes.Count==1 && info.Finalizers.Count==1,"incomplete patch set");
        Check(info.Prefixes[0].PatchMethod.Name==(order=="bee-first"?"ClientThrownGoopBouncedPrefix":"GoopFriendlyAlwaysPrefix"),"prefix order");
        foreach (string mode in new[]{"host","client","offline"})
            foreach (bool throws in new[]{false,true}) new EtgMultiplayerPlugin().Exercise(mode,throws);
        Console.WriteLine(order+" failures="+failures); return failures;
    }
}
class Entry {
    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string file=Path.Combine(args[0],new AssemblyName(request.Name).Name+".dll");
            return File.Exists(file)?Assembly.LoadFrom(file):null;
        };
        try { return EtgMultiplayerPlugin.Run(args[1]); } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
}
"@
$scratch = [IO.Directory]::CreateTempSubdirectory('goop-bounce-').FullName
$source = Join-Path $scratch 'Bounce.cs'
$exe = Join-Path $scratch 'Bounce.exe'
try {
    [IO.File]::WriteAllText($source,$fixture)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /nowarn:0649 "/out:$exe" "/reference:$harmony" $source (Join-Path $items 'Items/EtgMultiplayerClientItemAuthority.cs')
    if ($LASTEXITCODE) { throw 'Bounce compilation failed' }
    $failed = foreach ($order in 'friendly-first','bee-first') {
        & $exe $CoreDir $order | Out-Host
        if ($LASTEXITCODE) { $order }
    }
    if ($failed) { throw "Bounce failures: $failed" }
} finally {
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($scratch,$false)
}
