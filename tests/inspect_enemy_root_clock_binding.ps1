#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$GameDirectory = 'C:\Program Files (x86)\Steam\steamapps\common\Enter the Gungeon'
)
$ErrorActionPreference = 'Stop'
$run = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $run)) { throw 'FRESH_ABSOLUTE_OUTPUT_REQUIRED' }
$null = New-Item -ItemType Directory -Path $run
Add-Type -Path (Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll'))
try {
    function Instructions([string]$TypeName, [string]$MethodName) {
        $type = @($assembly.MainModule.Types | Where-Object FullName -eq $TypeName)
        $method = @($type.Methods | Where-Object Name -eq $MethodName)
        if ($method.Count -ne 1) { throw "NATIVE_METHOD_NOT_UNIQUE: $TypeName.$MethodName" }
        return @($method[0].Body.Instructions | ForEach-Object { $_.ToString() })
    }
    $awake = Instructions 'AIAnimator' 'Awake'
    $setter = Instructions 'BraveBehaviour' 'set_aiActor'
    $getter = Instructions 'BraveBehaviour' 'get_aiActor'
    $cache = Instructions 'BraveBehaviour' 'GetCache'
    $delta = Instructions 'tk2dSpriteAnimator' 'GetDeltaTime'
    $local = Instructions 'AIActor' 'get_LocalDeltaTime'
    $checks = [ordered]@{
        awakeBindsSpecifiedActor = ($awake -match 'ldfld AIActor AIAnimator::SpecifyAiActor').Count -gt 0 -and
            ($awake -match 'call System.Void BraveBehaviour::set_aiActor\(AIActor\)').Count -gt 0
        setterWritesSharedActorCache = ($setter -match 'call BraveCache BraveBehaviour::GetCache\(\)').Count -gt 0 -and
            ($setter -match 'stfld AIActor BraveCache::aiActor').Count -gt 0 -and
            ($setter -match 'stfld System.Boolean BraveCache::hasAiActor').Count -gt 0
        getterReadsSharedActorCache = ($getter -match 'call BraveCache BraveBehaviour::GetCache\(\)').Count -gt 0 -and
            ($getter -match 'ldfld AIActor BraveCache::aiActor').Count -gt 0
        cacheSharedAcrossSameObject = ($cache -match 'GetComponents<BraveBehaviour>').Count -gt 0 -and
            ($cache -match 'stfld BraveCache BraveBehaviour::m_cachedCache').Count -ge 2
        animatorConsumesActorLocalDelta = ($delta -match 'callvirt System.Single AIActor::get_LocalDeltaTime\(\)').Count -gt 0
        actorLocalDeltaIncludesPhantom = ($local -match 'ldfld System.Single AIActor::LocalTimeScale').Count -gt 0 -and
            ($local -match 'ldfld System.Single BlackPhantomProperties::LocalTimeScaleMultiplier').Count -gt 0
    }
    $failures = @($checks.GetEnumerator() | Where-Object { -not $_.Value }).Count
    [ordered]@{ nativeExecution=$false; evidence='read-only installed Assembly-CSharp IL; no Unity Awake execution';
        checks=$checks; failures=$failures; instructions=@{awake=$awake;setter=$setter;getter=$getter;cache=$cache;delta=$delta;local=$local} } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
    Write-Output "NATIVE_ROOT_CLOCK_BINDING checks=$($checks.Count) failures=$failures nativeExecution=false"
    if ($failures) { throw 'NATIVE_BINDING_INSPECTION_FAILED' }
} finally { $assembly.Dispose() }
