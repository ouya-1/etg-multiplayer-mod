param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
$out = [IO.Path]::GetFullPath($Out)
if (-not [IO.Path]::IsPathFullyQualified($Out) -or [IO.Path]::GetDirectoryName($out) -ine (Join-Path $root 'build')) { throw 'OUTPUT_MUST_BE_ABSOLUTE_BUILD_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
$current = $out
while ($current) {
    if (Test-Path -LiteralPath $current) {
        if ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_ANCESTOR' }
    }
    $current = [IO.Path]::GetDirectoryName($current)
}
$null = Get-Item -LiteralPath (Split-Path -Parent $out)
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$text = [IO.File]::ReadAllText((Join-Path $root 'tests\test_foyer_lobby.ps1'))
$tail = "& (Join-Path `$PSScriptRoot 'test_heartbeat_pose.ps1')"
$at = $text.IndexOf($tail, [StringComparison]::Ordinal)
if ($at -lt 0 -or $text.IndexOf($tail, $at + 1, [StringComparison]::Ordinal) -ge 0) { throw 'HEARTBEAT_TAIL_NOT_UNIQUE' }
$text = $text.Substring(0, $at)
$text = $text.Replace('$project = Split-Path -Parent $PSScriptRoot', '$project = $root')
foreach ($name in @('FoyerLobbyRulesTests.exe','TeamEntryWireTests.exe','LobbyNavigationTests.exe')) {
    $old = "Join-Path `$project 'build\$name'"
    if (-not $text.Contains($old)) { throw ('OUTPUT_ANCHOR_MISSING ' + $name) }
    $text = $text.Replace($old, "Join-Path `$run '$name'")
}
$run = $out
$text = $text.Replace('$PSScriptRoot', "(Join-Path `$root 'tests')")
$nativeExitMarker = 'if ($LASTEXITCODE -ne 0)'
if ([regex]::Matches($text, [regex]::Escape($nativeExitMarker)).Count -ne 6) { throw 'NATIVE_EXIT_CHECK_COUNT_CHANGED' }
$text = $text.Replace($nativeExitMarker, '[Console]::WriteLine("FOYER_NATIVE_EXIT=" + $LASTEXITCODE); ' + $nativeExitMarker)
$script = [scriptblock]::Create($text)
$passed = $false
$failure = $null
$cleanup = 'NOT_ATTEMPTED'
try {
    & $script *>&1 | Tee-Object -FilePath (Join-Path $out 'execution.log')
    $passed = $true
} catch { $failure = $_.Exception.Message }
finally {
    try {
        $current = $out
        while ($current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'REPARSE_ANCESTOR' }
            if ($current -eq $out -and (Get-Acl -LiteralPath $current).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
            $current = [IO.Path]::GetDirectoryName($current)
        }
        foreach ($item in @(Get-ChildItem -LiteralPath $out -Force)) {
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'UNEXPECTED_OUTPUT_ENTRY' }
            if ((Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_CONSUMER_ACTIVE' }
        foreach ($name in @('FoyerLobbyRulesTests.exe','TeamEntryWireTests.exe','LobbyNavigationTests.exe')) {
            $path = Join-Path $out $name
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Confirm:$false }
        }
        $cleanup = 'COMPLETED'
    } catch {
        $cleanup = 'BLOCKED'
        $failure = (@($failure, $_.Exception.Message) | Where-Object { $_ }) -join '; '
        $passed = $false
    }
    [ordered]@{ passed=$passed; candidateCommit=(& git -C $root rev-parse HEAD).Trim(); sourceRoot=$root;
        failure=$failure; cleanup=$cleanup; nativeUnityExecution=$false; heartbeatTail='NOT_RUN_LEGACY_HASH';
        execution='Original foyer script prefix; project/test/output roots rebound and six exit markers only.' } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
}
Write-Output ('FOYER_810 ' + $(if ($passed) { 'PASS' } else { 'FAIL' }) + ' output=' + $out + ' cleanup=' + $cleanup)
if (-not $passed) { exit 1 }
