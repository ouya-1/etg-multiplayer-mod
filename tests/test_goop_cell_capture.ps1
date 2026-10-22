param([switch]$ExpectCurrentFailure)
# #254 per-cell goop capture suite: wire kinds 11-14, the four native capture hooks and their
# suppression matrix, the Eternal/journal invariant, the receiver's replay entries and the
# definition-free force-clear apply path.
#
# The product members under test are extracted verbatim from src/EtgMultiplayerGoop.cs by
# tools/extract_product_members.ps1, and src/EtgMultiplayerGoopWire.cs is compiled directly, so the
# suite validates the shipping bytes rather than a copied validator.  The native entries are
# stand-ins that invoke the product prefix/postfix pair exactly as the Harmony patches do.
#
# This file was delivered un-run: the offline csc invocation is expected to be executed by the
# compile slot (tests are not built or executed by the implementer).
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = Join-Path $project ('build/lane-254-a1/offline/goop-cell-capture-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Force $out | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "COMPILER_BINDING: not found: $csc" }
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$source = Join-Path $project 'src'
$wire = Join-Path $source 'EtgMultiplayerGoopWire.cs'
$fixture = Join-Path $PSScriptRoot 'GoopCellCaptureTests.cs'
$members = Join-Path $out 'ProductMembers.cs'
$exe = Join-Path $out 'GoopCellCaptureTests.exe'
$framework = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
# The static assertions read these product sources at run time: argv[0] Goop.cs (retry span) and
# argv[1] the native adapter (the four-class done contract).
$productSource = Join-Path $source 'EtgMultiplayerGoop.cs'
$adapterSource = Join-Path $source 'EtgMultiplayerGoopNativeAdapter.cs'

& $extractor -Source $source -Out $members -Usings @('System.Reflection') -Members @{
    'EtgMultiplayerGoop.cs' = @(
        'GoopPublishAllowed', 'GoopRecord', 'GoopAppend', 'GoopRecordCell',
        'GoopCellAuthorityHost', 'GoopCellCaptureGate',
        'GoopPrimitivePrefix', 'GoopPrimitiveExit', 'GoopTransformPrefix', 'GoopTransformExit',
        'GoopCirclePostfix', 'GoopRingPostfix', 'GoopLinePostfix', 'GoopRectPostfix',
        'GoopRemoveCirclePostfix', 'GoopTransformPostfix', 'GoopTransformLinePostfix', 'GoopTransformKind',
        'GoopAddPointsPrefix', 'GoopAddPointsPostfix', 'GoopAddPositionPrefix', 'GoopAddPositionPostfix',
        'GoopRemovePositionPrefix', 'GoopRemovePositionPostfix',
        'GoopForceClearPrefix', 'GoopForceClearPostfix', 'GoopIgniteCellPrefix', 'GoopIgniteCellPostfix',
        'ApplyGoopOp', 'IsGoopOpApplied', 'MarkGoopOpApplied', 'GoopAgeReplayedOp')
}
$arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/optimize+', '/target:exe',
    "/out:$exe",
    "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
    $wire, $members, $fixture)
& $csc $arguments
if ($LASTEXITCODE -ne 0) { throw "COMPILATION_FAILED: exit=$LASTEXITCODE" }
$runLines = @(& $exe $productSource $adapterSource 2>&1)
$runExit = $LASTEXITCODE
$runLines | ForEach-Object { [Console]::WriteLine($_) }
$result = [ordered]@{
    status = if (($runExit -eq 0) -ne [bool]$ExpectCurrentFailure) { 'PASS' } else { 'FAIL' }
    nativeUnityExecution = $false
    productMembersExtracted = $true
    expectCurrentFailure = [bool]$ExpectCurrentFailure
    compileExit = 0
    runExit = $runExit
    source = @(
        @{ path = $wire; sha256 = (Get-FileHash -Algorithm SHA256 $wire).Hash },
        @{ path = $productSource; sha256 = (Get-FileHash -Algorithm SHA256 $productSource).Hash },
        @{ path = $adapterSource; sha256 = (Get-FileHash -Algorithm SHA256 $adapterSource).Hash },
        @{ path = $fixture; sha256 = (Get-FileHash -Algorithm SHA256 $fixture).Hash },
        @{ path = $members; sha256 = (Get-FileHash -Algorithm SHA256 $members).Hash },
        @{ path = $PSCommandPath; sha256 = (Get-FileHash -Algorithm SHA256 $PSCommandPath).Hash },
        @{ path = $extractor; sha256 = (Get-FileHash -Algorithm SHA256 $extractor).Hash },
        @{ path = $csc; sha256 = (Get-FileHash -Algorithm SHA256 $csc).Hash })
    checks = @($runLines | Where-Object { $_ -match '^FAIL ' }).Count
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_CELL_CAPTURE_RESULT $out status=$($result.status) exit=$runExit"
if ($result.status -ne 'PASS') { exit 1 }
exit 0
