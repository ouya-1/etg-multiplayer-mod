#requires -Version 7.0
param([ValidateSet('none','missing-destroy','destroy-reused')][string]$NegativeControl = 'none')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path ([IO.Path]::GetTempPath()) ('h3combat-retirement-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "OUTPUT=$output"
foreach ($assembly in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
$text = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerProjectileReflectionNative.cs'))
if ($NegativeControl -eq 'missing-destroy') {
    $text = $text.Replace('if (destroy) DestroyUnsettledHostReflection(p);', '')
}
if ($NegativeControl -eq 'destroy-reused') {
    $text = $text.Replace('destroyUnsettled && HostReflectionObjectCurrent(entry)', 'HostReflectionObjectCurrent(entry)')
}
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
$members = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -in @('RetireHostProjectileReflection','DestroyUnsettledHostReflection','HostReflectionObjectCurrent')
} | ForEach-Object ToFullString)
if ($members.Count -ne 4) { throw 'Expected both retirement overloads, current-object check and destruction helper.' }
$slice = Join-Path $output 'Members.cs'
$exe = Join-Path $output 'Retirement.exe'
[IO.File]::WriteAllText($slice, 'using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '}}')
try {
    & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /langversion:5 /warn:0 "/out:$exe" $slice (Join-Path $PSScriptRoot 'H3CombatRetirementTests.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Retirement extraction compilation failed.' }
    $lines = @(& $exe)
    $testExit = $LASTEXITCODE
    $lines | Set-Content (Join-Path $output 'test.log')
    $lines | Write-Output
    if ($NegativeControl -eq 'none') {
        if ($testExit -ne 0) { throw 'Retirement regression.' }
    } else {
        $expected = if ($NegativeControl -eq 'missing-destroy') { 'FAIL one destruction without network callback reentry' }
            else { 'FAIL pool reuse and destroy callback never destroy' }
        if ($testExit -ne 1 -or $lines -notcontains $expected) { throw 'Mutation escaped intended assertion.' }
        Write-Output 'MUTATION_DETECTED'
    }
} finally {
    $ancestor = [IO.DirectoryInfo]::new($output)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
    if (@(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase) }).Count) {
        throw 'Output still has a running consumer.'
    }
    foreach ($path in @($slice,$exe)) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
}
