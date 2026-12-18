#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Core','Affected','Full')][string]$Suite='Core',
    [string[]]$ChangedPaths=@(), [string[]]$Domain=@(),
    [ValidateRange(1,4)][int]$MaxParallel=4, [ValidateRange(1,86400)][int]$TimeoutSeconds=120,
    [switch]$FailFast,[string]$JsonOut='',[string]$GameRoot=''
)
$ErrorActionPreference='Stop'
$lab=$PSScriptRoot; $repo=Split-Path -Parent $lab
# GameRoot is accepted for dispatcher compatibility; offline suites never use an installation.
$domains=@('Networking','Session','World','Gameplay','Presentation','Diagnostics')
$deps=@{Networking=@('Networking','Session','World');Session=@('Session','Networking','World');World=@('World','Gameplay','Session','Networking');Gameplay=@('Gameplay','Presentation');Presentation=@('Presentation','Gameplay');Diagnostics=@('Diagnostics')}
$core=@('stage1_6_harmony_patch_inventory','stage6_16_build_source_discovery','opcode_reachability','protocol_revision_sync','packet_allocation','coin_packet_alloc','aliveset_contracts','version_badge','input_index_self','simple_packet_range','gc_pacer_disabled')|%{"contracts/test_$_.ps1"}
function Assert-PlainPath([string]$p){
    if ($p.StartsWith('\\')) { throw "Network paths are not offline inputs: $p" }
    for($v=$p;$v;$v=Split-Path -Parent $v){if((Test-Path -LiteralPath $v) -and ((Get-Item -Force -LiteralPath $v).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Reparse point not admitted: $v"}}
}
$select=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$reasons=[Collections.Generic.List[string]]::new()
$normalized=@()
if($Suite -ne 'Affected' -and ($PSBoundParameters.ContainsKey('Domain') -or $PSBoundParameters.ContainsKey('ChangedPaths'))){throw 'Selection flags require -Suite Affected'}
foreach($d in $Domain){if($d -notin $domains){throw "Unknown domain: $d"};[void]$select.Add($d)}
if($Suite -eq 'Full'){$select.UnionWith([string[]]$domains)}
if($Suite -eq 'Affected'){
    if(!$ChangedPaths.Count -and !$Domain.Count){
        try{
            function Read-LocalGitPaths([string[]]$arguments){
                $si=[Diagnostics.ProcessStartInfo]::new();$si.FileName='git';$si.WorkingDirectory=$repo;$si.UseShellExecute=$false;$si.RedirectStandardOutput=$true;$si.RedirectStandardError=$true;$si.StandardOutputEncoding=[Text.UTF8Encoding]::new($false,$true)
                foreach($v in $arguments){$si.ArgumentList.Add($v)}
                $gp=[Diagnostics.Process]::Start($si);try{$err=$gp.StandardError.ReadToEndAsync();$raw=$gp.StandardOutput.ReadToEnd();$gp.WaitForExit();if($gp.ExitCode -ne 0){throw $err.GetAwaiter().GetResult()};$raw.Split([char]0,[StringSplitOptions]::RemoveEmptyEntries)}finally{$gp.Dispose()}
            }
            # --no-renames reports both sides of a move; ls-files supplies untracked paths.
            $ChangedPaths=@((Read-LocalGitPaths @('diff','--no-renames','--name-only','-z','HEAD','--'));(Read-LocalGitPaths @('ls-files','--others','--exclude-standard','-z','--')))|Sort-Object -Unique
            if(!$ChangedPaths){$reasons.Add('Local tracked/untracked discovery verified clean: run Core')}
        }catch{$select.UnionWith([string[]]$domains);$reasons.Add('Local discovery unavailable: widened to all domains')}
    }
    foreach($p in $ChangedPaths){$p=$p.Replace('\','/').Trim();if(!$p -or [IO.Path]::IsPathRooted($p) -or ($p.Split('/') -contains '..')){throw "Invalid changed path: $p"};$p=$p -replace '^\./','';$normalized+=@($p)
        if($p -match '^(?:src|etg-test-lab/offline)/([^/]+)/' -and $deps.ContainsKey($Matches[1])){$ds=$deps[$Matches[1]];$select.UnionWith([string[]]$ds);$reasons.Add("$p => $($ds -join ',') + Core")}
        else{$select.UnionWith([string[]]$domains);$reasons.Add("$p is shared or unmapped: widened to all domains")}
    }
}
$report=$null
if($JsonOut){$outRoot=[IO.Path]::GetFullPath((Join-Path $lab 'runs/offline'));$report=if([IO.Path]::IsPathFullyQualified($JsonOut)){[IO.Path]::GetFullPath($JsonOut)}else{[IO.Path]::GetFullPath((Join-Path $outRoot $JsonOut))}
    if(!$report.StartsWith($outRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or !$report.EndsWith('.json',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $report)){throw 'JsonOut must be a new .json under etg-test-lab/runs/offline'};Assert-PlainPath $report
}
$admissions=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$admissions.UnionWith([string[]]$core)
$paths=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if($Suite -ne 'Core'){
    $registry=Join-Path $lab 'support/offline_manifest.json'
    Assert-PlainPath $registry
    $data=Get-Content -LiteralPath $registry -Raw | ConvertFrom-Json
    if(!$data.tests.Count){throw 'Missing reviewed domain cases'}
    foreach($row in $data.tests){
        $rel=$row.path
        if($rel -notmatch '^offline/(Networking|Session|World|Gameplay|Presentation|Diagnostics)/(?:[A-Za-z0-9_-]+/)*test_[A-Za-z0-9_-]+\.ps1$' -or
           $rel -match '(?:^|[/_])(?:live|authorized|probe|helper|library|e2e)(?:_|\.|$)' -or
           'offline' -notin $row.capabilities -or @($row.capabilities | Where-Object {$_ -notin 'offline','source','scratch','compiler'}).Count){
            throw "Invalid or non-offline admission: $rel"
        }
        if(!$admissions.Add($rel)){throw "Duplicate offline registration: $rel"}
        if($select.Contains($rel.Split('/')[1])){[void]$paths.Add($rel)}
    }
}
function Find-Cases([string]$dir){
    if(!(Test-Path -LiteralPath $dir)){return}
    Assert-PlainPath $dir
    foreach($f in (Get-ChildItem -LiteralPath $dir -Force)){if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Unsafe suite entry: $($f.FullName)"};if($f.PSIsContainer){Find-Cases $f.FullName}elseif($f.Name -like 'test_*.ps1' -and $f.BaseName -notmatch '(?:^|_)(?:probe|live|authorized|helper|library|e2e)(?:_|$)'){[void]$paths.Add([IO.Path]::GetRelativePath($lab,$f.FullName).Replace('\','/'))}}
}
if($Suite -eq 'Full'){Find-Cases (Join-Path $lab 'contracts')};foreach($d in $select){Find-Cases (Join-Path $lab "offline/$d")}
$ordered=@($core)+@($paths|Where-Object{$_ -notin $core}|Sort-Object)
$q=[Collections.Generic.Queue[string]]::new();foreach($p in $ordered){$q.Enqueue($p)}
$rows=@{};$active=[Collections.Generic.List[object]]::new();$stop=$false
function Put-Result($p,$s,$code,$duration,$detail){$rows[$p]=[ordered]@{id=$p;path="etg-test-lab/$p";domain=if($p.StartsWith('contracts/')){'Core'}else{$p.Split('/')[1]};status=$s;exitCode=$code;durationMs=$duration;detail=$detail};Write-Host "$s $p";if($s -notin 'PASS','NOT_RUN_FAILFAST'){$script:stop=$true;if($detail){Write-Host $detail}}}
try{
while($q.Count -or $active.Count){
    while($q.Count -and $active.Count -lt $MaxParallel){$p=$q.Dequeue();if($FailFast -and $stop){Put-Result $p NOT_RUN_FAILFAST $null 0 '';continue}
        $f=Join-Path $lab $p
        if(!(Test-Path -LiteralPath $f -PathType Leaf)){Put-Result $p MISSING $null 0 'Required offline case is missing';continue}
        try{Assert-PlainPath $f
            if(!$admissions.Contains($p)){throw 'Not reviewed for offline execution'}
            $bin=(Get-Process -Id $PID).Path
            $scratch=Join-Path ([IO.Path]::GetTempPath()) ('etgm-offline-'+[Guid]::NewGuid().ToString('N'));[void][IO.Directory]::CreateDirectory($scratch)
            $si=[Diagnostics.ProcessStartInfo]::new();$si.FileName=$bin;$si.WorkingDirectory=$repo;$si.UseShellExecute=$false;$si.RedirectStandardOutput=$true;$si.RedirectStandardError=$true
            foreach($v in '-NoProfile','-NonInteractive','-File',$f){$si.ArgumentList.Add($v)}
            $si.Environment['TEMP']=$scratch;$si.Environment['TMP']=$scratch;$si.Environment['ETGM_TEST_TEMP_OUTPUT']='1'
            $pr=[Diagnostics.Process]::new();$pr.StartInfo=$si;if(!$pr.Start()){throw 'Could not start offline PowerShell'};$active.Add([pscustomobject]@{p=$p;pr=$pr;clock=[Diagnostics.Stopwatch]::StartNew();tout=$pr.StandardOutput.ReadToEndAsync();terr=$pr.StandardError.ReadToEndAsync()})
        }catch{Put-Result $p BLOCKED $null 0 $_.Exception.Message}
    }
    foreach($job in $active.ToArray()){$pr=$job.pr;$expired=!$pr.HasExited -and $job.clock.Elapsed.TotalSeconds -ge $TimeoutSeconds;if(!$pr.HasExited -and !$expired){continue}
        if($expired){$pr.Kill($true)};$pr.WaitForExit();$msg=($job.tout.GetAwaiter().GetResult()+" "+$job.terr.GetAwaiter().GetResult()).Trim();$s=if($expired){'TIMEOUT'}elseif($pr.ExitCode -eq 0){'PASS'}else{'FAIL'};if($msg.Length -gt 2800){$msg=$msg.Substring($msg.Length-2800)}
        Put-Result $job.p $s $pr.ExitCode $job.clock.ElapsedMilliseconds $msg;$pr.Dispose();[void]$active.Remove($job)
    }
    if($active.Count){Start-Sleep -Milliseconds 60}
}
}finally{foreach($job in $active){if(!$job.pr.HasExited){$job.pr.Kill($true);$job.pr.WaitForExit()};$job.pr.Dispose()}}
$results=@(foreach($p in $ordered){$rows[$p]});$counts=[ordered]@{};foreach($s in 'PASS','FAIL','TIMEOUT','MISSING','BLOCKED','NOT_RUN_FAILFAST'){$counts[$s]=@($results|Where-Object status -eq $s).Count}
$code=if($counts.PASS -eq $results.Count -and $results.Count){0}else{1}
Write-Host "SUMMARY $Suite $(($counts.GetEnumerator()|%{"$($_.Key)=$($_.Value)"}) -join ' ')";foreach($r in $reasons){Write-Host $r}
if($report){[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($report));$stream=[IO.File]::Open($report,[IO.FileMode]::CreateNew);try{$payload=[Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Depth 6 -InputObject ([ordered]@{schemaVersion=1;suite=$Suite;normalizedChangedPaths=$normalized;selectionReasons=@($reasons);selectedIds=@($ordered);results=$results;summary=$counts;exitCode=$code})));$stream.Write($payload,0,$payload.Length)}finally{$stream.Dispose()}}
exit $code
