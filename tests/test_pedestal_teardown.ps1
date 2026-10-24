param(
    [ValidateSet('None','RoomGuard','UnsafeRead','DiagCount','StaticContract')]
    [string]$Mutation='None',
    [switch]$ExpectRegression
)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project=Split-Path $PSScriptRoot -Parent
$out=Join-Path $project ('build\pedestal-teardown-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+$Mutation)
$null=New-Item -ItemType Directory -Path $out -Force
$pedestalPath=Join-Path $project 'src\EtgMultiplayerPedestal.cs'
$templatePath=Join-Path $project 'tests\PedestalTeardownTests.cs'
$modPath=Join-Path $project 'src\EtgMultiplayerMod.cs'
$pedestal=[IO.File]::ReadAllText($pedestalPath).Replace("`r`n","`n")
$mod=[IO.File]::ReadAllText($modPath).Replace("`r`n","`n")

function Block([string]$source,[string]$pattern) {
    $match=[regex]::Match($source,$pattern)
    if(!$match.Success){throw "Missing source $pattern"}
    $open=$source.IndexOf('{',$match.Index);$depth=1;$end=$open+1
    while($depth -gt 0 -and $end -lt $source.Length) {
        if($source[$end] -eq '{'){$depth++}elseif($source[$end] -eq '}'){$depth--};$end++
    }
    if($depth -ne 0){throw "Unbalanced $pattern"}
    $source.Substring($match.Index,$end-$match.Index)
}

# StaticContract is the negative control for every STATIC_* token in this gate: each
# breakage below targets one token.  The run is green only when every token goes false.
if($Mutation -eq 'StaticContract') {
    $pedestal=$pedestal.Replace('private void TickPedestalViews()',
        'private void P319StaticBreak() { GetAbsoluteParentRoom(); try { } catch (Exception e) { } }' + "`n        private void TickPedestalViews()")
    $pedestal=$pedestal.Replace('[diag] pedestal-retire room=missing','[diag] pedestal-retire room=gone')
    $pedestal=$pedestal.Replace('RoomHandler.unassignedInteractableObjects.Remove(view);',
        'try { RoomHandler.unassignedInteractableObjects.Remove(view); } catch (Exception e) { }')
    $pedestal=$pedestal.Replace('pedestalRetireRoomMissing = 0;','')
    $pedestal=$pedestal.Replace('stage = 5;','stage = 55;')
    $pedestal=$pedestal.Replace('PedestalViewParentRoom(view, out stage)','PedestalViewParentRoomX(view, out stage)')
    $pedestal=$pedestal.Replace('pedestalRetireRoomMissing++;','pedestalRetireRoomMissing += 1;')
    $mod=$mod.Replace('pdRet=','pdRetX=')
}

$retire=Block $pedestal '(?m)^        private void RetirePedestalView\([^)]*\)\s*\{'
$helper=Block $pedestal '(?m)^        private static RoomHandler PedestalViewParentRoom\([^)]*\)\s*\{'
$clear=Block $pedestal '(?m)^        private void ClearPedestalViews\(\)\s*\{'

$tokenCount=[regex]::Matches($pedestal,'GetAbsoluteParentRoom').Count
$fileCatches=[regex]::Matches($pedestal,'catch\s*\(\s*Exception').Count
$retireHasCatch=$retire -match 'catch\s*\('
$missingStages=@()
foreach($stageToken in @('stage = 0;','stage = 1;','stage = 2;','stage = 3;','stage = 4;','stage = 5;','stage = 6;')){
    if($helper.IndexOf($stageToken) -lt 0){ $missingStages += $stageToken }
}
$diagOk=$pedestal.IndexOf('[diag] pedestal-retire room=missing') -ge 0
$receiptOk=$mod.IndexOf('pdRet=') -ge 0 -and $mod.IndexOf('pedestalRetireRoomMissing') -ge 0
$sweepOk=$pedestal.IndexOf('pedestalRetireRoomMissing = 0;') -ge 0
$safeCallOk=$pedestal.IndexOf('PedestalViewParentRoom(view, out stage)') -ge 0
$counterOk=$pedestal.IndexOf('pedestalRetireRoomMissing++') -ge 0

$failures=@()
if($tokenCount -ne 0){ $failures += ('STATIC_TOKEN(count=' + $tokenCount + '; expected 0)') }
if(-not $diagOk){ $failures += 'STATIC_DIAG_TOKEN(missing)' }
if(-not $receiptOk){ $failures += 'STATIC_RECEIPT_PDRET(missing)' }
if(-not $sweepOk){ $failures += 'STATIC_SWEEP_RESET(missing)' }
if(-not $safeCallOk){ $failures += 'STATIC_SAFE_READ(missing)' }
if(-not $counterOk){ $failures += 'STATIC_DIAG_COUNTER(missing)' }
if($missingStages.Count -gt 0){ $failures += ('STATIC_STAGES(missing=' + ($missingStages -join ',') + ')') }
if($retireHasCatch){ $failures += 'STATIC_RETIRE_NO_CATCH(catch-present)' }
if($fileCatches -ne 2){ $failures += ('STATIC_FILE_CATCHES(count=' + $fileCatches + '; expected 2 @ :180/:267)') }

if($Mutation -eq 'StaticContract') {
    $wantTokens=@('STATIC_TOKEN','STATIC_DIAG_TOKEN','STATIC_RECEIPT_PDRET','STATIC_SWEEP_RESET',
        'STATIC_SAFE_READ','STATIC_DIAG_COUNTER','STATIC_STAGES','STATIC_RETIRE_NO_CATCH','STATIC_FILE_CATCHES')
    $missingTokens=@()
    foreach($want in $wantTokens){
        $hit=$false
        foreach($failure in $failures){ if($failure.StartsWith($want)){ $hit=$true; break } }
        if(-not $hit){ $missingTokens += $want }
    }
    $lines=@()
    $lines += ('STATIC_FAIL_TOKENS=' + ($failures -join '; '))
    $lines += ('STATIC_CONTRACT_BROKEN=' + $failures.Count + '/' + $wantTokens.Count)
    $lines += ('STATIC_CONTRACT_MISSING=' + $missingTokens.Count)
    $lines | ForEach-Object { Write-Output $_ }
    $passed=($missingTokens.Count -eq 0 -and $failures.Count -eq $wantTokens.Count -and $ExpectRegression)
    $result=[ordered]@{schema=1;gate='pedestal-teardown';mutation=$Mutation;expectedRegression=[bool]$ExpectRegression
        expectedFailure='STATIC_FAIL_TOKENS=';passed=$passed;exitCode=0;checks=0;nativeUnityExecution=$false
        staticFailures=$failures;output=$lines;evidence=$out}
    $result | ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json') | Out-Null
    Write-Output ('PEDESTAL-TEARDOWN RESULT passed=' + $passed + ' mutation=' + $Mutation + ' broken=' + $failures.Count + '/' + $wantTokens.Count)
    if(!$passed){ exit 1 }
    exit 0
}

if($failures.Count -gt 0){ throw ('STATIC_FAIL: ' + ($failures -join '; ')) }
Write-Output 'STATIC_TOKEN=0'
Write-Output 'STATIC_DIAG_TOKEN=1'
Write-Output 'STATIC_RECEIPT_PDRET=1'
Write-Output 'STATIC_SWEEP_RESET=1'
Write-Output 'STATIC_RETIRE_NO_CATCH=1'
Write-Output ('STATIC_FILE_CATCHES=' + $fileCatches + ' (pre-existing :180/:267)')
Write-Output 'STATIC_STAGES=0,1,2,3,4,5,6'

$methods=$retire+"`n"+$helper+"`n"+$clear
$needle='';$replacement='';$expectedFailure=''
switch($Mutation) {
    'RoomGuard' {
        $needle='if (room != null) room.DeregisterInteractable(view);'
        $replacement='if (room != null || room == null) room.DeregisterInteractable(view);'
        $expectedFailure='NullReferenceException'
    }
    'UnsafeRead' {
        $needle='RoomHandler room = PedestalViewParentRoom(view, out stage);'
        $replacement='RoomHandler room = view.GetAbsoluteParentRoom(); stage = 0;'
        $expectedFailure='NullReferenceException'
    }
    'DiagCount' {
        $needle='pedestalRetireRoomMissing++;'
        $replacement=''
        $expectedFailure='FAIL: teardown path records diag count'
    }
}
if($needle) {
    if($methods.IndexOf($needle) -lt 0){ throw "Mutation anchor missing: $Mutation" }
    $methods=$methods.Replace($needle,$replacement)
}

$template=[IO.File]::ReadAllText($templatePath).Replace("`r`n","`n")
if($template.IndexOf('/* METHODS */') -lt 0){ throw 'Template placeholder missing.' }
$generated=Join-Path $out 'PedestalTeardownTests.cs'
$template.Replace('/* METHODS */',$methods) | Set-Content -LiteralPath $generated -Encoding utf8BOM
$exe=Join-Path $out 'tests.exe'
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /utf8output /langversion:5 "/out:$exe" $generated 2>&1 |
    Set-Content -LiteralPath (Join-Path $out 'compile.txt') -Encoding utf8NoBOM
if($LASTEXITCODE -ne 0){ Get-Content -LiteralPath (Join-Path $out 'compile.txt'); throw 'Pedestal teardown harness compilation failed.' }
$output=@(& $exe 2>&1 | ForEach-Object {"$_"});$exit=$LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $out 'output.txt') -Encoding utf8NoBOM
$text=($output -join "`n")
$checks=0
$checkMatch=[regex]::Match($text,'checks=(\d+)')
if($checkMatch.Success){ $checks=[int]$checkMatch.Groups[1].Value }
$passed=if($ExpectRegression){$exit -ne 0 -and $text.Contains($expectedFailure)}else{$exit -eq 0 -and $text.Contains('PEDESTAL-TEARDOWN PASS')}
$manifest=@()
foreach($path in @($pedestalPath,$templatePath,$PSCommandPath,$modPath)) {
    $file=Get-Item -LiteralPath $path
    $manifest+=[ordered]@{source=$path;name=$file.Name;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}
}
$result=[ordered]@{
    schema=1; gate='pedestal-teardown'; mutation=$Mutation; expectedRegression=[bool]$ExpectRegression
    expectedFailure=$expectedFailure; passed=$passed; exitCode=$exit; checks=$checks
    nativeUnityExecution=$false; staticTokenCount=$tokenCount
    output=$output; sourceManifest=$manifest; evidence=$out
}
$result | ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $out 'result.json')
Write-Output ('PEDESTAL-TEARDOWN RESULT passed=' + $passed + ' mutation=' + $Mutation + ' exit=' + $exit + ' checks=' + $checks)
if(!$passed){ throw 'Pedestal teardown regression gate failed.' }
