# Explicit user authorization is separate from native isolation acceptance.
function Assert-ProbeLaunchMode {
    param([bool]$LaunchRequested, [bool]$UserAuthorizedLive, [bool]$SaveProtectionWaived)
    if ($UserAuthorizedLive -and -not $LaunchRequested) { throw 'Authorization requires a live request.' }
    if ($SaveProtectionWaived -and $LaunchRequested) {
        if (-not $UserAuthorizedLive) { throw 'Save protection waiver requires authorized live testing.' }
        return
    }
    Assert-ProbeNativeStorageLaunch -LaunchRequested $LaunchRequested
}

function Copy-ProbeFullSaveBackup {
    param([string]$Directory, $Before, [string]$Destination)
    $root = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Directory))
    $targetRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Destination))
    $prefix = $root + [IO.Path]::DirectorySeparatorChar
    if ($targetRoot -eq $root -or $targetRoot.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Backup must be outside the source tree.'
    }
    if (@(Get-ChildItem -LiteralPath $targetRoot -Force -ErrorAction Stop).Count) {
        throw 'Backup destination must be empty.'
    }
    foreach ($entry in $Before) {
        if ($entry.Path -eq $root -and $entry.Kind -eq 'Directory') { continue }
        if (-not $entry.Path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Snapshot outside source tree.' }
        $relative = [IO.Path]::GetRelativePath($root, $entry.Path)
        $target = [IO.Path]::GetFullPath((Join-Path $targetRoot $relative))
        if (-not $target.StartsWith($targetRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Backup path escaped its destination.'
        }
        if ($entry.Kind -eq 'Directory') {
            $null = New-Item -ItemType Directory -Path $target -Force
        } elseif ($entry.Kind -eq 'File') {
            Copy-Item -LiteralPath $entry.Path -Destination $target -ErrorAction Stop
            if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $entry.Hash -or
                (Get-Item -LiteralPath $target).Length -ne $entry.Length) { throw 'Backup content mismatch.' }
        } else { throw 'Unknown snapshot entry kind.' }
    }
    $audit = Get-ProbeSaveAudit -Directory $root -Before $Before
    if (@($audit.failures).Count) { throw ('Source changed during backup: ' + ($audit.failures -join '; ')) }
}
