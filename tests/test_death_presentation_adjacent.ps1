#requires -Version 7.0
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($Out).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or (Test-Path -LiteralPath $output)) { throw 'Use a fresh direct TEMP child.' }
$ancestor = Get-Item -LiteralPath $tempRoot
while ($ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$rows = [Collections.Generic.List[object]]::new()
$result = [ordered]@{ status='INCOMPLETE'; rows=$rows; cleanup='NOT_RUN'; nativeUnityExecution=$false; window='NOT_USED'
    boundary='Existing projectile afterimage cases run unchanged with scale moved from derived sprite to base in the generated stub, matching the actual Unity API. Existing RoomAdmission WireCases run unchanged as a narrow subset; the two legacy no-tail assertions are retained as expected failures. Dedicated new suite checks the exact 96-byte outer packet boundary.' }
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $output $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Members([string]$Path, [string[]]$Names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path)).GetRoot()
    $plugin = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })[0]
    foreach ($name in $Names) {
        $found = @($plugin.Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($found.Count -ne 1) { throw "Member mismatch: $name" }
        $found[0].ToFullString()
    }
}
function Run-Case([string]$Name, [string[]]$Sources, [string[]]$ExpectedFailures) {
    $exe = Join-Path $output "$Name.exe"
    $generated.Add($exe)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /r:System.dll /r:System.Core.dll "/out:$exe" @Sources 2>&1)
    $row = [ordered]@{ name=$Name; compileExit=$LASTEXITCODE; testExit=$null; expectedFailures=$ExpectedFailures }
    $rows.Add($row)
    $compile | Set-Content -LiteralPath (Join-Path $output "$Name.compile.log") -Encoding utf8NoBOM
    if ($row.compileExit -ne 0) { throw "Compile failed: $Name" }
    $lines = @(& $exe 2>&1)
    $row.testExit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $output "$Name.log") -Encoding utf8NoBOM
    $row.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
    $row.summary = @($lines | Where-Object { $_ -match '^(PLAYER-SHOT-AFTERIMAGE|ROOM-WIRE) checks=\d+ failures=\d+$' })
    if ($row.summary.Count -ne 1 -or $row.failures.Count -ne $ExpectedFailures.Count -or
        ($ExpectedFailures.Count -gt 0 -and @(Compare-Object $row.failures $ExpectedFailures).Count -ne 0) -or
        $row.testExit -ne $(if ($ExpectedFailures.Count) { 1 } else { 0 })) { throw "Unexpected adjacent result: $Name" }
    Write-Output ($row.summary -join "`n")
}
try {
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    $shotMembers = @(
        Members (Join-Path $project 'src/EtgMultiplayerPlayerShots.cs') @('PlayerShot','TickTeammateShot','DestroyTeammateShot','ClearPlayerShotState')
        Members (Join-Path $project 'src/EtgMultiplayerPlayerShotLease.cs') @('PlayerShotOwnerLease','RetirePlayerShotOwner','DestroyPlayerShotVisual')
    )
    $shotSlice = Write-Generated 'ShotMembers.cs' ('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { ' + ($shotMembers -join "`n") + ' } }')
    $stubSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerShotAfterImageStubs.cs'))
    $stubRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($stubSource).GetRoot()
    $scale = @($stubRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'scale'
    })[0]
    $baseClass = @($stubRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'tk2dBaseSprite'
    })[0]
    $adapted = $stubSource.Remove($scale.Span.Start, $scale.Span.Length).Insert($baseClass.CloseBraceToken.Span.Start, $scale.ToFullString())
    $stub = Write-Generated 'ShotStubs.cs' $adapted
    Run-Case 'projectile-afterimage' @($shotSlice, $stub, (Join-Path $project 'src/EtgMultiplayerPlayerShotAfterImage.cs'),
        (Join-Path $PSScriptRoot 'PlayerShotAfterImageTests.cs')) @()
    $wireMembers = Members (Join-Path $PSScriptRoot 'RoomAdmissionTests.cs') @('checks','Check','Box','Packet','WireCases')
    $wireSlice = Write-Generated 'RoomWireCases.cs' ('using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { ' +
        ($wireMembers -join "`n") + ' public static int Main() { WireCases(); Console.WriteLine("ROOM-WIRE checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1; } } }')
    Run-Case 'room-wire-legacy' @($wireSlice, (Join-Path $project 'src/EtgMultiplayerRoomFootprintWire.cs')) @('FAIL exact wire length 92','FAIL exact wire length 100')
    $result.status = 'PROJECTILE_PASS_ROOM_WIRE_TWO_OBSOLETE_EXPECTATIONS'
} catch {
    $result.status = 'FAILED'; $result.failure = $_.Exception.Message
    throw
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $output
        if ($ancestor.FullName -ine $output -or (Get-Acl -LiteralPath $output).Owner -cne $owner) { throw 'Ownership changed.' }
        while ($ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if (@(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase) }).Count) { throw 'Test process active.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output) { throw 'Cleanup escaped output.' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse generated file.' }
                Remove-Item -LiteralPath $path
            }
        }
        $result.cleanup = 'Generated sources/executables removed; logs and result retained.'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "ADJACENT status=$($result.status) out=$output"
}
