param([Parameter(Mandatory)][string]$Package, [switch]$GuestReceipt)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = (Resolve-Path -LiteralPath $Package).Path
$build = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\build')) + '\'
if (-not $root.StartsWith($build, [StringComparison]::OrdinalIgnoreCase)) { throw 'Package outside build' }
$manifest = Get-Content -LiteralPath (Join-Path $root 'preflight-package.json') -Raw | ConvertFrom-Json
$checks = 0
function Check([bool]$value, [string]$label) {
    if (-not $value) { throw "FAIL: $label" }
    $script:checks++
}
Check ($manifest.runId -cmatch '^[a-f0-9]{32}$') 'bounded run identifier'
Check (-not $manifest.sandboxLaunched -and -not $manifest.nativeUnityExecution -and
    -not $manifest.nativeStorageIsolationVerified) 'not runtime isolation evidence'
$inputs = Join-Path $root 'inputs'
foreach ($file in $manifest.powershellFiles.PSObject.Properties) {
    $path = [IO.Path]::GetFullPath((Join-Path $inputs ('pwsh\' + $file.Name)))
    Check ($path.StartsWith(($inputs + '\pwsh\'), [StringComparison]::OrdinalIgnoreCase)) 'bounded runtime path'
    Check ((Get-FileHash -LiteralPath $path).Hash -eq $file.Value) 'runtime file hash'
}
$sourcePwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
Check ((Get-FileHash -LiteralPath (Join-Path $inputs 'pwsh\pwsh.exe')).Hash -eq
    (Get-FileHash -LiteralPath $sourcePwsh).Hash) 'verified interpreter identity'
$scriptPath = Join-Path $inputs 'ProbeSandboxPreflight.ps1'
Check ((Get-FileHash -LiteralPath $scriptPath).Hash -eq $manifest.scriptSha256) 'guest script identity'
$observerPath = Join-Path $inputs 'ProbeSandboxPathObservation.cs'
Check ((Get-FileHash -LiteralPath $observerPath).Hash -eq $manifest.pathObserverSha256) 'native path observer identity'
$configPath = Join-Path $root 'preflight.wsb'
Check ((Get-FileHash -LiteralPath $configPath).Hash -eq $manifest.configurationSha256) 'configuration identity'
[xml]$config = Get-Content -LiteralPath $configPath -Raw
Check ($config.Configuration.Networking -eq 'Disable') 'network disabled'
Check ($config.SelectSingleNode('/Configuration/vGPU').InnerText -eq 'Enable' -and
    $null -eq $config.SelectSingleNode('/Configuration/VGpu')) 'schema case for vGPU'
Check ($config.Configuration.ClipboardRedirection -eq 'Disable') 'clipboard disabled'
$mappings = @($config.Configuration.MappedFolders.MappedFolder)
$guestRoot = 'C:\EtgmPreflight\' + $manifest.runId
Check ($mappings.Count -eq 2) 'two mappings only'
Check ($mappings[0].HostFolder -eq $inputs -and $mappings[0].ReadOnly -eq 'true' -and
    $mappings[0].SandboxFolder -eq ($guestRoot + '\inputs')) 'read only tool mapping'
Check ($mappings[1].HostFolder -eq (Join-Path $root 'evidence') -and
    $mappings[1].ReadOnly -eq 'false' -and $mappings[1].SandboxFolder -eq ($guestRoot + '\evidence')) 'bounded receipt mapping'
$evidenceFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'evidence') -Force)
if ($GuestReceipt) {
    Check ($evidenceFiles.Count -eq 1 -and $evidenceFiles[0].Name -ceq
        ($manifest.runId + '-preflight.json')) 'one matching guest receipt'
    $receipt = Get-Content -LiteralPath $evidenceFiles[0].FullName -Raw | ConvertFrom-Json
    $expectedPaths = @('C:\Windows', 'C:\Users\WDAGUtilityAccount',
        'C:\Users\WDAGUtilityAccount\AppData\LocalLow',
        'C:\EtgmInput', 'C:\EtgmOutput', 'C:\EtgmPair', 'C:\EtgmRelay',
        ($guestRoot + '\inputs'), ($guestRoot + '\evidence'),
        'C:\Users\17559\AppData\LocalLow\Dodge Roll\Enter the Gungeon',
        'G:\SteamLibrary\steamapps\common\Enter the Gungeon')
    function ValidGuestReceipt($value) {
        try {
            $observations = @($value.nativePathObservations)
            if ($observations.Count -ne $expectedPaths.Count) { return $false }
            for ($i = 0; $i -lt $observations.Count; $i++) {
                $observation = $observations[$i]
                if ($observation.path -cne $expectedPaths[$i] -or
                    $observation.succeeded -isnot [bool] -or
                    ($observation.win32Error -isnot [long] -and $observation.win32Error -isnot [int])) { return $false }
                if ($observation.succeeded) {
                    if (-not $observation.finalNtPath -or $observation.win32Error -ne 0 -or
                        $null -ne $observation.errorStage) { return $false }
                } elseif ($null -ne $observation.finalNtPath -or $observation.win32Error -le 0 -or
                    $observation.errorStage -notin @('open','final-path')) { return $false }
            }
            return ($value.runId -ceq $manifest.runId -and
                $value.scriptSha256 -eq $manifest.scriptSha256 -and
                $value.pathObserverSha256 -eq $manifest.pathObserverSha256 -and
                $value.username -ceq 'WDAGUtilityAccount' -and
                $value.machineName -and $value.machineName -ne $env:COMPUTERNAME -and
                ([version]$value.powershellVersion).Major -ge 7 -and
                $value.powershellHome -eq ($guestRoot + '\inputs\pwsh') -and
                $value.mappingSurveyComplete -is [bool] -and -not $value.mappingSurveyComplete -and
                $value.hostFormalDirectoryVisible -is [bool] -and -not $value.hostFormalDirectoryVisible -and
                $value.hostGameDirectoryVisible -is [bool] -and -not $value.hostGameDirectoryVisible -and
                $value.nativeUnityExecution -is [bool] -and -not $value.nativeUnityExecution -and
                $value.nativeStorageIsolationVerified -is [bool] -and -not $value.nativeStorageIsolationVerified -and
                $value.launchGateChanged -is [bool] -and -not $value.launchGateChanged)
        } catch { return $false }
    }
    Check (ValidGuestReceipt $receipt) 'guest observation matches package without claiming isolation'
    foreach ($mutation in @(
        @{ field = 'runId'; value = ('0' * 32) },
        @{ field = 'scriptSha256'; value = ('0' * 64) },
        @{ field = 'pathObserverSha256'; value = ('0' * 64) },
        @{ field = 'nativePathObservations'; value = @() },
        @{ field = 'powershellHome'; value = 'C:\ProbeInputs\pwsh' },
        @{ field = 'hostFormalDirectoryVisible'; value = $true },
        @{ field = 'hostGameDirectoryVisible'; value = $true },
        @{ field = 'nativeStorageIsolationVerified'; value = $true },
        @{ field = 'mappingSurveyComplete'; value = $true },
        @{ field = 'mappingSurveyComplete'; value = $null },
        @{ field = 'nativeUnityExecution'; value = 'false' })) {
        $changed = $receipt | ConvertTo-Json -Depth 6 | ConvertFrom-Json
        $changed.($mutation.field) = $mutation.value
        Check (-not (ValidGuestReceipt $changed)) ('reject receipt mutation ' + $mutation.field)
    }
    foreach ($mutation in @(
        @{ field = 'path'; value = 'C:\Unrelated' },
        @{ field = 'succeeded'; value = 'true' },
        @{ field = 'win32Error'; value = 5 },
        @{ field = 'win32Error'; value = '0' },
        @{ field = 'finalNtPath'; value = $null },
        @{ field = 'errorStage'; value = 'open' })) {
        $changed = $receipt | ConvertTo-Json -Depth 6 | ConvertFrom-Json
        # An internally coherent success is the control; these each corrupt one field.
        $changed.nativePathObservations[0].succeeded = $true
        $changed.nativePathObservations[0].finalNtPath = '\Device\Example\Windows'
        $changed.nativePathObservations[0].win32Error = 0
        $changed.nativePathObservations[0].errorStage = $null
        Check (ValidGuestReceipt $changed) 'coherent path observation control'
        $changed.nativePathObservations[0].($mutation.field) = $mutation.value
        Check (-not (ValidGuestReceipt $changed)) ('reject native path mutation ' + $mutation.field)
    }
    foreach ($mutation in @(
        @{ field = 'win32Error'; value = 0 },
        @{ field = 'win32Error'; value = -1 },
        @{ field = 'finalNtPath'; value = '\Device\Example\Missing' },
        @{ field = 'errorStage'; value = $null },
        @{ field = 'errorStage'; value = 'unknown' })) {
        $changed = $receipt | ConvertTo-Json -Depth 6 | ConvertFrom-Json
        $changed.nativePathObservations[0].succeeded = $false
        $changed.nativePathObservations[0].finalNtPath = $null
        $changed.nativePathObservations[0].win32Error = 3
        $changed.nativePathObservations[0].errorStage = 'open'
        Check (ValidGuestReceipt $changed) 'coherent failed path observation control'
        $changed.nativePathObservations[0].($mutation.field) = $mutation.value
        Check (-not (ValidGuestReceipt $changed)) ('reject failed path mutation ' + $mutation.field)
    }
} else {
    Check ($evidenceFiles.Count -eq 0) 'no guest receipt yet'
}
$expected = $guestRoot + '\inputs\pwsh\pwsh.exe -NoProfile -NonInteractive -WindowStyle Hidden -File ' +
    $guestRoot + '\inputs\ProbeSandboxPreflight.ps1 -RunId ' + $manifest.runId
Check ($config.Configuration.LogonCommand.Command -ceq $expected) 'only preflight command'
$tokens = $null
$errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($scriptPath, [ref]$tokens, [ref]$errors)
Check ($errors.Count -eq 0) 'guest script parses'
$allowed = @('Test-Path','Get-CimInstance','Get-FileHash','Get-PSDrive','Select-Object','Join-Path','ConvertTo-Json',
    'Get-ChildItem','Get-SmbMapping','Add-Type')
foreach ($command in $ast.FindAll({ param($node) $node -is [Management.Automation.Language.CommandAst] }, $true)) {
    Check ($command.GetCommandName() -in $allowed) 'observation command allowlist'
}
$hostResult = & $sourcePwsh -NoProfile -NonInteractive -File $scriptPath -RunId $manifest.runId 2>&1
Check ($LASTEXITCODE -ne 0 -and ($hostResult | Out-String) -match 'PREFLIGHT_GUEST_CONTEXT_REQUIRED') 'host execution rejected'
Write-Output "SANDBOX-PREFLIGHT checks=$checks failures=0 nativeUnityExecution=false sandboxLaunched=false guestReceiptChecked=$GuestReceipt"
