[CmdletBinding()]
param()

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 is required." }
$ledger = $PSScriptRoot
$project = Split-Path -Parent (Split-Path -Parent $ledger)
$game = Split-Path -Parent $project
$run = Join-Path $ledger ("distribution-build-v47-" + (Get-Date -Format "yyyyMMdd-HHmmss-fff"))
$buildRoot = Join-Path $ledger "build-checkpoint-world-reload-20261011-1740"
$auditDll = Join-Path $buildRoot "EtgMultiplayerMod.dll"
$installed = Join-Path $game "BepInEx/plugins/EtgMultiplayerMod.dll"
$expectedAudit = "E56190E175BC519061DBAAE92A676588A78CFA72910E562F26785E15AD42E457"
$expectedInstalled = "81A1BE9696B2F753C5502740C63E205771ACFC5B766BB6FC8C466A0B922AB4B5"
$validationPath = Join-Path $ledger "checkpoint-validation-v47-20261011-204324-675944/result.json"
$priorAssetsPath = Join-Path $project "build/protocol115-build-20261008-182844-864/compile-inputs-before.json"
$checks = [Collections.Generic.List[object]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)

function Require([bool]$Condition, [string]$Name) {
    $checks.Add([ordered]@{name=$Name; passed=$Condition})
    if (-not $Condition) { throw $Name }
}
function File-Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Descriptor([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    [ordered]@{path=$item.FullName; size=$item.Length; sha256=(File-Hash $item.FullName)}
}
function Write-NewText([string]$Path, [string]$Text) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try {
        $bytes = $utf8.GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}
function Write-NewJson([string]$Path, $Value) {
    Write-NewText $Path (($Value | ConvertTo-Json -Depth 25) + "`n")
}
function Verify-Descriptor($Row) {
    Require (Test-Path -LiteralPath $Row.path -PathType Leaf) ("Input exists: " + $Row.path)
    Require ((Get-Item -LiteralPath $Row.path).Length -eq $Row.size -and
        (File-Hash $Row.path) -eq $Row.sha256) ("Input identity: " + $Row.path)
}
function Same-Set([object[]]$Expected, [object[]]$Actual, [string]$Name) {
    Require ($Expected.Count -eq $Actual.Count) ($Name + " count")
    Require (@($Actual | Sort-Object -Unique).Count -eq $Actual.Count) ($Name + " unique")
    Require (@(Compare-Object @($Expected | Sort-Object) @($Actual | Sort-Object)).Count -eq 0) $Name
}
function Stream-Hash([IO.Stream]$Stream) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    try { [Convert]::ToHexString($algorithm.ComputeHash($Stream)) }
    finally { $algorithm.Dispose() }
}
function Read-Module([string]$Path) {
    $parameters = [Mono.Cecil.ReaderParameters]::new()
    $parameters.AssemblyResolver = $resolver
    [Mono.Cecil.ModuleDefinition]::ReadModule($Path, $parameters)
}
function Code-Identity($Module) {
    # Only resources and build-specific MVID/timestamp are normalized. Cecil
    # serializes the complete remaining metadata, method bodies and data fields.
    $Module.Resources.Clear()
    $Module.Mvid = [guid]::Empty
    $writer = [Mono.Cecil.WriterParameters]::new()
    $writer.Timestamp = [uint32]0
    $stream = [IO.MemoryStream]::new()
    try {
        $Module.Write($stream, $writer)
        $stream.Position = 0
        [ordered]@{sha256=(Stream-Hash $stream); size=$stream.Length}
    } finally { $stream.Dispose() }
}

