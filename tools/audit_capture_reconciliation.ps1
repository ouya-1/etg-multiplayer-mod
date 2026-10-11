param(
    [Parameter(Mandatory = $true)][string]$RunDirectory,
    [Parameter(Mandatory = $true)][string]$OutputName
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$root = (Resolve-Path -LiteralPath $RunDirectory).Path
$prefix = $root.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
function Resolve-RunFile([string]$Relative) {
    $path = [IO.Path]::GetFullPath((Join-Path $root $Relative))
    if (!$path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Path outside run: $Relative"
    }
    return $path
}
if ([IO.Path]::GetFileName($OutputName) -ne $OutputName) { throw 'OutputName must be a filename.' }
$output = Resolve-RunFile "reconcile/$OutputName"
if (Test-Path -LiteralPath $output) { throw "Refusing to overwrite audit: $output" }
$manifestPath = Resolve-RunFile 'reconcile/r87-r86-capture-manifest.json'
$retainPath = Resolve-RunFile 'reconcile/r87-r86-retain-set.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json -DateKind String
$retain = Get-Content -LiteralPath $retainPath -Raw | ConvertFrom-Json -DateKind String
$errors = [Collections.Generic.List[string]]::new()
$retainErrors = [Collections.Generic.List[string]]::new()
$inventory = @{}
$roles = @()
foreach ($role in @('A', 'B')) {
    $rows = @($manifest.captures.$role)
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $receiptCount = 0
    foreach ($row in $rows) {
        $rel = "$role/captures/$($row.image)"
        $path = Resolve-RunFile $rel
        if (!$seen.Add($rel)) { $errors.Add("Duplicate image: $rel") }
        if ($row.role -ne $role -or $row.imagePathRel -ne $rel) {
            $errors.Add("Role/path mismatch: $rel")
        }
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
            $errors.Add("Missing image: $rel")
            continue
        }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($hash -ne $row.imageSha256) { $errors.Add("Manifest hash mismatch: $rel") }
        $receiptRel = '{0}/captures/{1:000000}.json' -f $role, [int]$row.sequence
        $receiptPath = Resolve-RunFile $receiptRel
        $receipt = $null
        if (Test-Path -LiteralPath $receiptPath -PathType Leaf) {
            $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json -DateKind String
            $receiptCount++
            if ($receipt.image -ne $row.image -or $receipt.sequence -ne $row.sequence -or
                $receipt.sha256 -ne $hash -or $receipt.capturedUtc -cne $row.capturedUtc -or
                $receipt.requestSha256 -ne $row.requestSha256) {
                $errors.Add("Receipt mismatch: $rel")
            }
        } else {
            $errors.Add("Missing receipt: $receiptRel")
        }
        $inventory[$rel] = [ordered]@{
            path = $rel; sequence = $row.sequence; sha256 = $hash
            bytes = (Get-Item -LiteralPath $path).Length
            receipt = $receiptRel
            capturedUtc = $(if ($null -ne $receipt) { $receipt.capturedUtc } else { $null })
        }
    }
    $actual = @(Get-ChildItem -LiteralPath (Resolve-RunFile "$role/captures") -File -Filter '*.png')
    foreach ($image in $actual) {
        if (!$seen.Contains("$role/captures/$($image.Name)")) {
            $errors.Add("Unindexed image: $role/captures/$($image.Name)")
        }
    }
    $roles += [ordered]@{
        role = $role; manifestCount = $rows.Count; imageCount = $actual.Count
        receiptCount = $receiptCount
        topLevelPngCount = @(Get-ChildItem -LiteralPath (Resolve-RunFile $role) -File -Filter '*.png').Count
    }
}
$corrected = @()
foreach ($item in $retain.items) {
    $pair = [ordered]@{ id = $item.id; area = $item.area; originalStatus = $item.status }
    foreach ($role in @('A', 'B')) {
        $old = $item.$role
        $rel = [string]$old.path
        if (!$inventory.ContainsKey($rel)) { throw "Retain image outside inventory: $rel" }
        $actual = $inventory[$rel]
        foreach ($field in @('sequence', 'sha256', 'bytes', 'capturedUtc')) {
            $property = $old.PSObject.Properties[$field]
            if ($null -eq $property -or [string]$property.Value -cne [string]$actual[$field]) {
                # SHA-256 letter case does not alter identity.
                if ($field -eq 'sha256' -and $null -ne $property -and $property.Value -eq $actual[$field]) { continue }
                $retainErrors.Add("$($item.id) $role $field differs from original image/receipt")
            }
        }
        $hasReceipt = $old.PSObject.Properties['hasReceipt']
        if ($null -ne $hasReceipt -and [bool]$hasReceipt.Value -ne [bool]$actual.capturedUtc) {
            $retainErrors.Add("$($item.id) $role receipt-presence claim differs from current original files")
        }
        $pair[$role] = $actual
    }
    $pair.utcDeltaMs = $null
    if ($pair.A.capturedUtc -and $pair.B.capturedUtc) {
        $pair.utcDeltaMs = [Math]::Abs(([DateTimeOffset]::Parse($pair.A.capturedUtc) -
            [DateTimeOffset]::Parse($pair.B.capturedUtc)).TotalMilliseconds)
    }
    $pair.visualAcceptance = 'UNVERIFIED: metadata audit does not inspect pixels or prove phase/entity alignment.'
    $corrected += $pair
}
$report = [ordered]@{
    schema = 'capture-reconciliation-audit/1'
    runDirectory = $root
    auditedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    sourceManifestSha256 = (Get-FileHash -LiteralPath $manifestPath -Algorithm SHA256).Hash
    sourceRetainSha256 = (Get-FileHash -LiteralPath $retainPath -Algorithm SHA256).Hash
    scope = 'File hashes, image/receipt identity and retain metadata only. No image viewing or deletion.'
    inventoryPassed = $errors.Count -eq 0
    inventoryErrors = @($errors)
    roles = $roles
    originalRetainErrors = @($retainErrors)
    correctedRetainMetadata = $corrected
}
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $output -Encoding utf8
[pscustomobject]$report | Select-Object inventoryPassed, roles, originalRetainErrors | ConvertTo-Json -Depth 5
if ($errors.Count -gt 0) { throw "Capture inventory audit failed; see $output" }
Write-Host "AUDIT $output"
