param(
    [switch]$Mutations,
    # Product file to slice. Defaults to this checkout's src; a pre-fix copy is the fail-first control.
    [string]$BossSource = '', [string]$Out = ''
)
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'

function Assert-RunParent {
    if (-not [IO.Path]::IsPathFullyQualified($run) -or $run.StartsWith('\\') -or
        [IO.Path]::GetDirectoryName($run) -ine $temp) { throw 'Expected a direct local TEMP child.' }
    for ($a = Get-Item -LiteralPath $temp -Force; $null -ne $a; $a = $a.Parent) {
        if ($a.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked TEMP ancestry.' }
    }
}
function Get-RunSid([string]$path) {
    (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value
}
function Get-OwnedEntries([string[]]$allowedNames) {
    Assert-RunParent
    $root = Get-Item -LiteralPath $run -Force
    if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $root.FullName -ine $run -or $root.CreationTimeUtc -ne $created -or (Get-RunSid $run) -cne $owner) {
        throw 'Scratch root identity changed.'
    }
    $items = @(Get-ChildItem -LiteralPath $run -Force)
    foreach ($item in $items) {
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.Name -cnotin $allowedNames -or (Get-RunSid $item.FullName) -cne $owner) {
            throw "Unexpected scratch entry: $($item.Name)"
        }
    }
    $items
}

# #305: boss-gate seal statement contract. Slices the product's BossAssembly class, sealed-state
# helper and the seal statement of TickBossAssemblies by brace/statement matching; no Unity start.
$project = (Join-Path $PSScriptRoot '../../..')
if (-not $BossSource) { $BossSource = Resolve-EtgmSrc $project 'EtgMultiplayerBossAssembly.cs' }
$BossSource = [IO.Path]::GetFullPath($BossSource)
$temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
if ($Out -and -not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Absolute output required.' }
$run = if ($Out) { [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Out)) } else { Join-Path $temp ('boss-gate-seal-' + [guid]::NewGuid().ToString('N')) }
Assert-RunParent
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $run
$created = (Get-Item -LiteralPath $run -Force).CreationTimeUtc
$owner = Get-RunSid $run
$allowed = @('BossGateSealProduct.cs','BossGateSealTests.exe','compile.log','result.log','summary.json')
try {
$body = [IO.File]::ReadAllText($BossSource)


foreach ($assembly in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Parse-CSharp([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    return $tree.GetRoot()
}
function Get-CSharpTokens($node) {
    return [string]::Concat([string[]]@($node.DescendantTokens() | ForEach-Object Text))
}
function Select-CSharpMethod($unit,[string]$owner,[string]$name,[string]$parameterTypes) {
    $hits = @($unit.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $name -and $_.Parent.Identifier.ValueText -ceq $owner -and
        (($_.ParameterList.Parameters | ForEach-Object { Get-CSharpTokens $_.Type }) -join ',') -ceq $parameterTypes -and $null -ne $_.Body
    })
    if ($hits.Count -ne 1) { throw "Expected one executable method: $owner.$name($parameterTypes), found $($hits.Count)" }
    return $hits[0]
}

$unit = Parse-CSharp $body
$classes = @($unit.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'BossAssembly' -and
    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($classes.Count -ne 1) { throw 'Expected one EtgMultiplayerPlugin.BossAssembly class.' }
$gateClass = $classes[0].ToString()
$helper = (Select-CSharpMethod $unit EtgMultiplayerPlugin BossGateDoorSealed DungeonDoorController).ToString()
$tick = Select-CSharpMethod $unit EtgMultiplayerPlugin TickBossAssemblies float
$loops = @($tick.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Identifier.ValueText -ceq 'gate' -and
    (Get-CSharpTokens $_.Type) -ceq 'BossAssembly' -and (Get-CSharpTokens $_.Expression) -ceq 'scratchBossAssemblySnapshot'
})
if ($loops.Count -ne 1) { throw 'Expected the executable BossAssembly gate loop.' }
$seals = @($loops[0].Statement.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
    (Get-CSharpTokens $_.Statement) -ceq 'gate.door.DoSeal(gate.room);'
})
if ($seals.Count -ne 1) { throw 'Expected one executable conditional gate.door.DoSeal(gate.room) in TickBossAssemblies.' }
$statement = $seals[0].ToString()
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$pieces.Add($gateClass)
if ($helper) { $pieces.Add($helper) }
$pieces.Add('private void TickBossGateSeal(BossAssembly gate) { ' + $statement + ' }')
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
$extracted = Join-Path $run 'BossGateSealProduct.cs'
[IO.File]::WriteAllText($extracted, $text)
$fixture = Join-Path $PSScriptRoot 'BossGateSealTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'BossGateSealTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw ('Boss gate seal test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
$rejected = [Collections.Generic.List[string]]::new()
if ($Mutations) {
    $mutants = @(
        # The pre-#305 shape: only the main door's own flag decided whether to seal again.
        @('main-door-only', '&& !BossGateDoorSealed(gate.door)) gate.door.DoSeal(gate.room);',
            '&& !gate.door.IsSealed) gate.door.DoSeal(gate.room);'),
        @('ignores-subsidiary-door', '|| door.subsidiaryDoor != null && door.subsidiaryDoor.IsSealed', ''),
        @('ignores-subsidiary-blocker', '|| door.subsidiaryBlocker != null && door.subsidiaryBlocker.isSealed', ''),
        @('never-seals', 'return door.IsSealed', 'return true || door.IsSealed'),
        @('seals-committed-gate', 'if (gate.phase < 2 && gate.door != null', 'if (gate.phase < 3 && gate.door != null')
    )
    foreach ($m in $mutants) {
        $allowed += @(($m[0] + '.cs'),($m[0] + '.exe'))
        $count = ([regex]::Matches($text, [regex]::Escape($m[1]))).Count
        if ($count -ne 1) { throw ('Mutation anchor ' + $m[0] + ' matched ' + $count + ' times') }
        $mutant = Join-Path $run ($m[0] + '.cs')
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw ('Mutation did not compile: ' + $m[0]) }
        $mutantLog = @(& $mutantExe 2>&1)
        if ($LASTEXITCODE -eq 0) { throw ('Mutation survived: ' + $m[0]) }
        $killedBy = @($mutantLog | Where-Object { $_ -like 'FAIL *' } | ForEach-Object { $_.Substring(5) })
        Write-Host ('MUTATION-REJECTED ' + $m[0] + ' by ' + ($killedBy -join ','))
        $rejected.Add($m[0])
    }
}
[ordered]@{
    passed = ($exit -eq 0)
    bossSource = $BossSource
    helperPresent = [bool]$helper
    summary = ($log | Where-Object { $_ -like 'BOSS-GATE-SEAL*' })
    failed = @($log | Where-Object { $_ -like 'FAIL *' })
    mutationsRejected = $rejected
    nativeUnityExecution = $false
    experience = 'Offline seal-statement contract only; the host long-session effect is verified natively.'
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
if ($Out) { Write-Host ('BOSS-GATE-SEAL-EVIDENCE ' + $run) }
} finally {
    if (-not $Out) {
    foreach ($item in @(Get-OwnedEntries $allowed)) { [IO.File]::Delete($item.FullName) }
    [IO.Directory]::Delete($run,$false)
    }
}
exit $exit
