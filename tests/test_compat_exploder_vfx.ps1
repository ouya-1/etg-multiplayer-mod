#requires -Version 7.0
param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$src = Join-Path $root 'src'

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$staticPassed = 0
$staticFailed = 0
function Test-Static([string]$name, [scriptblock]$check) {
    try {
        & $check
        Write-Output "PASS $name"
        $script:staticPassed++
    } catch {
        Write-Output "FAIL $name :: $($_.Exception.Message)"
        $script:staticFailed++
    }
}

# 1. HarmonyX __state consistency across ALL patches targeting Exploder.Explode or Exploder.HandleExplosion
Test-Static 'Static_HarmonyStateConsistency_ExploderPatches' {
    $methodStateTypes = @{}
    $allMethodDefs = @{}
    foreach ($file in Get-ChildItem -LiteralPath $src -Filter '*.cs' -File) {
        $text = [IO.File]::ReadAllText($file.FullName)
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        $r = $tree.GetRoot()
        foreach ($m in ($r.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })) {
            $mName = $m.Identifier.ValueText
            $stateParam = $m.ParameterList.Parameters | Where-Object { $_.Identifier.ValueText -ceq '__state' } | Select-Object -First 1
            $stateType = if ($null -ne $stateParam) { $stateParam.Type.ToString().Trim() } else { '<none>' }
            if (-not $allMethodDefs.ContainsKey($mName)) { $allMethodDefs[$mName] = @() }
            $allMethodDefs[$mName] += "$($file.Name)::$stateType"
        }
        # Find harmony.Patch calls targeting Exploder.Explode or Exploder.HandleExplosion
        $exploderMatches = [regex]::Matches($text, 'AccessTools\.Method\(\s*typeof\(\s*Exploder\s*\)\s*,\s*"(Explode|HandleExplosion)"[\s\S]{0,450}?harmony\.Patch\([\s\S]{0,400}?\);')
        foreach ($em in $exploderMatches) {
            $target = 'Exploder.' + $em.Groups[1].Value
            $patchNames = [regex]::Matches($em.Value, '"([A-Za-z0-9_]+)"') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -ne $em.Groups[1].Value }
            foreach ($pn in $patchNames) {
                if ($allMethodDefs.ContainsKey($pn)) {
                    foreach ($entry in $allMethodDefs[$pn]) {
                        $st = ($entry -split '::')[1]
                        if (-not $methodStateTypes.ContainsKey($target)) { $methodStateTypes[$target] = New-Object System.Collections.Generic.HashSet[string] }
                        [void]$methodStateTypes[$target].Add($st)
                    }
                }
            }
        }
    }
    foreach ($target in $methodStateTypes.Keys) {
        $nonNone = @($methodStateTypes[$target] | Where-Object { $_ -ne '<none>' })
        if ($nonNone.Count -gt 1) {
            throw "Conflicting __state types on $target : $($nonNone -join ', ')"
        }
    }
    if (-not $methodStateTypes.ContainsKey('Exploder.Explode')) {
        throw 'No Exploder.Explode patch discovered during static scan'
    }
}

# 2. CompatibilityRevision finalized at 385 (PR24) and no 0x38-0x3A / 0xC5 opcode usage in PR20
Test-Static 'Static_NoReservedOpcodes_And_RevisionUnchanged' {
    $protoText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerProtocol.cs'))
    if ($protoText -notmatch 'public const int CompatibilityRevision = 385;') {
        throw 'CompatibilityRevision must be 385'
    }
    $compatFile = Join-Path $src 'EtgMultiplayerCompatExploderVfx.cs'
    if (-not (Test-Path -LiteralPath $compatFile)) {
        throw 'EtgMultiplayerCompatExploderVfx.cs missing'
    }
    $compatText = [IO.File]::ReadAllText($compatFile)
    if ($compatText -notmatch 'public const byte Message = 0x3D;') {
        throw 'CompatExploderVfxWire.Message must be 0x3D'
    }
    if ($compatText -match 'public const byte Message = (0x3[89Aa]|0x[Cc]5);') {
        throw 'Reserved opcode 0x38-0x3A or 0xC5 used'
    }
}

