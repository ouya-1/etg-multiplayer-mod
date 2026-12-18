#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$p = Join-Path $root 'src/Presentation/EtgMultiplayerModPresentationUi.cs'
$h = Join-Path $root 'src/Presentation/EtgMultiplayerCorpsePresentation.cs'
$source = [IO.File]::ReadAllText($p)
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach ($f in $p,$h) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($f), $parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
}
$production = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse)
$all = $production.GetRoot().DescendantNodes()
if ($all.Where({ $_.Kind().ToString() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' }).Count) {
    throw 'Presentation exit still contains a plugin partial'
}
$service = $all.Where({ $_.Kind().ToString() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -eq 'NetworkPresentationUi' })[0]
if (!$service) { throw 'Cannot locate presentation service' }
$ports = 'IWindow','window','NetworkPresentationUi','EnsureResolution','SWP_NOSIZE','TryPlace','SyncInput','TryGetBraveInput','ReleaseInput','NativeWindow','InstallCostume'
$isolated = foreach ($m in $service.Members) {
    $name = if ($m.Kind().ToString() -eq 'FieldDeclaration') { $m.Declaration.Variables[0].Identifier.ValueText } else { $m.Identifier.ValueText }
    if ($ports -contains $name) { $m.ToFullString() }
}
$body = 'internal sealed class NetworkPresentationUi {'+[Environment]::NewLine+($isolated -join [Environment]::NewLine)+[Environment]::NewLine+'}'
$tick = $service.Members.Where({ $_.Kind().ToString() -eq 'MethodDeclaration' -and $_.Identifier.ValueText -eq 'TickGhosts' })[0]
if (!$tick) { throw 'Cannot locate ghost update' }
$retire = @($tick.Body.DescendantNodes().Where({
    $_.Kind().ToString() -eq 'IfStatement' -and
    $_.Condition.ToString().Contains('knownId != p.charIdentity') -and
    $_.Statement.ToString().Contains('UnityEngine.Object.Destroy(go)')
}))
if ($retire.Count -ne 1 -or !$retire[0].Statement.ToString().Contains('ghosts.Remove(kv.Key)')) {
    throw 'Cannot locate replacement path'
}
$prefix = @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine {
  internal sealed class GameObject { internal readonly object transform=new object(); internal int destroyed; }
  internal static class Object { internal static void Destroy(GameObject o){ if(o!=null && ++o.destroyed!=1)throw new System.Exception("double destroy"); } }
}
namespace EtgMultiplayer {
internal sealed class PlayerController {
    public int PlayerIDX; public int locked, cleared;
    public void SetInputOverride(string ignored) { locked++; }
    public void ClearInputOverride(string ignored) { cleared++; }
}
internal sealed class BraveInput {
    public static BraveInput current; public int flushed;
    public static bool HasInstanceForPlayer(int id) { return id == 1 && current != null; }
    public static BraveInput GetInstanceForPlayer(int id) { return current; }
    public void Flush() { flushed++; }
}
internal static class Screen {
    public static bool fullScreen { get { throw new Exception("real window port called"); } }
    public static int width { get { throw new Exception("real window port called"); } }
    public static int height { get { throw new Exception("real window port called"); } }
    public static void SetResolution(int w,int h,bool fs) { throw new Exception("real window port called"); }
}
internal sealed class tk2dSpriteAnimation { public object[] clips=new object[1]; }
internal sealed class tk2dSpriteAnimator {
    public tk2dSpriteAnimation Library; public string trace="";
    public void Stop(){trace+="S";} public void ForceClearCurrentClip(){trace+="C";}
}
'@
$fixture = @'
internal sealed class RetirementProbe {
    private sealed class Peer { internal byte charIdentity; internal int assignedSlot; }
    private static class DrawSmoothing { internal static void Clear(object value) {} }
    private readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
    private readonly HashSet<int> ghostBodies=new HashSet<int>(),ghostShips=new HashSet<int>();
    private string order="";
    private void ReleasePresentation(int slot){order+="R";}
    private void DestroyShadowPeer(int slot){order+="S";}
    private void DetachPlayerCheeseGhost(int slot){order+="C";}
    private void RetirePlayerCardboardGhost(int slot){order+="B";}
    private void Tick(KeyValuePair<int,Peer> kv, byte knownId, bool wantShip) {
        GameObject go;ghosts.TryGetValue(kv.Key,out go);Peer p=kv.Value;
__RETIRE__
    }
    internal void VerifyRetirement() {
        GameObject old=new GameObject();ghosts[7]=old;ghostBodies.Add(7);
        Peer p=new Peer();p.charIdentity=3;p.assignedSlot=1;
        KeyValuePair<int,Peer> kv=new KeyValuePair<int,Peer>(7,p);
        Tick(kv,2,false); Tick(kv,2,false);
        if(old.destroyed!=1 || order!="RSCB" || ghosts.Count!=0 || ghostBodies.Count!=0)throw new Exception("ghost retirement");
        GameObject fresh=new GameObject();ghosts[7]=fresh;Tick(kv,3,false);
        if(fresh.destroyed!=0 || old.destroyed!=1)throw new Exception("replacement destroyed twice");
    }
}
public static class W22NineFixture {
  private sealed class Win : NetworkPresentationUi.IWindow {
    public IntPtr handle; public bool visible; public int placed,resized; public uint flags;
    public void EnsureResolution(int w,int h){if(w==640 && h==360) resized++;}
    public IntPtr Find(){return handle;}
    public bool Visible(IntPtr h){Check(h==handle,"handle");return visible;}
    public void Place(IntPtr h,IntPtr after,int x,int y,uint f){Check(h==handle && after==(IntPtr)1 && x==2 && y==3,"placement");flags=f;placed++;}
  }
  private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
  public static void Run() {
    new RetirementProbe().VerifyRetirement();
    Win first=new Win(), other=new Win();
    NetworkPresentationUi a=new NetworkPresentationUi(first),b=new NetworkPresentationUi(other);
    a.EnsureResolution(640,360);Check(first.resized==1 && other.resized==0,"resolution ownership");
    Check(!a.TryPlace((IntPtr)1,2,3) && first.placed==0,"no window");
    first.handle=(IntPtr)11;Check(a.TryPlace((IntPtr)1,2,3) && first.flags==0x51,"hidden");
    first.visible=true;Check(a.TryPlace((IntPtr)1,2,3) && first.flags==0x11,"visible");
    Check(!b.TryPlace((IntPtr)1,2,3) && other.placed==0,"window isolation");
    PlayerController locked=null,p=new PlayerController();p.PlayerIDX=0;
    BraveInput input;Check(!NetworkPresentationUi.TryGetBraveInput(-1,out input) && input==null,"no input");
    NetworkPresentationUi.SyncInput(p,ref locked,"panel");NetworkPresentationUi.SyncInput(p,ref locked,"panel");
    NetworkPresentationUi.ReleaseInput(ref locked,"panel");NetworkPresentationUi.ReleaseInput(ref locked,"panel");
    Check(p.locked==1 && p.cleared==1 && locked==null,"idempotent unlock without input");
    BraveInput.current=new BraveInput();p.PlayerIDX=1;NetworkPresentationUi.SyncInput(p,ref locked,"panel");
    NetworkPresentationUi.SyncInput(null,ref locked,"panel");Check(BraveInput.current.flushed==1 && p.cleared==2,"flush existing input");
    tk2dSpriteAnimator anim=new tk2dSpriteAnimator();tk2dSpriteAnimation lib=new tk2dSpriteAnimation();
    long missing=0,swaps=0;byte old=0;bool alt=false;
    Check(!NetworkPresentationUi.InstallCostume(anim,null,2,true,ref old,ref alt,ref missing,ref swaps) && missing==1 && swaps==0,"invalid costume");
    Check(NetworkPresentationUi.InstallCostume(anim,lib,2,true,ref old,ref alt,ref missing,ref swaps),"replace");
    Check(NetworkPresentationUi.InstallCostume(anim,lib,2,true,ref old,ref alt,ref missing,ref swaps) && anim.trace=="SC" && swaps==1 && old==2 && alt,"duplicate replacement");
  }
}}
'@
$fixture = $fixture.Replace('__RETIRE__',$retire[0].ToString().Replace('host.',''))
Add-Type -TypeDefinition ($prefix+[Environment]::NewLine+$body+[Environment]::NewLine+$fixture) -CompilerOptions '/langversion:5'
[EtgMultiplayer.W22NineFixture]::Run()
'PASS: C# 5 presentation-service fixture; missing/hidden/visible window, instance isolation, failed input lookup, repeated unlock, and idempotent costume installation.'
