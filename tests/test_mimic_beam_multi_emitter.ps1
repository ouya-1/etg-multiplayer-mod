param(
    [ValidateSet('Runtime', 'RealApi', 'Product')][string]$Mode = 'Runtime',
    [string]$SourceDirectory = '',
    [string]$GameRoot = '',
    [string]$Out = (Join-Path $env:TEMP ('etgm-multibeam-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')))
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
$run = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($run) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')) {
    throw 'Output must be a new direct TEMP child.'
}
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$ancestor = Get-Item -LiteralPath ([IO.Path]::GetDirectoryName($run))
while ($ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
if ($Mode -ne 'Runtime' -and -not $GameRoot) { throw 'RealApi/Product require the real game root.' }
$null = New-Item -ItemType Directory -Path $run
$owner = (Get-Acl -LiteralPath $run).Owner
Write-Output "MIMIC-MULTIBEAM mode=$Mode source=$SourceDirectory output=$run nativeUnityExecution=False"

$common = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerEnemyLaserWire.cs',
    'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerMimicBeamWire.cs', 'EtgMultiplayerMimicBeam.cs')
$sources = @($common | ForEach-Object { Join-Path $SourceDirectory $_ })
$options = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5')
$output = Join-Path $run 'tests.exe'

if ($Mode -eq 'Runtime') {
    $legacy = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MimicBeamRuntimeTests.cs'))
    $legacy = $legacy.Replace("`r`n", "`n")
    $stubs = $legacy.Substring(0, $legacy.IndexOf('namespace EtgMultiplayer', [StringComparison]::Ordinal))
    $stubs = $stubs.Replace('Dictionary<Type, Component> components = new Dictionary<Type, Component>()',
        'List<Component> components = new List<Component>()')
    $stubs = $stubs.Replace('components[typeof(T)] = value;', 'components.Add(value);')
    $stubs = $stubs.Replace('components.Values', 'components')
    $stubs = $stubs.Replace('public T GetComponentInChildren<T>()',
        "public T[] GetComponents<T>() where T : class { return gameObject.GetComponents<T>(); }`n        public T GetComponentInChildren<T>()")
    $stubs = $stubs.Replace("        public T GetComponent<T>() where T : class`n        {",
        "        public T[] GetComponents<T>() where T : class { var result = new List<T>(); foreach (Component component in components) if (component is T) result.Add(component as T); return result.ToArray(); }`n        public T GetComponent<T>() where T : class`n        {")
    $stubs = $stubs.Replace('public class BasicBeamController : BeamController { }',
        'public class BasicBeamController : BeamController { public enum BeamState { Firing, Dissipating } public BeamState State; public bool HitsPlayers; }')
    $stubPath = Join-Path $run 'EngineStubs.cs'
    [IO.File]::WriteAllText($stubPath, $stubs)
    $wireTests = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MimicBeamWireTests.cs'))
    $wireTests = $wireTests.Replace('changed[81] = 1;', 'changed[94] = 1;')
    $wirePath = Join-Path $run 'WireTests.cs'
    [IO.File]::WriteAllText($wirePath, $wireTests)
    $sources += @($stubPath, $wirePath, (Join-Path $PSScriptRoot 'MimicBeamMultiEmitterTests.cs'))
    $options += '-main:MimicBeamMultiEmitterTests'
} else {
    $managed = Join-Path $GameRoot 'EtG_Data/Managed'
    $references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
        'Assembly-CSharp-firstpass.dll', 'PlayMaker.dll', 'UnityEngine.dll',
        'UnityEngine.CoreModule.dll', 'UnityEngine.ImageConversionModule.dll',
        'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll',
        'UnityEngine.IMGUIModule.dll', 'UnityEngine.ParticleSystemModule.dll',
        'UnityEngine.TextRenderingModule.dll', 'UnityEngine.JSONSerializeModule.dll') |
        ForEach-Object { '-r:' + (Join-Path $managed $_) }
    $references += '-r:' + (Join-Path $GameRoot 'BepInEx/core/BepInEx.dll')
    $references += '-r:' + (Join-Path $GameRoot 'BepInEx/core/0Harmony.dll')
    $options += @('-nostdlib+', '-target:library', '-optimize+') + $references
    $output = Join-Path $run 'candidate.dll'
    if ($Mode -eq 'Product') {
        $sources = @(Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs' -File |
            Sort-Object Name | ForEach-Object { $_.FullName })
    } else {
        $sources += Join-Path $PSScriptRoot 'MimicBeamRealApi.cs'
    }
}

$response = Join-Path $run 'compile.rsp'
$arguments = $options + @('-out:' + $output) + $sources
[IO.File]::WriteAllLines($response, @($arguments | ForEach-Object { '"' + $_ + '"' }),
    [Text.UTF8Encoding]::new($true))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compilerArguments = @()
if ($Mode -ne 'Runtime') { $compilerArguments += '-noconfig' }
$compilerArguments += '@' + $response
$compilerOutput = @(& $compiler @compilerArguments 2>&1 | ForEach-Object { "$_" })
$compilerExit = $LASTEXITCODE
$compilerOutput | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8
$compilerOutput | Write-Output
$runtimeExit = $null
if ($compilerExit -eq 0 -and $Mode -eq 'Runtime') {
    $runtimeOutput = @(& $output 2>&1 | ForEach-Object { "$_" })
    $runtimeExit = $LASTEXITCODE
    $runtimeOutput | Set-Content -LiteralPath (Join-Path $run 'runtime.log') -Encoding utf8
    $runtimeOutput | Write-Output
}
[ordered]@{ mode = $Mode; source = $SourceDirectory; compilerExit = $compilerExit;
    runtimeExit = $runtimeExit; nativeUnityExecution = $false; output = $run;
    owner = $owner; retained = 'Compiler inputs, output and logs retained for independent review; no cleanup attempted.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
if ($compilerExit -ne 0 -or ($null -ne $runtimeExit -and $runtimeExit -ne 0)) { exit 1 }
exit 0