# 3. Receiver never calls native Exploder gameplay APIs
Test-Static 'Static_ReceiverNeverCallsNativeExploder' {
    $compatFile = Join-Path $src 'EtgMultiplayerCompatExploderVfx.cs'
    if (-not (Test-Path -LiteralPath $compatFile)) {
        throw 'EtgMultiplayerCompatExploderVfx.cs missing'
    }
    $text = [IO.File]::ReadAllText($compatFile)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $replayMethod = $tree.GetRoot().DescendantNodes() |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ReplayCompatExploderVisual' } |
        Select-Object -First 1
    if ($null -eq $replayMethod) { throw 'ReplayCompatExploderVisual not found' }
    $body = $replayMethod.ToString()
    if ($body -match 'Exploder\.(Explode|DoDefaultExplosion|DoExplode|HandleExplosion|DoRadialDamage|DoRadialKnockback|DoRadialPush|DoRadialIgnite|DoRadialMajorBreakableDamage)') {
        throw 'Receiver invokes native Exploder gameplay method'
    }
    if ($body -notmatch 'compatExploderReplayDepth\+\+' -or $body -notmatch 'compatExploderReplayDepth--') {
        throw 'Receiver missing reentrancy depth guard'
    }
}

# 4. Minimal wiring present in TransportPolicy, World, Mod
Test-Static 'Static_ThinWiring_Present' {
    $policy = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerTransportPolicy.cs'))
    $world = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerWorld.cs'))
    $mod = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerMod.cs'))
    if ($policy -notmatch 'Row\(0x3D,') { throw 'TransportPolicy missing 0x3D row' }
    if ($world -notmatch 'HandleCompatExploderVfxUplink') { throw 'World missing uplink handler' }
    if ($mod -notmatch 'InstallCompatExploderVfxHooks' -or $mod -notmatch 'HandleCompatExploderVfx\(' -or $mod -notmatch 'ClearCompatExploderVfx\(') {
        throw 'Mod missing thin PR20 wiring'
    }
}

$clrPassed = 0
$clrFailed = 0
$compatPath = Join-Path $src 'EtgMultiplayerCompatExploderVfx.cs'
if (-not (Test-Path -LiteralPath $compatPath)) {
    Write-Output 'FAIL CLR_Fixture_Compile :: EtgMultiplayerCompatExploderVfx.cs missing on target SourceRoot (expected baseline failure)'
    $clrFailed = 23
} else {
    $out = Join-Path $env:TEMP ('etgm-pr20-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $out
    try {
        $wireText = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerProtocol.cs'))
        $wireRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($wireText).GetRoot()
        $wireClass = $wireRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'WireProtocol' } | Select-Object -First 1
        $magicDecl = ($wireClass.Members | Where-Object { $_.ToString() -match '\bMagic\b' } | Select-Object -First 1).ToString()

        $compatText = [IO.File]::ReadAllText($compatPath)
        $compatRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($compatText).GetRoot()
        $pluginClass = $compatRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } | Select-Object -First 1
        $pluginMembers = foreach ($m in $pluginClass.Members) {
            if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $m.Identifier.ValueText -ceq 'InstallCompatExploderVfxHooks') { continue }
            $m.ToString()
        }
        $pureTypes = foreach ($node in $compatRoot.DescendantNodes()) {
            if (($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.EnumDeclarationSyntax] -and ($node.Identifier.ValueText -in @('CompatVfxEventOwner', 'CompatExploderSuppressReason'))) -or
                ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and ($node.Identifier.ValueText -in @('CompatExploderVfxWire', 'CompatExploderVfxGate')))) {
                $node.ToString()
            }
        }
        $productCs = Join-Path $out 'Product.cs'
        $code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
namespace EtgMultiplayer {
    public static class WireProtocol { $magicDecl }
    $($pureTypes -join "`n")
    public partial class EtgMultiplayerPlugin {
        $($pluginMembers -join "`n")
    }
}
"@
        [IO.File]::WriteAllText($productCs, $code, [Text.UTF8Encoding]::new($false))
        $exe = Join-Path $out 'CompatExploderVfxTests.exe'
        $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
        & $csc /nologo /langversion:5 /optimize+ /nowarn:0649,0169,0414 "/main:EtgMultiplayer.EtgMultiplayerPlugin" "/out:$exe" $productCs (Join-Path $PSScriptRoot 'CompatExploderVfxTests.cs')
        if ($LASTEXITCODE -ne 0) { throw 'CLR test fixture compile failed' }
        $output = & $exe
        $clrExit = $LASTEXITCODE
        foreach ($line in $output) {
            Write-Output $line
            if ($line -match '^CLR_SUMMARY passed=(\d+) failed=(\d+)') {
                $clrPassed = [int]$Matches[1]
                $clrFailed = [int]$Matches[2]
            }
        }
        if ($clrExit -ne 0 -and $clrFailed -eq 0) { $clrFailed = 1 }
    } finally {
        if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

$totalPassed = $staticPassed + $clrPassed
$totalFailed = $staticFailed + $clrFailed
Write-Output ("TOTAL_SUMMARY passed=$totalPassed failed=$totalFailed total=" + ($totalPassed + $totalFailed) + " sourceRoot=$root")
if ($totalFailed -gt 0) { exit 1 }
exit 0
