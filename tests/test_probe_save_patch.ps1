param()
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$run = Join-Path $project ('build\save-patch-test-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$cecil = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
$patcher = Join-Path $run 'ProbeSaveIsolationPatcher.dll'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -target:library `
    "-out:$patcher" "-r:$cecil" (Join-Path $PSScriptRoot 'ProbeSaveIsolationPatcher.cs')
if ($LASTEXITCODE -ne 0) { throw 'Patcher compilation failed.' }
$null = [Reflection.Assembly]::LoadFrom($cecil)
$null = [Reflection.Assembly]::LoadFrom($patcher)
$gameAssembly = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll'
$before = (Get-FileHash -LiteralPath $gameAssembly).Hash
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($gameAssembly)
try {
    [ProbeSaveIsolationPatcher]::Apply($assembly, $run)
    $type = $assembly.MainModule.Types | Where-Object Name -eq SaveManager
    $initializer = $type.Methods | Where-Object Name -eq '.cctor'
    $checked = 0
    foreach ($field in @('SavePath','OldSavePath')) {
        $stores = @($initializer.Body.Instructions | Where-Object {
            $_.OpCode.Code -eq 'Stsfld' -and $_.Operand.Name -eq $field
        })
        $expected = Join-Path $run $(if ($field -eq 'SavePath') { 'save' } else { 'save-legacy' })
        if ($stores.Count -ne 1 -or $stores[0].Previous.OpCode.Code -ne 'Ldstr' -or
            $stores[0].Previous.Operand -ne $expected -or $stores[0].Previous.Previous.OpCode.Code -ne 'Pop') {
            throw "Initializer not redirected: $field"
        }
        $checked++
    }
    if ((Get-FileHash -LiteralPath $gameAssembly).Hash -ne $before) { throw 'Original game assembly changed.' }
    $report = "SAVE_PATCH checks=$checked originalAssemblyUnchanged=True launched=False"
    $report | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding UTF8
    Write-Output $report
    Write-Output "SAVE_PATCH_EVIDENCE $run"
} finally { $assembly.Dispose() }
