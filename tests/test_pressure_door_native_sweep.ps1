param(
    [ValidateSet('None','IncludeHitStep','DropContact','InverseContact','InverseMovement','DropNormal',
        'DropTargetMask','DropNormalModifier','DropAxis','DropTime','CopyDropBody','CopyDropInverse','ToggleInverse',
        'OriginDropCopy','OriginDropCleanup','OriginInferInverse','OriginDropFrame')]
    [string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$protocolSource = Join-Path $project 'src\EtgMultiplayerProtocol.cs'
$revision = [regex]::Match([IO.File]::ReadAllText($protocolSource), 'public const byte Revision = (\d+);')
if (-not $revision.Success -or -not ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PressureDoorStateTests.cs')).Contains('private const byte ProtocolRevision = ' + $revision.Groups[1].Value + ';'))) {
    throw 'Pressure-door sweep fixture revision differs from current product'
}
$out = Join-Path $project ('build\pressure-native-sweep-' + $Mutation + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$paths = @('src\EtgMultiplayerPressureDoorBindings.cs','src\EtgMultiplayerPressureDoorWire.cs',
    'src\EtgMultiplayerPressureDoorState.cs','src\EtgMultiplayerPressureDoorContact.cs',
    'src\EtgMultiplayerPressureCollisionOrigin.cs',
    'tests\PressureDoorBindingTests.cs','tests\PressureDoorStateTests.cs','tests\PressureDoorContactTests.cs',
    'tests\PressureDoorNativeSweepSupport.cs','tests\PressureDoorNativeSweepTests.cs',
    'decompiled\PixelCollider.cs','decompiled\PhysicsEngine.cs','decompiled\CollisionData.cs',
    'decompiled\IntVector2.cs','decompiled\CastResult.cs','decompiled\LinearCastResult.cs') |
    ForEach-Object { Join-Path $project $_ }
$localInputs = @($paths) + @($PSCommandPath, $protocolSource)
$inputPaths = $localInputs + @((Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll'))
$inputs = @($inputPaths | ForEach-Object { [pscustomobject]@{ path=$_; sha256=(Get-FileHash -LiteralPath $_).Hash } })
$inputs | ConvertTo-Json | Set-Content (Join-Path $out 'inputs.json') -Encoding utf8
foreach ($path in $localInputs) {
    $relative = [IO.Path]::GetRelativePath($project, $path)
    $target = [IO.Path]::GetFullPath((Join-Path $out ('snapshot/' + $relative)))
    if (-not $target.StartsWith($out + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'SWEEP_SNAPSHOT_PATH_OUTSIDE_OUTPUT'
    }
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $path -Destination $target
    if ((Get-FileHash -LiteralPath $target).Hash -ne ($inputs | Where-Object path -EQ $path).sha256) {
        throw "SWEEP_SNAPSHOT_HASH_MISMATCH: $path"
    }
}

# Exact body extraction, including signature, from pinned decompilation inputs.
# These selected methods have no brace-bearing string literals. No body is rewritten
# in the baseline. Primitive math/storage, pool allocation and scheduling are substitutes.
function Extract([string]$file, [string]$signature) {
    $text = [IO.File]::ReadAllText((Join-Path $project "decompiled\$file"))
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "Native signature is not unique: $signature"
    }
    $open = $text.IndexOf('{', $start)
    $depth = 0
    for ($i=$open; $i -lt $text.Length; $i++) {
        if ($text[$i] -eq '{') { $depth++ }
        if ($text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $i - $start + 1) }
        }
    }
    throw "Native body is unterminated: $signature"
}
$pixel = @(
    Extract 'PixelCollider.cs' 'public struct StepData'
    Extract 'PixelCollider.cs' 'public bool LinearCast(PixelCollider otherCollider, IntVector2 pixelsToMove, out LinearCastResult result)'
    Extract 'PixelCollider.cs' 'public bool LinearCast(PixelCollider otherCollider, IntVector2 pixelsToMove, List<StepData> stepList, out LinearCastResult result, bool traverseSlopes = false, float currentSlope = 0f)'
    Extract 'PixelCollider.cs' 'private static float FromCollisionPixel(int value)'
    Extract 'PixelCollider.cs' 'private static Vector2 FromCollisionVector(IntVector2 value)'
) -join "`n"
$collision = @(
    Extract 'CollisionData.cs' 'public void SetAll(LinearCastResult res)'
    Extract 'CollisionData.cs' 'public void SetAll(CollisionData data)'
    Extract 'CollisionData.cs' 'public CollisionData GetInverse()'
    Extract 'CollisionData.cs' 'public static void Cleanup(CollisionData collisionData)'
) -join "`n"
$movement = Extract 'PhysicsEngine.cs' 'public static void PixelMovementGenerator(IntVector2 pixelsToMove, List<PixelCollider.StepData> steps)'
$aabb = Extract 'IntVector2.cs' 'public static bool AABBOverlap(IntVector2 posA, IntVector2 dimensionsA, IntVector2 posB, IntVector2 dimensionsB)'
$raw = "using System;`nusing System.Collections.Generic;`nusing Dungeonator;`nusing UnityEngine;`n" +
    "public partial class PixelCollider {`n$pixel`n}`n" +
    "public partial class CollisionData {`n$collision`n}`n" +
    "public static class PhysicsEngine {`n$movement`n}`n" +
    "namespace Dungeonator { public partial struct IntVector2 {`n$aabb`n} }`n"
$raw | Set-Content (Join-Path $out 'native-extracted-baseline.cs') -Encoding utf8
$originPath = Join-Path $project 'src\EtgMultiplayerPressureCollisionOrigin.cs'
$origin = [IO.File]::ReadAllText($originPath)
$expected = ''; $from = ''; $to = ''
$adjacent = 'FAIL: adjacent inverse hit preserves last-step evidence despite zero raw movement'
switch ($Mutation) {
    'IncludeHitStep' { $from='result.NewPixelsToMove = zero;'; $to='result.NewPixelsToMove = zero + deltaPos;'; $expected=$adjacent }
    'DropContact' { $from='Contact = res.Contact;'; $to='Contact = new Vector2();'; $expected=$adjacent }
    'InverseContact' { $from='collisionData.Contact = Contact;'; $to='collisionData.Contact = -Contact;'; $expected=$adjacent }
    'InverseMovement' { $from='new IntVector2(-NewPixelsToMove.x, -NewPixelsToMove.y)'; $to='NewPixelsToMove'; $expected='FAIL: nonzero inverse movement still excludes the final native hit step' }
    'DropNormal' { $from='Normal = res.Normal;'; $to='Normal = new Vector2();'; $expected=$adjacent }
    'DropTargetMask' { $from='&& otherCollider[pos] &&'; $to='&& true &&'; $expected='FAIL: native sparse mask skips AABB-only contact and reports actual hit pixel' }
    'DropNormalModifier' { $from='result.Normal = otherCollider.NormalModifier(result.Normal);'; $to='result.Normal = result.Normal;'; $expected='FAIL: NormalModifier prevents treating negated normal as actual final movement' }
    'DropAxis' { $from='result.CollidedX = deltaPos.x != 0;'; $to='result.CollidedX = false;'; $expected=$adjacent }
    'DropTime' { $from='TimeUsed = res.TimeUsed;'; $to='TimeUsed = 0;'; $expected=$adjacent }
    'CopyDropBody' { $from='MyRigidbody = data.MyRigidbody;'; $to='MyRigidbody = null;'; $expected='FAIL: native collision copy survives source pool cleanup' }
    'CopyDropInverse' { $from='IsInverse = data.IsInverse;'; $to='IsInverse = false;'; $expected='FAIL: native copy preserves inverse hit evidence without reinterpreting it' }
    'ToggleInverse' { $from='collisionData.IsInverse = true;'; $to='collisionData.IsInverse = !IsInverse;'; $expected='FAIL: GetInverse sets a flag rather than toggling orientation parity' }
    'OriginDropCopy' { $from='__state = plugin.FindPressureOrigin(__0);'; $to='__state = null;'; $expected='FAIL: self-copy preserves source before destination invalidation' }
    'OriginDropCleanup' { $from='try { plugin.pressureCollisionOrigins.Remove(__0); }'; $to='try { }'; $expected='FAIL: pool cleanup invalidates tracked object' }
    'OriginInferInverse' { $from='origin != null && origin.mover == playerPixels;'; $to='origin != null && collision.IsInverse;'; $expected='FAIL: inverse flag cannot turn a plate mover into a player mover' }
    'OriginDropFrame' { $from='origin.frame != Time.frameCount || origin.generation'; $to='false || origin.generation'; $expected='FAIL: origin cannot cross frame boundary' }
}
if ($Mutation -ne 'None') {
    # IncludeHitStep only changes the hit branch (the final miss assignment has no deltaPos scope).
    $mutationSource = if ($Mutation.StartsWith('Origin')) { $origin } else { $raw }
    $pos = $mutationSource.IndexOf($from, [StringComparison]::Ordinal)
    if ($pos -lt 0) { throw "Mutation target missing: $Mutation" }
    if ($Mutation -ne 'IncludeHitStep' -and $mutationSource.IndexOf($from, $pos+1, [StringComparison]::Ordinal) -ge 0) {
        throw "Mutation target ambiguous: $Mutation"
    }
    $mutationSource = $mutationSource.Remove($pos, $from.Length).Insert($pos, $to)
    if ($Mutation.StartsWith('Origin')) { $origin = $mutationSource } else { $raw = $mutationSource }
}
$originGenerated = Join-Path $out 'PressureCollisionOrigin.cs'
$origin | Set-Content $originGenerated -Encoding utf8
$generated = Join-Path $out 'native-extracted.cs'
$raw | Set-Content $generated -Encoding utf8
$cast = Join-Path $out 'CastResult.cs'
$linear = Join-Path $out 'LinearCastResult.cs'
Copy-Item (Join-Path $project 'decompiled\CastResult.cs') $cast
('using Dungeonator;' + "`n" + [IO.File]::ReadAllText((Join-Path $project 'decompiled\LinearCastResult.cs'))) |
    Set-Content $linear -Encoding utf8
$sources = @($paths | Where-Object { $_ -notlike '*\decompiled\*' -and $_ -ne $originPath }) +
    @($generated, $cast, $linear, $originGenerated)
$exe = Join-Path $out 'PressureDoorNativeSweepTests.exe'
$compilerArguments = @('-nologo', '-utf8output', '-langversion:5',
    '-define:PRESSURE_STATE_TESTS,PRESSURE_SWEEP_TESTS', "-out:$exe") + $sources
$compile = (& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @compilerArguments 2>&1 | Out-String)
$compile | Set-Content (Join-Path $out 'compile.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw "Native sweep fixture compilation failed: $out`n$compile" }
$log = (& $exe 2>&1 | Out-String)
$code = $LASTEXITCODE
$log | Set-Content (Join-Path $out 'test.log') -Encoding utf8
foreach ($entry in $inputs) {
    if ((Get-FileHash -LiteralPath $entry.path).Hash -ne $entry.sha256) { throw "Input changed: $($entry.path)" }
}
$passed = if ($Mutation -eq 'None') { $code -eq 0 -and $log.Contains('NATIVE-SWEEP checks=') -and $log.Contains('failures=0') }
    else { $code -ne 0 -and $log.Contains($expected) }
[pscustomobject]@{ mutation=$Mutation; exitCode=$code; expectedFailure=$expected; passed=$passed;
    inputsUnchanged=$true; nativeUnityExecution=$false; extractedNativeMethods=$true; engineScheduling=$false } |
    ConvertTo-Json | Set-Content (Join-Path $out 'result.json') -Encoding utf8
if (-not $passed) { throw "Unexpected native sweep result: $out`n$log" }
Write-Host "PASS native-sweep mutation=$Mutation $out"
if ($Mutation -eq 'None') { Write-Host $log }
