param([string]$SourceDirectory = '', [string]$Label = 'candidate')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
$run = Join-Path $project ('local\owned-regression-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $run) { throw 'Evidence exists' }
$inputs = New-Item -ItemType Directory -Path (Join-Path $run 'inputs')
foreach ($name in @('EtgMultiplayerCompanions.cs','EtgMultiplayerCompanionsWire.cs','EtgMultiplayerPlayerPresentation.cs')) {
    Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $inputs.FullName
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'OwnedPresentationTests.cs') -Destination $inputs.FullName
Copy-Item -LiteralPath $PSCommandPath -Destination $inputs.FullName
$members = @{
    'EtgMultiplayerPlayerPresentation.cs' = @('ReleasePresentation')
    'EtgMultiplayerCompanions.cs' = @(
        'LocalCompanion','CompanionProxy','MsgCompanionState','MsgCompanionEnds',
        'CompanionKindActor','CompanionKindOrbital','?CompanionKindOrbitalUpgrade',
        'CompanionIdentityCapacity','CompanionPhaseBlend','CompanionOrbitQuantum',
        'CompanionDefinitionResendSeconds',
        'HandleCompanionState','HandleCompanionEnds','RelayCompanionPacket','ApplyCompanionRecord',
        'TryResolveCompanionPrefab','ReadAscii','CompanionFrameDrift',
        'AdvanceCompanionFrame','DriveCompanionOrbital',
        'BuildCompanionProxy','TickCompanionProxies',
        'CompanionIdentityGraceSeconds','CompanionProxyGraceSeconds',
        'MarkLocalCompanion','PrepareCompanionDefinition',
        'RefreshLocalCompanions',
        'SendCompanionState','SendCompanionEnds',
        '?CompanionCursor','?companionCursors','?TryAcceptCompanionPacket','?IsCompanionOrbital',
        '?AllocateCompanionKey','?CompanionOrbitalKind','?companionOrbitalInstanceField',
        '?companionOrbitalUpgradeField','?CompanionCursorCurrent'
    )
}
& (Join-Path $project 'tools\extract_product_members.ps1') -Source $inputs.FullName `
    -Out (Join-Path $inputs.FullName 'Product.cs') -Members $members -Usings @('System.Collections')
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'OwnedPresentationTests.exe'
$sources = @('Product.cs','EtgMultiplayerCompanionsWire.cs','OwnedPresentationTests.cs') |
    ForEach-Object { Join-Path $inputs.FullName $_ }
$framework = Split-Path -Parent $compiler
$args = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',"-out:$exe",
    "-r:$framework\System.dll","-r:$framework\System.Core.dll") + $sources
$output = @(& $compiler @args 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
[IO.File]::WriteAllLines((Join-Path $run 'compile.log'), [string[]]$output)
$testExit = $null
if ($compileExit -eq 0) {
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $run 'run.log'), [string[]]$output)
}
$hashes = @(Get-ChildItem -LiteralPath $run -File -Recurse | ForEach-Object {
    @{path=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
})
@{compileExit=$compileExit;testExit=$testExit;source=$SourceDirectory;
    command=@($compiler)+$args; hashes=$hashes; nativeUnityExecution=$false;
    boundaries='Native containers, network sends, prefab construction and anchors are explicit stand-ins. Product receive, registry, resolver, sender, animation and motion methods are unmodified.'} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
$output | Write-Output
Write-Output "OWNED_OUTPUT $run"
if ($compileExit -ne 0 -or $testExit -ne 0) { throw 'Owned presentation regression failed; evidence retained' }
