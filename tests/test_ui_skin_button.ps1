param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$SourceRevision = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-ui-skin-button-'
$result = [ordered]@{
    status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision; runs = $run.Runs
    boundary = 'Verbatim UiSkin.DrawButton and its three actual state fields. Rect, mouse Event/Use, GUIStyle and drawing are CLR boundary stubs. Only default-selected mouse gestures are tested. No keyboard/selected contract, native GUI.Button equivalence, Unity input dispatch, actual roll, banner rendering, session teardown or full product compilation.'
}
$failure = $null
try {
    $fileName = 'EtgMultiplayerUiSkin.cs'
    if ($SourceRevision) {
        $sourceText = (git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$fileName") -join "`n"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read the requested real source revision.' }
    } else {
        $sourceText = [IO.File]::ReadAllText((Join-Path $sourceRoot $fileName))
    }
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sourceText)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "Product source parse failed: $($errors[0])" }
    $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'UiSkin'
    })
    if ($classes.Count -ne 1) { throw 'Expected one real UiSkin declaration.' }
    $members = [Collections.Generic.List[string]]::new()
    foreach ($name in @('buttonText', 'armedButton', 'buttonHover', 'DrawButton')) {
        $matches = @($classes[0].Members | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "Expected one real UiSkin.$name member." }
        $members.Add($matches[0].ToFullString())
    }
    $slice = Join-Path $run.Scratch 'UiSkinButtonProduct.cs'
    [IO.File]::WriteAllText($slice, 'using UnityEngine; namespace EtgMultiplayer { internal static partial class UiSkin {' +
        ($members -join "`n") + '} }')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'UiSkinButtonTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), $slice, (Join-Path $PSScriptRoot 'UiSkinButtonTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { throw 'UiSkin button regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.Text -match 'UI_SKIN_BUTTON cases=(\d+) checks=(\d+) failures=(\d+)') {
        $result.cases = [int]$Matches[1]
        $result.checks = [int]$Matches[2]
        $result.failures = [int]$Matches[3]
    } else { throw 'Missing UiSkin button regression summary.' }
    if ($test.ExitCode -ne 0 -or $result.failures -ne 0 -or $result.cases -eq 0) {
        throw 'UiSkin button regression failed.'
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
