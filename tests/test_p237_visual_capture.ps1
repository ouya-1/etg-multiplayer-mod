#requires -Version 7.0
param(
    [string]$Product = (Join-Path (Split-Path -Parent $PSScriptRoot) 'build/EtgMultiplayerMod.dll'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [ValidateSet('none','reallocate','stale-vertices')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture '' 'etgm-p237-visuals-'
$result = [ordered]@{ status = 'INCOMPLETE'; negativeControl = $NegativeControl; nativeUnity = $false; window = 'NOT_USED';
    boundary = 'Warmed 0 B covers ReadLocalPlayerMesh capture in boundary fixture, not a full Unity tick' }
$costs = [Collections.Generic.List[object]]::new()
try {
    Add-Type -Path (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll')
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $Product).Path)
    try {
        foreach ($name in @('TickBossActorVisuals','TickRoomChallengePlaceables','TickMovingHazards','SampleMovingHazards','TickScarfMesh','ReadQuadPattern','ReadLocalPlayerMesh')) {
            $owner = if ($name -ceq 'SampleMovingHazards') { 'EtgMultiplayer.MovingHazardReplication' } else { 'EtgMultiplayer.EtgMultiplayerPlugin' }
            $type = $module.GetType($owner)
            $method = @($type.Methods | Where-Object Name -CEQ $name)
            if ($method.Count -ne 1) { throw "Missing method $name" }
            $arrays = 0
            $inExistingLog = $false
            $logBoxes = 0
            $logArrays = 0
            $lazyStateNewObjs = 0
            $instructions = $method[0].Body.Instructions
            if ($name -ceq 'TickMovingHazards' -and @($instructions | Where-Object {
                $_.OpCode.Name -ceq 'call' -and $_.Operand.DeclaringType.FullName -ceq 'EtgMultiplayer.MovingHazardReplication' -and $_.Operand.Name -ceq 'SampleMovingHazards'
            }).Count -ne 1) { throw 'Missing moving hazard capture dispatch' }
            if ($name -ceq 'SampleMovingHazards' -and @($instructions | Where-Object {
                $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -ceq 'Add' -and
                    $_.Operand.DeclaringType.FullName -ceq 'System.Collections.Generic.List`1<EtgMultiplayer.MovingHazardWire/Record>'
            }).Count -ne 2) { throw 'Missing path/spin record capture' }
            for ($i = 0; $i -lt $instructions.Count; $i++) {
                $instruction = $instructions[$i]
                if ($name -eq 'TickBossActorVisuals' -and -not $inExistingLog -and
                    $instruction.OpCode.Name -eq 'newarr' -and $instruction.Operand.FullName -eq 'System.Object' -and
                    $i + 4 -lt $instructions.Count -and
                    $instructions[$i + 1].OpCode.Name -eq 'stloc.s' -and
                    $instructions[$i + 2].OpCode.Name -eq 'ldloc.s' -and
                    $instructions[$i + 3].OpCode.Name -eq 'ldc.i4.0' -and
                    $instructions[$i + 4].OpCode.Name -eq 'ldstr' -and
                    $instructions[$i + 4].Operand -eq 'BOSS-ACTOR-VISUAL tx id=') {
                    $inExistingLog = $true
                    $logArrays++
                    continue
                }
                $called = $instruction.Operand -as [Mono.Cecil.MethodReference]
                if ($inExistingLog) {
                    if ($instruction.OpCode.Name -eq 'box') { $logBoxes++; continue }
                    if ($instruction.OpCode.Name -in @('unbox','unbox.any','newarr','newobj')) {
                        throw "Unexpected allocation or unbox inside log in $name $instruction"
                    }
                    if ($called -and $called.DeclaringType.FullName -eq 'EtgMultiplayer.EtgMultiplayerPlugin' -and
                        $called.Name -eq 'LogBoth') {
                        $prevCalled = if ($i -gt 0) { $instructions[$i - 1].Operand -as [Mono.Cecil.MethodReference] } else { $null }
                        if (-not $prevCalled -or $prevCalled.DeclaringType.FullName -ne 'System.String' -or $prevCalled.Name -ne 'Concat') {
                            throw "Unexpected LogBoth call shape in $name"
                        }
                        $inExistingLog = $false
                    }
                    continue
                }
                if ($instruction.OpCode.Name -in @('box','unbox','unbox.any')) { throw "Boxed access $name $instruction" }
                if ($called -and ($called.DeclaringType.Namespace -match '^System\.(Reflection|Linq)' -or
                    ($called.DeclaringType.FullName -eq 'UnityEngine.Mesh' -and $called.Name -in @('get_vertices','get_uv','get_colors32','get_triangles')))) {
                    throw "Allocating or reflective read $name $instruction"
                }
                if ($instruction.OpCode.Name -eq 'newarr') { $arrays++ }
                if ($instruction.OpCode.Name -eq 'newobj') {
                    $declType = if ($called) { $called.DeclaringType.Resolve() } else { $null }
                    if ($null -eq $declType -or -not $declType.IsValueType) {
                        if ($name -eq 'TickBossActorVisuals' -and $called -and
                            $called.DeclaringType.FullName -eq 'EtgMultiplayer.EtgMultiplayerPlugin/BossActorVisualState') {
                            $lazyStateNewObjs++
                        } else {
                            throw "Unexpected ref-type newobj in $name $instruction"
                        }
                    }
                }
            }
            if ($inExistingLog) { throw "Unterminated boss log construction in $name" }
            $expectedArrays = if ($name -eq 'ReadLocalPlayerMesh') { 3 } else { 0 }
            $expectedLogBoxes = if ($name -eq 'TickBossActorVisuals') { 3 } else { 0 }
            $expectedLogArrays = if ($name -eq 'TickBossActorVisuals') { 1 } else { 0 }
            $expectedLazyStateNewObjs = if ($name -eq 'TickBossActorVisuals') { 1 } else { 0 }
            if ($arrays -ne $expectedArrays) { throw "Unexpected arrays in $name ($arrays != $expectedArrays)" }
            if ($logBoxes -ne $expectedLogBoxes -or $logArrays -ne $expectedLogArrays) {
                throw "Unexpected log allocations in $name (boxes=$logBoxes/$expectedLogBoxes arrays=$logArrays/$expectedLogArrays)"
            }
            if ($lazyStateNewObjs -ne $expectedLazyStateNewObjs) {
                throw "Unexpected lazy state newobj count in $name ($lazyStateNewObjs != $expectedLazyStateNewObjs)"
            }
            $costs.Add([ordered]@{ method = $name; topologyArrays = $arrays; captureBoxing = 0;
                reflection = 0; linq = 0; meshArrayReads = 0; existingLogBoxes = $logBoxes; existingLogArrays = $logArrays;
                lazyStateNewObjs = $lazyStateNewObjs })
            Write-Output "PASS DLL_CECIL $name capture has no boxing/reflection/LINQ/mesh-array-reads/unexpected-newobj topologyArrays=$arrays existingLogBoxes=$logBoxes existingLogArrays=$logArrays lazyStateNewObjs=$lazyStateNewObjs"
        }
    } finally { $module.Dispose() }
    $members = Join-Path $run.Scratch 'Product.cs'
    & (Join-Path $root 'tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Out $members -Members @{
        'EtgMultiplayerPlayerMeshes.cs' = @('playerMeshIndices','playerMeshVertices','playerMeshUvs','playerMeshColors',
            'PlayerMeshFrame','MaxPlayerMeshVertices','ValidQuadPattern','ReadQuadPattern','ReadLocalPlayerMesh')
    }
    $body = [IO.File]::ReadAllText($members)
    if ($NegativeControl -eq 'reallocate') {
        $body = $body.Replace('frame.vertices == null || frame.vertices.Length != activeVertices', 'activeVertices > 0')
        $expected = 'stable topology reuses all frame arrays'
    } elseif ($NegativeControl -eq 'stale-vertices') {
        $body = $body.Replace('playerMeshVertices.CopyTo(0, frame.vertices, 0, activeVertices);', '')
        $expected = 'native changes copied without accumulating transforms'
    }
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'P237VisualCaptureTests.cs'))
    Add-Type -TypeDefinition ($body + "`n" + $fixture.Replace('using System;', '').Replace('using System.Collections.Generic;', '').Replace('using UnityEngine;', '')) -CompilerOptions '/langversion:5','/nowarn:0649'
    try {
        [EtgMultiplayer.EtgMultiplayerPlugin]::RunP237Capture()
        if ($NegativeControl -ne 'none') { throw 'Mutation unexpectedly passed' }
        $result.status = 'PASS'
        $result.steadyGeometryReads = 4096
        $result.steadyGeometryAllocatedBytes = 0
    } catch {
        if ($NegativeControl -eq 'none' -or !$_.Exception.ToString().Contains($expected)) { throw }
        $result.status = 'DETECTED'
        Write-Output "NEGATIVE_CONTROL_DETECTED $NegativeControl $expected"
    }
} finally {
    $result.product = (Resolve-Path -LiteralPath $Product).Path
    $result.cecil = $costs.ToArray()
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
    Remove-OfflineFixtureScratch $run
}
