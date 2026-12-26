#requires -Version 7.0
# Issue 2911: C#5, current adapters + real rules against the pre-extraction Git object.
[CmdletBinding()] param()
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot 'test_v8_c1_environment_attribution.ps1')
$rel = 'src/World/EtgMultiplayerTrapAndFuseRules.cs'
$pin = '6ff46b50b82ef087f1e2825ac5c23fb5f4532dbd'
$original = (git --no-optional-locks --no-pager -C $root show --no-textconv ("${pin}:" + $rel)) -join [char]10
if ($LASTEXITCODE -ne 0) { throw "Missing pinned W7 source: $pin" }
$leaf = [IO.File]::ReadAllText((Join-Path $root $rel))
$requests = [IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerEnvironmentRequests.cs'))
function Read-W708Class([string]$text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $c1Options)
    $ns = $tree.GetRoot().Members
    if ($tree.GetRoot().ContainsDiagnostics -or $ns.Count -ne 1 -or
        $ns[0].Name.ToString() -cne 'EtgMultiplayer' -or $ns[0].Members.Count -ne 1) { throw 'NAMESPACE' }
    $ns[0].Members[0]
}
function Verify([string]$coreText,[string]$shellText) {
    $core = Read-W708Class $coreText
    $old = Read-W708Class $original
    $shell = Read-W708Class $shellText
    if ($core.Identifier.ValueText -cne 'TrapAndFuseRules' -or $core.Modifiers.ToString() -cne 'internal static' -or
        $coreText -match 'UnityEngine|HarmonyLib|EtgMultiplayerPlugin' -or $core.Members.Count -ne 26) { throw 'OWNER' }
    if ($shell.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $shell.Modifiers.ToString() -cne 'public partial') { throw 'SHELL' }
    $result = foreach ($i in 0..25) {
        $p = $old.Members[$i]; $c = $core.Members[$i]
        if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $name = $p.Declaration.Variables[0].Identifier.ValueText
            if ($c.ToString() -cne $p.ToString().Replace('private const','internal const')) { throw 'WIRE_VALUE' }
            $alias = @($shell.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
            $expected = $p.ToString().Substring(0,$p.ToString().IndexOf('=')) + '= TrapAndFuseRules.' + $name + ';'
            if ($alias.Count -ne 1 -or $alias[0].ToString() -cne $expected) { throw 'WIRE_ALIAS' }
        } else {
            $name = $p.Identifier.ValueText
            $alias = @($shell.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
            if ($alias.Count -ne 1 -or $alias[0].Modifiers.ToString() -cne $p.Modifiers.ToString() -or
                $alias[0].ReturnType.ToString() -cne $p.ReturnType.ToString() -or
                $alias[0].ParameterList.ToString() -cne $p.ParameterList.ToString()) { throw 'SIGNATURE' }
            $args2 = foreach ($arg in $p.ParameterList.Parameters) { (@($arg.Modifiers | ForEach-Object ValueText) + @($arg.Identifier.ValueText)) -join ' ' }
            $args2 = ($args2 | ForEach-Object { $_.Trim() }) -join ', '
            if ($alias[0].Body.Statements.Count -ne 1 -or $alias[0].Body.Statements[0].ToString() -cne
                ('return TrapAndFuseRules.'+$name+'('+$args2+');')) { throw 'FORWARD' }
        }
        $alias[0].ToString()
    }
    $result
}
$aliases = @(Verify $leaf $requests)
if ($aliases.Count -ne 26) { throw 'ADAPTER_COUNT' }
foreach ($n in @(
    @('OWNER',$leaf.Replace('internal static class','internal partial class'),$requests),
    @('WIRE_VALUE',$leaf.Replace('EnvironmentChestFuseLit = 9','EnvironmentChestFuseLit = 8'),$requests),
    @('WIRE_ALIAS',$leaf,$requests.Replace('= TrapAndFuseRules.EnvironmentChestFuseLit;', '= TrapAndFuseRules.EnvironmentChestFuseKilled;')),
    @('FORWARD',$leaf,$requests.Replace('TrapAndFuseRules.EncodeBrazierFlipVector(dx, dy)','TrapAndFuseRules.EncodeBrazierFlipVector(dy, dx)'))
)) { try { $null = Verify $n[1] $n[2] } catch { if ($_.Exception.Message -ceq $n[0]) { continue }; throw }; throw ('Missed negative: '+$n[0]) }
$pinned = $original.Replace('public partial class EtgMultiplayerPlugin','internal static class W708Pinned')
$fixture = @'
using System;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
ADAPTERS
public static int Main() {
  int checks=0;
  for(int i=0;i<256;i++) {
    byte b=(byte)i; int g,h; bool d,e; float x,y,xx,yy;
    if (IsChestFuseStatus(b)!=W708Pinned.IsChestFuseStatus(b)) throw new Exception("fuse set");
    if (TryDecodeMineCartSwitchDirection(b,out d)!=W708Pinned.TryDecodeMineCartSwitchDirection(b,out e) || d!=e) throw new Exception("minecart");
    if (TryDecodeBrazierAction(b,out d,out x,out y)!=W708Pinned.TryDecodeBrazierAction(b,out e,out xx,out yy)||d!=e||x!=xx||y!=yy) throw new Exception("brazier");
    if (TryDecodeBabyDragunJailAction(b,out g,out d)!=W708Pinned.TryDecodeBabyDragunJailAction(b,out h,out e)||g!=h||d!=e) throw new Exception("dragun");
    if (TryDecodeInvisibleBridgeGeneration(b,out g)!=W708Pinned.TryDecodeInvisibleBridgeGeneration(b,out h)||g!=h) throw new Exception("bridge");
    checks+=5;
    for(int j=0;j<256;j++) for(int flags=0;flags<4;flags++) {
      bool broken=(flags&1)!=0, open=(flags&2)!=0;
      if(ShouldApplyChestFuseTransition(broken,open,b,(byte)j)!=W708Pinned.ShouldApplyChestFuseTransition(broken,open,b,(byte)j)) throw new Exception("transition");
      checks++;
    }
  }
  int[] ints={int.MinValue,-31,-30,-1,0,1,2,3,4,5,29,30,31,int.MaxValue};
  foreach(int v in ints) {
    foreach(bool flag in new bool[]{false,true}) {
      if(ClassifyBasicTrapReplayState(v,flag)!=W708Pinned.ClassifyBasicTrapReplayState(v,flag)) return 2;
      if(EncodeMineCartSwitchDirection(flag)!=W708Pinned.EncodeMineCartSwitchDirection(flag) ||
         EncodeBabyDragunJailAction(v,flag)!=W708Pinned.EncodeBabyDragunJailAction(v,flag)) throw new Exception("encode");
      checks+=3;
    }
    if(EncodeInvisibleBridgeGeneration(v)!=W708Pinned.EncodeInvisibleBridgeGeneration(v) ||
       ComputeInvisibleBridgeSeed(v,17,-23,v)!=W708Pinned.ComputeInvisibleBridgeSeed(v,17,-23,v)) throw new Exception("wrap/seed");
    checks+=2;
  }
  float[] axes={float.NaN,float.NegativeInfinity,-1f,-0f,0f,1f,float.PositiveInfinity};
  foreach(float a in axes) foreach(float b in axes) {
    // Native GetMajorAxis selects Y for equal magnitudes, unlike the old encoder.
    byte expected = Math.Abs(a)==Math.Abs(b)
        ? (b>=0f ? BrazierActionFlipNorth : BrazierActionFlipSouth)
        : W708Pinned.EncodeBrazierFlipVector(a,b);
    if(EncodeBrazierFlipVector(a,b)!=expected) throw new Exception("brazier axes: "+a+", "+b);
    checks++;
  }
  Console.WriteLine("W7-08 PASS: wire, adapters and behavior checks="+checks);
  return 0;
} } }
'@
$fixture = $fixture.Replace('ADAPTERS',($aliases -join [char]10))
$compiled = New-C1Assembly @($leaf,$pinned,$fixture) -Main 'EtgMultiplayer.EtgMultiplayerPlugin'
$run = Invoke-C1Main $compiled
if ($run.exitCode -eq 2) { throw 'Basic trap replay classification changed' }
if ($run.exitCode -ne 0) { throw 'W7-08 fixture failed' }
$mutant = $leaf.Replace('currentState == 3','currentState == 2')
$negative = New-C1Assembly @($mutant,$pinned,$fixture) -Main 'EtgMultiplayer.EtgMultiplayerPlugin'
if ((Invoke-C1Main $negative).exitCode -ne 2) { throw 'Missed trap replay classification mutation' }
$run.stdout
