#requires -Version 7.0
# -LegacySide A/B: frozen C384 host/client. C: one candidate host, a candidate client and a frozen client, in one batch.
param([string]$SourceRevision, [string]$GameDirectory = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Enter the Gungeon",
    [ValidateSet('A','B','C')][string]$LegacySide)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$root = Split-Path $PSScriptRoot -Parent
$run = New-OfflineFixture '' 'etgm-transmogrify-endpoints-'
$managed = Join-Path $GameDirectory 'EtG_Data/Managed'
$core = Join-Path $GameDirectory 'BepInEx/core'
function Build-Endpoint([string]$revision, [string]$label) {
    $dir = (New-Item -ItemType Directory -Path (Join-Path $run.Scratch $label)).FullName
    $src = Join-Path $root 'src'
    if ($revision) {
        # Only the mod's C# source; game assemblies are read in place and never rewritten.
        $zip = Join-Path $dir 'frozen.zip'
        & git -C $root archive --format=zip "--output=$zip" $revision -- src
        if ($LASTEXITCODE) { throw "Cannot read source revision $revision" }
        Expand-Archive -LiteralPath $zip -DestinationPath $dir
        $src = Join-Path $dir 'src'
    }
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $dir 'Endpoints.exe'
    $sources = (Get-ChildItem -LiteralPath $src -Filter '*.cs' -File).FullName
    $arguments = @('/nologo','/langversion:5','/codepage:65001','/optimize+','/target:exe','/main:PoofEndpoints',"/out:$exe",
        "/r:$core/BepInEx.dll", "/r:$core/0Harmony.dll") + @(
        'Assembly-CSharp','Assembly-CSharp-firstpass','PlayMaker','UnityEngine','UnityEngine.CoreModule',
        'UnityEngine.ImageConversionModule','UnityEngine.PhysicsModule','UnityEngine.Physics2DModule','UnityEngine.AnimationModule',
        'UnityEngine.IMGUIModule','UnityEngine.ParticleSystemModule','UnityEngine.TextRenderingModule','UnityEngine.JSONSerializeModule' |
        ForEach-Object { "/r:$managed/$_.dll" }) + $sources + (Join-Path $PSScriptRoot 'TransmogrifyEndpoints.cs')
    if (Test-Path -LiteralPath (Join-Path $src 'EtgMultiplayerCompatVisualAssets.cs')) { $arguments += '/define:HAS_VISUAL_REGISTRY' }
    $rsp = Join-Path $dir 'sources.rsp'
    [IO.File]::WriteAllLines($rsp, [string[]]($arguments | ForEach-Object { '"' + $_ + '"' }))
    $build = Invoke-OfflineFixtureProcess $run $csc @("@$rsp") "csharp5-$label"
    if ($build.ExitCode) { throw $build.Text }

    # Rebind just the listed Unity/game calls to CLR sinks. Transport is the normal ITransport seam.
    # Keep the complete plugin (including swap, tombstones, silent retirement and its actual view).
    Add-Type -Path (Join-Path $core 'Mono.Cecil.dll')
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule($exe)
    $offline = Join-Path $dir 'OfflineEndpoints.exe'
    try {
        $sinks = @{}
        foreach ($stub in $module.GetType('PoofGameApi').Methods) {
            $tag = $stub.CustomAttributes | Where-Object { $_.AttributeType.Name -eq 'GameCallAttribute' }
            if ($tag) { $sinks[$tag.ConstructorArguments[0].Value] = $stub }
        }
        $plugin = $module.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        $types = @($plugin) + @($plugin.NestedTypes | Where-Object Name -eq 'ClientTransmogrifyView')
        $registry = $module.GetType('EtgMultiplayer.CompatVisualAssetRegistry')
        if ($registry) { $types += $registry }
        foreach ($method in $types.Methods) {
            if (!$method.HasBody) { continue }
            foreach ($op in $method.Body.Instructions) {
                if ($op.OpCode.Name -notin @('call','callvirt')) { continue }
                $stub = $sinks[$op.Operand.FullName]
                if ($stub) { $op.OpCode = [Mono.Cecil.Cil.OpCodes]::Call; $op.Operand = $stub }
            }
        }
        $module.Write($offline)
    } finally { $module.Dispose() }
    return $offline
}
try {
    $candidate = Build-Endpoint $SourceRevision 'candidate'
    $legacy = if ($LegacySide) { Build-Endpoint '08009e100010e1d33c5bf3371703a20cfd0a8dab' 'frozen-C384' }
    $failed = $false
    # Each client writes its own product Hello before the host reads it. A client then consumes
    # the resulting assignment and world datagrams, never sharing CLR static state with the host.
    $phases = if ($LegacySide -eq 'C') { 'hello-B','hello-C','A','B','C' } else { 'hello-B','A','B' }
    foreach ($phase in $phases) {
        $side = $phase[-1].ToString()
        $isLegacy = $side -eq $LegacySide
        $offline = if ($isLegacy) { $legacy } else { $candidate }
        $source = if ($isLegacy) { '08009e10' } elseif ($SourceRevision) { $SourceRevision } else { 'working-tree' }
        Write-Host "phase=$phase product=$source"
        $mode = if ($LegacySide) { "legacy-$LegacySide" } else { 'same' }
        $result = Invoke-OfflineFixtureProcess $run $offline @($managed, $core, $phase, $run.Scratch, $mode) $phase
        $result.Text.TrimEnd()
        if ($result.ExitCode -gt 1 -or $result.Text -notmatch "ENDPOINT $phase complete") { throw "Incomplete endpoint $phase" }
        if ($result.ExitCode) { $failed = $true }
    }
    if ($failed) { exit 1 }
} finally { Remove-OfflineFixtureScratch $run }