Require (-not (Test-Path -LiteralPath $run)) "Fresh distribution evidence directory"
$null = New-Item -ItemType Directory -Path $run
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $run "runner.ps1")
Write-NewJson (Join-Path $run "authorization.json") ([ordered]@{
    time=(Get-Date).ToString("o"); userMessage="m00006"; checkpoint="V47"
    scope="Prepare matching V47 distribution and formal plugin deployment."
    sourceChangesAllowed=$false; futureExemption=$false; gameLaunchAllowed=$false
    originalAuditAndCheckpointImmutable=$true
    clarification="Audit DLL lacks existing UI resources. Distribution derivative adds them from unchanged historical assets; binary hash necessarily differs."
})
try {
    $validation = Get-Content -LiteralPath $validationPath -Raw | ConvertFrom-Json
    Require ($validation.status -eq "PASS") "Accepted V47 postvalidation"
    Verify-Descriptor $validation.matrix
    Verify-Descriptor $validation.integration
    Verify-Descriptor $validation.progress
    Require ((File-Hash $auditDll) -eq $expectedAudit) "Frozen V47 audit DLL"
    Require ((File-Hash $installed) -eq $expectedInstalled) "Accepted predeployment installed DLL"
    Require ((File-Hash $priorAssetsPath) -eq "1ACD06417D63AAC06BC694E01846740C8C9E7FD38A22A5CB01BDDD979F4E5D3E") "Historical resource input manifest"
    $buildPath = Join-Path $buildRoot "result.json"
    $build = Get-Content -LiteralPath $buildPath -Raw | ConvertFrom-Json
    Require ($build.compileExit -eq 0 -and $build.sources.Count -eq 287 -and $build.references.Count -eq 17) "V47 compile contract"
    $inputs = @($build.sources) + @($build.references) + @($build.compiler, $build.response, $build.artifact)
    $inputs += @(
        Descriptor $validationPath
        Descriptor $priorAssetsPath
        Descriptor $buildPath
        Descriptor $installed
        Descriptor (Join-Path $run "runner.ps1")
        Descriptor (Join-Path $game "BepInEx/core/Mono.Cecil.dll")
    )
    foreach ($row in $inputs) { Verify-Descriptor $row }
    Same-Set @($build.sources.path) @(Get-ChildItem -LiteralPath (Join-Path $project "src") -File -Filter "*.cs" | ForEach-Object FullName) "Current V47 source set"

    Add-Type -Path (Join-Path $game "BepInEx/core/Mono.Cecil.dll")
    Add-Type -AssemblyName System.Drawing
    $resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    foreach ($directory in @($build.references.path | ForEach-Object { Split-Path -Parent $_ } | Sort-Object -Unique)) {
        $resolver.AddSearchDirectory($directory)
    }
    $original = Read-Module $auditDll
    try {
        Require ($original.Resources.Count -eq 0) "Audit DLL resource omission reproduced"
        Write-NewJson (Join-Path $run "original-distribution-gate.json") ([ordered]@{
            status="FAIL"; gate="complete_embedded_ui_resources"; actual=0; required=63
            artifact=(Descriptor $auditDll); checkpointInvalidated=$false
            reason="The accepted synchronization audit build omitted distribution resources."
        })
        $originalCode = Code-Identity $original
    } finally { $original.Dispose() }
    $historical = Get-Content -LiteralPath $priorAssetsPath -Raw | ConvertFrom-Json
    $historicalMap = @{}
    foreach ($row in $historical) { $historicalMap[$row.Path] = $row.Hash }
    $previousModule = Read-Module $installed
    try {
        $resourceMap = @{}
        foreach ($resource in $previousModule.Resources) { $resourceMap[$resource.Name] = $resource }
        $resources = @(foreach ($folder in @("sprites", "browser-sprites")) {
            foreach ($file in Get-ChildItem -LiteralPath (Join-Path $project "docs/lobby-v1/assets/$folder") -Filter "*.png" -File | Sort-Object Name) {
                $name = "EtgmSprites.$folder." + $file.Name
                $row = Descriptor $file.FullName
                Require ($historicalMap.ContainsKey($file.FullName) -and $historicalMap[$file.FullName] -eq $row.sha256) ("Historical PNG bytes: " + $name)
                Require ($resourceMap.ContainsKey($name) -and $resourceMap[$name] -is [Mono.Cecil.EmbeddedResource]) ("Previously installed resource: " + $name)
                $stream = $resourceMap[$name].GetResourceStream()
                try { Require ((Stream-Hash $stream) -eq $row.sha256) ("Prior installed PNG identity: " + $name) }
                finally { $stream.Dispose() }
                $image = [Drawing.Image]::FromFile($file.FullName)
                try {
                    Require ($image.Width -gt 0 -and $image.Height -gt 0) ("PNG decodes: " + $name)
                    $row["width"] = $image.Width; $row["height"] = $image.Height
                } finally { $image.Dispose() }
                $row["name"] = $name
                $row
            }
        })
        Require ($resources.Count -eq 63) "Complete 63-resource distribution set"
        Same-Set @($resources.name) @($previousModule.Resources.Name) "Previously shipped UI resource names"
    } finally { $previousModule.Dispose() }
    $inputs += $resources
    Write-NewJson (Join-Path $run "inputs-before.json") $inputs
    Write-NewJson (Join-Path $run "resource-inputs.json") $resources

    $dll = Join-Path $run "EtgMultiplayerMod.dll"
    $module = Read-Module $auditDll
    try {
        foreach ($resource in $resources) {
            $module.Resources.Add([Mono.Cecil.EmbeddedResource]::new($resource.name,
                [Mono.Cecil.ManifestResourceAttributes]::Public, [IO.File]::ReadAllBytes($resource.path)))
        }
        $module.Mvid = [guid]::NewGuid()
        $writer = [Mono.Cecil.WriterParameters]::new()
        $writer.Timestamp = [uint32][DateTimeOffset]::Now.ToUnixTimeSeconds()
        $module.Write($dll, $writer)
    } finally { $module.Dispose() }
    Write-NewJson (Join-Path $run "resource-completion.json") ([ordered]@{
        operation="Mono.Cecil embedded-resource completion of the accepted V47 DLL"
        input=(Descriptor $auditDll); output=(Descriptor $dll); resourceCount=$resources.Count
        writer=(Descriptor (Join-Path $game "BepInEx/core/Mono.Cecil.dll"))
        productRecompiled=$false; sourceChanges=0; internalTypeNamesChanged=0
        rejectedRecompile="distribution-build-v47-20261011-205430-082"
        rejectedRecompileReason="31 differing ASCII bytes in the compiler-generated PrivateImplementationDetails MVID name; strict equivalence gate retained unchanged."
    })

    $module = Read-Module $dll
    try {
        Same-Set @($resources.name) @($module.Resources.Name) "Embedded distribution names"
        foreach ($resource in $module.Resources) {
            Require ($resource -is [Mono.Cecil.EmbeddedResource]) ("Embedded resource: " + $resource.Name)
            $expected = @($resources | Where-Object name -ceq $resource.Name)
            Require ($expected.Count -eq 1) ("Unique embedded identity: " + $resource.Name)
            $stream = $resource.GetResourceStream()
            try { Require ((Stream-Hash $stream) -eq $expected[0].sha256) ("Compiled resource bytes: " + $resource.Name) }
            finally { $stream.Dispose() }
        }
        $plugin = $module.GetType("EtgMultiplayer.EtgMultiplayerPlugin")
        Require (($plugin.Fields | Where-Object Name -eq "PluginVersion").Constant -eq "0.9.6") "Plugin version 0.9.6"
        Require (($plugin.Fields | Where-Object Name -eq "ProtocolRevision").Constant -eq 131) "Handshake protocol 131"
        Require (($module.GetType("EtgMultiplayer.WireProtocol").Fields | Where-Object Name -eq "Revision").Constant -eq 131) "Wire protocol 131"
        $completedCode = Code-Identity $module
        Require ($completedCode.sha256 -eq $originalCode.sha256 -and $completedCode.size -eq $originalCode.size) "Complete normalized non-resource binary equality"
    } finally { $module.Dispose() }

    $mutationProof = @(foreach ($kind in @("protocol-constant", "method-il", "dependency-identity")) {
        $module = Read-Module $dll
        try {
            switch ($kind) {
                "protocol-constant" {
                    ($module.GetType("EtgMultiplayer.WireProtocol").Fields | Where-Object Name -eq "Revision").Constant = [int]132
                }
                "method-il" {
                    $instructions = @($module.GetType("EtgMultiplayer.EtgMultiplayerPlugin").Methods |
                        Where-Object HasBody | ForEach-Object { $_.Body.Instructions } |
                        Where-Object { $_.OpCode.Code -eq [Mono.Cecil.Cil.Code]::Ldstr })
                    Require ($instructions.Count -gt 0) "IL mutation target exists"
                    $instructions[0].Operand = "v47-equivalence-negative-control"
                }
                "dependency-identity" { $module.AssemblyReferences[0].Version = [Version]"99.0.0.0" }
            }
            $mutated = Code-Identity $module
            Require ($mutated.sha256 -ne $originalCode.sha256) ("Equivalence rejects " + $kind)
            [ordered]@{kind=$kind; rejected=$true; canonical=$mutated}
        } finally { $module.Dispose() }
    })
    foreach ($row in $inputs) { Verify-Descriptor $row }
    Same-Set @($build.sources.path) @(Get-ChildItem -LiteralPath (Join-Path $project "src") -File -Filter "*.cs" | ForEach-Object FullName) "Source set unchanged after resource completion"
    Verify-Descriptor $validation.matrix
    Verify-Descriptor $validation.progress
    Write-NewJson (Join-Path $run "equivalence.json") ([ordered]@{
        status="PASS"; audit=$originalCode; distribution=$completedCode
        normalizedFields=@("managed embedded resources", "MVID", "PE timestamp")
        negativeControls=$mutationProof; productSourceChanges=0
        note="Cecil canonical equality is not a claim of raw PE identity or a new native gameplay acceptance."
    })
    $result = [ordered]@{
        status="PASS"; time=(Get-Date).ToString("o"); checkpoint="V47"
        version="0.9.6"; protocol=131; sourceCount=287; referenceCount=17; embeddedResources=63
        artifact=(Descriptor $dll); auditArtifact=(Descriptor $auditDll)
        matrix=$validation.matrix; checkpointValidation=(Descriptor $validationPath)
        historicalResourceManifest=(Descriptor $priorAssetsPath)
        originalCompileExit=$build.compileExit; originalResponse=$build.response; originalCompiler=$build.compiler
        productRecompiled=$false; resourceCompletion=(Descriptor (Join-Path $run "resource-completion.json"))
        inputManifest=(Descriptor (Join-Path $run "inputs-before.json"))
        equivalence=(Descriptor (Join-Path $run "equivalence.json"))
        originalMissingResourceGate=(Descriptor (Join-Path $run "original-distribution-gate.json"))
        script=(Descriptor (Join-Path $run "runner.ps1")); checks=$checks
        deployed=$false; gameLaunched=$false; nativeExecuted=$false; fullAcceptance=$false
    }
    Write-NewJson (Join-Path $run "result.json") $result
    Write-Output ("DISTRIBUTION_BUILD_PASS " + $run)
    Write-Output ("DLL_SHA256 " + $result.artifact.sha256)
} catch {
    Write-NewJson (Join-Path $run "failure.json") ([ordered]@{
        status="FAIL"; time=(Get-Date).ToString("o"); error=$_.ToString()
        checks=$checks; gameLaunched=$false; deployed=$false
    })
    throw
} finally {
    if (Get-Variable resolver -ErrorAction SilentlyContinue) { $resolver.Dispose() }
}
