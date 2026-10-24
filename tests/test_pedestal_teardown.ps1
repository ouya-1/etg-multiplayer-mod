param(
    [ValidateSet('None','RoomGuard','UnsafeRead','DiagCount')]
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

# ---- static contract (source, before mutation) ----
$tokenCount=[regex]::Matches($pedestal,'GetAbsoluteParentRoom').Count
if($tokenCount -ne 0){ throw ('STATIC_FAIL: pedestal source still contains native read token count=' + $tokenCount) }
if($pedestal.IndexOf('[diag] pedestal-retire room=missing') -lt 0){ throw 'STATIC_FAIL: fixed [diag] token missing' }
if($pedestal.IndexOf('PedestalViewParentRoom(view, out stage)') -lt 0){ throw 'STATIC_FAIL: safe read call missing' }
if($pedestal.IndexOf('pedestalRetireRoomMissing++') -lt 0){ throw 'STATIC_FAIL: diagnostic counter missing' }
if($pedestal.IndexOf('pedestalRetireRoomMissing = 0;') -lt 0){ throw 'STATIC_FAIL: sweep reset missing' }
if($mod.IndexOf('pdRet=') -lt 0 -or $mod.IndexOf('pedestalRetireRoomMissing') -lt 0){ throw 'STATIC_FAIL: receipt counter missing from Mod.TickLog' }
Write-Output 'STATIC_TOKEN=0'
Write-Output 'STATIC_DIAG_TOKEN=1'
Write-Output 'STATIC_RECEIPT_PDRET=1'
Write-Output 'STATIC_SWEEP_RESET=1'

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
$retire=Block $pedestal '(?m)^        private void RetirePedestalView\([^)]*\)\s*\{'
$helper=Block $pedestal '(?m)^        private static RoomHandler PedestalViewParentRoom\([^)]*\)\s*\{'
$clear=Block $pedestal '(?m)^        private void ClearPedestalViews\(\)\s*\{'
if($retire -match 'catch\s*\('){ throw 'STATIC_FAIL: broad catch in RetirePedestalView' }
foreach($stageToken in @('stage = 0;','stage = 1;','stage = 2;','stage = 3;','stage = 4;','stage = 5;','stage = 6;')){
    if($helper.IndexOf($stageToken) -lt 0){ throw ('STATIC_FAIL: helper stage token missing ' + $stageToken) }
}
# The claim is scoped to RetirePedestalView: the file itself still has two pre-existing
# catch (Exception e) blocks at :180/:267 (not in this ticket diff, not used on this path).
$fileCatches=[regex]::Matches($pedestal,'catch\s*\(\s*Exception').Count
if($fileCatches -ne 2){ throw ('STATIC_FAIL: expected 2 pre-existing file catches, found ' + $fileCatches) }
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
