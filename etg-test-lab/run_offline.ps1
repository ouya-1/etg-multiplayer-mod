#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Core','Affected','Full')][string]$Suite='Core',
    [string[]]$ChangedPaths=@(), [string[]]$Domain=@(),
    [ValidateRange(1,4)][int]$MaxParallel=4, [ValidateRange(1,86400)][int]$TimeoutSeconds=120,
    [switch]$FailFast,[string]$JsonOut='',[string]$GameRoot='', [switch]$ListOnly
)
$ErrorActionPreference='Stop'
$lab=$PSScriptRoot; $repo=Split-Path -Parent $lab
# GameRoot is accepted for dispatcher compatibility; offline suites never use an installation.
$domains=@('Networking','Session','World','Gameplay','Presentation','Diagnostics')
$deps=@{Networking=@('Networking','Session','World');Session=@('Session','Networking','World');World=@('World','Gameplay','Session','Networking');Gameplay=@('Gameplay','Presentation','Networking','World');Presentation=@('Presentation','Gameplay','World');Diagnostics=@('Diagnostics')}
$core=@('stage1_6_harmony_patch_inventory','stage6_16_build_source_discovery','opcode_reachability','protocol_revision_sync','packet_allocation','coin_packet_alloc','aliveset_contracts','version_badge','input_index_self','simple_packet_range','gc_pacer_disabled')|%{"contracts/test_$_.ps1"}
function Assert-PlainPath([string]$p){
    if ($p.StartsWith('\\')) { throw "Network paths are not offline inputs: $p" }
    for($v=$p;$v;$v=Split-Path -Parent $v){if((Test-Path -LiteralPath $v) -and ((Get-Item -Force -LiteralPath $v).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Reparse point not admitted: $v"}}
}
Assert-PlainPath $repo
if ($IsWindows -and [IO.DriveInfo]::new([IO.Path]::GetPathRoot($repo)).DriveType -eq [IO.DriveType]::Network) {
    throw 'The offline worktree must be on a local drive.'
}
function Set-OfflineGitEnvironment([Diagnostics.ProcessStartInfo]$si) {
    # Never let inherited paths silently select a different repository, index
    # or object store. Git may still use this checkout's own linked metadata.
    foreach($v in 'GIT_DIR','GIT_WORK_TREE','GIT_COMMON_DIR','GIT_INDEX_FILE','GIT_OBJECT_DIRECTORY',
        'GIT_ALTERNATE_OBJECT_DIRECTORIES','GIT_CONFIG_PARAMETERS') { [void]$si.Environment.Remove($v) }
    $si.Environment['GIT_NO_LAZY_FETCH']='1'
    $si.Environment['GIT_ALLOW_PROTOCOL']=''
    $si.Environment['GIT_OPTIONAL_LOCKS']='0'
    $si.Environment['GIT_TERMINAL_PROMPT']='0'
    # Also applies to read-only Git commands called by admitted child tests.
    $si.Environment['GIT_CONFIG_COUNT']='2'
    $si.Environment['GIT_CONFIG_KEY_0']='core.fsmonitor'
    $si.Environment['GIT_CONFIG_VALUE_0']='false'
    $si.Environment['GIT_CONFIG_KEY_1']='protocol.allow'
    $si.Environment['GIT_CONFIG_VALUE_1']='never'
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
                $marker=Join-Path $repo '.git'
                if (!(Test-Path -LiteralPath $marker)) { throw 'The offline worktree has no local Git entry.' }
                Assert-PlainPath $marker
                $si=[Diagnostics.ProcessStartInfo]::new();$si.FileName='git';$si.WorkingDirectory=$repo;$si.UseShellExecute=$false
                $si.RedirectStandardOutput=$true;$si.RedirectStandardError=$true;$si.StandardOutputEncoding=[Text.UTF8Encoding]::new($false,$true)
                Set-OfflineGitEnvironment $si
                # Git global options have to precede both diff and ls-files.
                foreach($v in (@('--no-pager','--no-optional-locks','--no-lazy-fetch','-c','core.fsmonitor=false','-c','protocol.allow=never',"--work-tree=$repo") + $arguments)){
                    $si.ArgumentList.Add($v)
                }
                $gp=[Diagnostics.Process]::Start($si)
                $cancel=[Threading.CancellationTokenSource]::new()
                $stdout=$stderr=$null
                try{
                    $stdout=$gp.StandardOutput;$stderr=$gp.StandardError
                    $outTask=$stdout.ReadToEndAsync();$errTask=$stderr.ReadToEndAsync()
                    $ready=[Threading.Tasks.Task]::WhenAll([Threading.Tasks.Task[]]@($gp.WaitForExitAsync(),$outTask,$errTask))
                    $limit=[Threading.Tasks.Task]::Delay(10000,$cancel.Token)
                    $winner=[Threading.Tasks.Task]::WhenAny([Threading.Tasks.Task[]]@($ready,$limit)).GetAwaiter().GetResult()
                    if (![object]::ReferenceEquals($winner,$ready)) {
                        if (!$gp.HasExited) { try { $gp.Kill($true) } catch { if (!$gp.HasExited) { throw } } }
                        throw 'Offline Git path discovery timed out.'
                    }
                    $ready.GetAwaiter().GetResult()
                    if ($gp.ExitCode -ne 0) { throw "Offline Git failed ($($gp.ExitCode)): $($errTask.GetAwaiter().GetResult())" }
                    $raw=$outTask.GetAwaiter().GetResult()
                    if ($raw.Length -and $raw[$raw.Length-1] -ne [char]0) { throw 'Git path discovery output was incomplete.' }
                    $raw.Split([char]0,[StringSplitOptions]::RemoveEmptyEntries)
                }finally{
                    $cancel.Cancel();$cancel.Dispose()
                    try { if ($stdout) { $stdout.Dispose() } } finally {
                        try { if ($stderr) { $stderr.Dispose() } } finally { $gp.Dispose() }
                    }
                }
            }
            # --no-renames reports both sides of a move; ls-files supplies untracked paths.
            $ChangedPaths=@((Read-LocalGitPaths @('diff','--no-renames','--no-ext-diff','--no-textconv','--name-only','-z','HEAD','--'));(Read-LocalGitPaths @('ls-files','--others','--exclude-standard','-z','--')))|Sort-Object -Unique
            if(!$ChangedPaths){$reasons.Add('Local tracked/untracked discovery verified clean: run Core')}
        }catch{$select.UnionWith([string[]]$domains);$reasons.Add('Local discovery unavailable: widened to all domains')}
    }
    foreach($p in $ChangedPaths){$p=$p.Replace('\','/').Trim();if(!$p -or [IO.Path]::IsPathRooted($p) -or ($p.Split('/') -contains '..')){throw "Invalid changed path: $p"};$p=$p -replace '^\./','';$normalized+=@($p)
        if($p -match '^(?:src|etg-test-lab/offline)/([^/]+)/' -and $deps.ContainsKey($Matches[1])){$ds=$deps[$Matches[1]];$select.UnionWith([string[]]$ds);$reasons.Add("$p => $($ds -join ',') + Core")}
        else{$select.UnionWith([string[]]$domains);$reasons.Add("$p is shared or unmapped: widened to all domains")}
        if($p -eq 'src/Presentation/EtgMultiplayerShadowPlayer.cs'){[void]$select.Add('Networking');$reasons.Add("$p => Networking (shadow beam)")}
        if($p -eq 'src/Networking/EtgMultiplayerMovingHazardWire.cs'){[void]$select.Add('Gameplay');$reasons.Add("$p => Gameplay (moving hazards)")}
        if($p -match '^src/.*/EtgMultiplayer(CacheCensus|AllocAttribution|AllocHooks|CurrencyAnnounceRuntime|CoinAnnounceRingRules|Currency|CoinNamespace|PersonalLootDedup|Combat)\.cs$'){
            [void]$select.Add('Diagnostics');$reasons.Add("$p => Diagnostics (allocation and cache reports)")
        }
    }
}
$report=$null
if($JsonOut){$outRoot=[IO.Path]::GetFullPath((Join-Path $lab 'runs/offline'));$report=if([IO.Path]::IsPathFullyQualified($JsonOut)){[IO.Path]::GetFullPath($JsonOut)}else{[IO.Path]::GetFullPath((Join-Path $outRoot $JsonOut))}
    if(!$report.StartsWith($outRoot+[IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or !$report.EndsWith('.json',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $report)){throw 'JsonOut must be a new .json under etg-test-lab/runs/offline'};Assert-PlainPath $report
}
$admissions=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$admissions.UnionWith([string[]]$core)
$paths=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$sources = @($normalized | Where-Object { $_ -match '^src/.+\.cs$' })
if ($sources.Count -and $select.Count -lt $domains.Count) {
    $indexTool = Join-Path $repo 'tools/test_input_index.ps1'
    Assert-PlainPath $indexTool
    . $indexTool
    $files = @($sources | Sort-Object -Unique | ForEach-Object { Join-Path $repo $_ })
    if ($files.Where({ ![IO.File]::Exists($_) }).Count) {
        $select.UnionWith([string[]]$domains)
        $reasons.Add('Removed or unavailable source: widened to all domains')
    } else {
        $index = New-TestInputIndex -SourceFiles $files
        $remaining = foreach ($domainName in $domains) { if (!$select.Contains($domainName)) { Join-Path $lab "offline/$domainName" } }
        foreach ($consumer in Get-TestInputConsumer -Index $index -TestDirectories $remaining) {
            [void]$paths.Add([IO.Path]::GetRelativePath($lab,$consumer).Replace('\','/'))
        }
        $reasons.Add("Additional source consumers: $($paths.Count)")
    }
}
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
if($ListOnly){return $ordered}
$q=[Collections.Generic.Queue[string]]::new();foreach($p in $ordered){$q.Enqueue($p)}
$rows=@{};$active=[Collections.Generic.List[object]]::new();$stop=$false

# Windows: keep DELETE access on the atomically created directory handle, but
# never share DELETE. Open every descendant relative to a pinned parent,
# without following reparse points, and delete by handle, not pathname.
$scratchInitFailure=$null
try { Add-Type -ErrorAction Stop -TypeDefinition @'
using System;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class EtgmOfflineScratch {
    const uint Read=0x81, Delete=0x10000, Sync=0x100000, ShareReadWrite=3, ShareAll=7;
    const uint Directory=0x10, Reparse=0x400, NoFollow=0x200000, OpenDirectory=0x2000000;
    [StructLayout(LayoutKind.Sequential)] struct Name { public ushort Length, MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)] struct Attr { public int Length; public IntPtr Root, Name; public uint Flags; public IntPtr SD, SQOS; }
    [StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr Status, Value; }
    [StructLayout(LayoutKind.Sequential)] struct FileInfo {
        public uint Attributes, C0,C1,A0,A1,W0,W1,Volume,Size0,Size1,Links,Index0,Index1;
    }
    [StructLayout(LayoutKind.Sequential)] struct JobInfo {
        public long User, Kernel, IntervalUser, IntervalKernel;
        public uint Faults, Total, Active, Exited;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint access,uint share,IntPtr sa,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool GetFileInformationByHandle(SafeFileHandle h,out FileInfo info);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool SetFileInformationByHandle(SafeFileHandle h,int kind,ref byte data,uint bytes);
    [DllImport("ntdll.dll")] static extern int NtCreateFile(out SafeFileHandle h,uint access,ref Attr attr,out Info io,IntPtr length,uint bits,uint share,uint disposition,uint options,IntPtr ea,uint eaLength);
    [DllImport("ntdll.dll")] static extern int RtlNtStatusToDosError(int status);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateJobObjectW(IntPtr attributes,string name);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr process);
    [DllImport("kernel32.dll", SetLastError=true)] static extern bool QueryInformationJobObject(SafeFileHandle job,int clazz,out JobInfo info,uint length,IntPtr returned);
    [DllImport("libc", SetLastError=true)] static extern int mkdir(string path,uint permissions);
    static Win32Exception Last() { return new Win32Exception(Marshal.GetLastWin32Error()); }
    static FileInfo Stat(SafeFileHandle h) {
        FileInfo s; if (!GetFileInformationByHandle(h,out s)) throw Last();
        if ((s.Attributes & Reparse)!=0) throw new IOException("Reparse point in private scratch.");
        return s;
    }
    static bool IsDirectory(FileInfo s) { return (s.Attributes & Directory)!=0; }
    static string Identity(FileInfo s) { return s.Volume + ":" + s.Index0 + ":" + s.Index1; }
    public static SafeFileHandle Pin(string path) {
        var h=CreateFileW(path,Read,ShareReadWrite,IntPtr.Zero,3,OpenDirectory|NoFollow,IntPtr.Zero);
        try { if(h.IsInvalid)throw Last(); if(!IsDirectory(Stat(h)))throw new IOException("TEMP ancestor is not a directory."); return h; }
        catch { h.Dispose(); throw; }
    }
    static SafeFileHandle Relative(SafeFileHandle parent,string leaf,uint disposition,uint access,uint share) {
        if (leaf.Length==0 || leaf=="." || leaf==".." || leaf.IndexOfAny(new[]{'\\','/',':'})>=0)
            throw new IOException("Not a simple relative scratch name.");
        IntPtr buffer=Marshal.StringToHGlobalUni(leaf), slot=IntPtr.Zero;
        try {
            var name=new Name { Length=checked((ushort)(leaf.Length*2)), MaximumLength=checked((ushort)((leaf.Length+1)*2)), Buffer=buffer };
            slot=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Name))); Marshal.StructureToPtr(name,slot,false);
            var attr=new Attr { Length=Marshal.SizeOf(typeof(Attr)), Root=parent.DangerousGetHandle(), Name=slot, Flags=0x40 };
            SafeFileHandle h; Info info;
            int status=NtCreateFile(out h,access|Sync,ref attr,out info,IntPtr.Zero,0,share,disposition,
                NoFollow|0x20|(disposition==2 ? 1u : 0u),IntPtr.Zero,0);
            GC.KeepAlive(parent);
            if(status<0){if(h!=null)h.Dispose();throw new Win32Exception(RtlNtStatusToDosError(status));}
            return h;
        } finally { if(slot!=IntPtr.Zero)Marshal.FreeHGlobal(slot); Marshal.FreeHGlobal(buffer); }
    }
    public static SafeFileHandle Create(SafeFileHandle parent,string leaf) { return Relative(parent,leaf,2,Read|Delete,ShareReadWrite); }
    public static void CreatePosix(string path) { if(mkdir(path,448)!=0)throw Last(); }
    public static SafeFileHandle AttachJob() {
        var h=CreateJobObjectW(IntPtr.Zero,null);
        try { if(h.IsInvalid || !AssignProcessToJobObject(h,GetCurrentProcess()))throw Last(); return h; }
        catch {h.Dispose();throw;}
    }
    public static bool OnlyRunner(SafeFileHandle job) {
        JobInfo info; if(!QueryInformationJobObject(job,1,out info,(uint)Marshal.SizeOf(typeof(JobInfo)),IntPtr.Zero))throw Last();
        return info.Active==1;
    }
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle h,int kind,IntPtr buffer,uint bytes);
    static IEnumerable<string> Names(SafeFileHandle parent) {
        const int bytes=65536, nameOffset=68; // FILE_FULL_DIR_INFO
        IntPtr buffer=Marshal.AllocHGlobal(bytes);
        try {
            int kind=15; // FileFullDirectoryRestartInfo, then continue the same handle.
            for(;;) {
                if(!GetFileInformationByHandleEx(parent,kind,buffer,bytes)) {
                    var err=Last(); if(err.NativeErrorCode==18)yield break; throw err;
                }
                kind=14;
                int offset=0;
                for(;;) {
                    if(offset<0 || offset>bytes-nameOffset)throw new IOException("Invalid scratch directory record.");
                    int next=Marshal.ReadInt32(buffer,offset);
                    int len=Marshal.ReadInt32(buffer,offset+60);
                    if(len<0 || (len&1)!=0 || len>bytes-offset-nameOffset ||
                       (next!=0 && (next<nameOffset+len || next>bytes-offset-nameOffset)))
                        throw new IOException("Invalid scratch directory name record.");
                    string leaf=Marshal.PtrToStringUni(IntPtr.Add(buffer,offset+nameOffset),len/2);
                    if(leaf!="." && leaf!="..")yield return leaf;
                    if(next==0)break;
                    offset+=next;
                }
            }
        } finally {Marshal.FreeHGlobal(buffer);}
    }
    static void Collect(SafeFileHandle parent,List<SafeFileHandle> plan) {
        foreach(string leaf in Names(parent)) {
            var h=Relative(parent,leaf,1,Read|Delete,ShareReadWrite);
            plan.Add(h);
            if(IsDirectory(Stat(h)))Collect(h,plan);
        }
    }
    static void DeleteByHandle(SafeFileHandle h) {
        Stat(h); byte yes=1; // FILE_DISPOSITION_INFO.DeleteFile is a one-byte BOOLEAN.
        if(!SetFileInformationByHandle(h,4,ref yes,1))throw Last();
    }
    public static void Remove(SafeFileHandle parent,SafeFileHandle created,string path) {
        var initial=Stat(created);
        using(var current=Relative(parent,Path.GetFileName(path),1,Read,ShareAll)) {
            var actual=Stat(current);
            if(!IsDirectory(initial) || !IsDirectory(actual) || Identity(initial)!=Identity(actual))
                throw new IOException("Scratch creation identity did not match.");
        }
        var plan=new List<SafeFileHandle>();
        try {
            Collect(created,plan); // Complete no-follow preflight before marking anything for deletion.
            for(int i=plan.Count-1;i>=0;--i){DeleteByHandle(plan[i]);plan[i].Dispose();}
            DeleteByHandle(created);
        } finally {foreach(var entry in plan)entry.Dispose();}
    }
}
'@
} catch { $scratchInitFailure=$_.Exception.Message }
$ownedScratch=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$tempRoot=$null
$tempPins=[Collections.Generic.List[Microsoft.Win32.SafeHandles.SafeFileHandle]]::new()
$processJob=$null
$jobAttempted=$false
function Assert-TempRoot {
    if($script:tempRoot){return}
    $root=[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
    if($root.StartsWith('\\') -or $root.StartsWith('//') -or
        ($IsWindows -and [IO.DriveInfo]::new([IO.Path]::GetPathRoot($root)).DriveType -eq [IO.DriveType]::Network)){
        throw "Network TEMP is not permitted: $root"
    }
    Assert-PlainPath $root
    if(![IO.Directory]::Exists($root)){throw "TEMP is not a directory: $root"}
    if($IsWindows){
        $parents=[Collections.Generic.Stack[string]]::new()
        for($v=$root;$v;$v=[IO.Directory]::GetParent($v).FullName){$parents.Push($v)}
        try{while($parents.Count){$tempPins.Add([EtgmOfflineScratch]::Pin($parents.Pop()))}}
        catch{foreach($pin in $tempPins){$pin.Dispose()};$tempPins.Clear();throw}
    }
    $script:tempRoot=$root
}
function New-OfflineCase {
    Assert-TempRoot
    $leaf='etgm-offline-'+[Guid]::NewGuid().ToString('N');$path=Join-Path $tempRoot $leaf
    $handle=$null
    if($IsWindows){$handle=[EtgmOfflineScratch]::Create($tempPins[$tempPins.Count-1],$leaf)}
    else{[EtgmOfflineScratch]::CreatePosix($path)}
    $case=[pscustomobject]@{path=$path;handle=$handle;process=$null;started=$false;exited=$false;stdout=$null;stderr=$null;cleanup=$null;timer=$null}
    $ownedScratch.Add($path,$case)
    return $case
}
function Close-OfflineProcess($case,[switch]$Final){
    if($case.timer){try{$case.timer.Cancel()}finally{$case.timer.Dispose();$case.timer=$null}}
    $process=$case.process
    if($null -eq $process){return}
    $release=!$case.started
    try{
        if($case.started -and !$case.exited){
            if(!$process.HasExited){
                try{$process.Kill($true)}catch{if(!$process.HasExited){throw}}
            }
            if($Final -and !$process.WaitForExit(5000)){throw 'Offline child termination was not confirmed'}
            if(!$process.HasExited){return} # Keep tracking for the final attempt.
            $case.exited=$true
        }
        $release=$true
    }finally{
        if($release -or $Final){
            try{
                # Reader handles accessed by the caller are not owned by Process.
                try{if($case.stdout){$case.stdout.Dispose()}}finally{if($case.stderr){$case.stderr.Dispose()}}
            }finally{
                try{$process.Dispose()}finally{$case.process=$null}
            }
        }
    }
}
function Close-OfflineCase($case,[switch]$Final){
    try{
        Close-OfflineProcess $case -Final:$Final
        if($case.started -and !$case.exited){return}
    }catch{
        if(!$Final -and $case.started -and !$case.exited){return}
        Write-Warning "Offline scratch retained at $($case.path): $($_.Exception.Message)" -WarningAction Continue
        try{if($case.handle){$case.handle.Dispose()}}finally{[void]$ownedScratch.Remove($case.path)}
        return
    }
    try{
        if(!$IsWindows -or ($case.started -and (!$processJob -or ![EtgmOfflineScratch]::OnlyRunner($processJob)))){
            if(!$Final){return}
            throw 'No handle-based cleanup or descendant-exit proof is available.'
        }
        $case.cleanup=$true
        [EtgmOfflineScratch]::Remove($tempPins[$tempPins.Count-1],$case.handle,$case.path)
    }catch{
        $case.cleanup=$true
        Write-Warning "Offline scratch retained at $($case.path): $($_.Exception.Message)" -WarningAction Continue
    }finally{
        # Outside the final pass an active descendant defers the entire case.
        # The early return above must not discard that case's creation handle.
        if($Final -or $null -ne $case.cleanup){
            try{if($case.handle){$case.handle.Dispose()}}finally{[void]$ownedScratch.Remove($case.path)}
        }
    }
}

function Put-Result($p,$s,$code,$duration,$detail){$rows[$p]=[ordered]@{id=$p;path="etg-test-lab/$p";domain=if($p.StartsWith('contracts/')){'Core'}else{$p.Split('/')[1]};status=$s;exitCode=$code;durationMs=$duration;detail=$detail};Write-Host "$s $p";if($s -notin 'PASS','NOT_RUN_FAILFAST'){$script:stop=$true;if($detail){Write-Host $detail}}}
try{
while($q.Count -or $active.Count){
    while($q.Count -and $active.Count -lt $MaxParallel){$p=$q.Dequeue();if($FailFast -and $stop){Put-Result $p NOT_RUN_FAILFAST $null 0 '';continue}
        $f=Join-Path $lab $p
        if(!(Test-Path -LiteralPath $f -PathType Leaf)){Put-Result $p MISSING $null 0 'Required offline case is missing';continue}
        $case=$null
        try{Assert-PlainPath $f
            if(!$admissions.Contains($p)){throw 'Not reviewed for offline execution'}
            if($scratchInitFailure){throw ('Offline scratch setup unavailable: '+$scratchInitFailure)}
            $bin=(Get-Process -Id $PID).Path
            if ($IsWindows -and !$jobAttempted) {
                $jobAttempted=$true
                try{$processJob=[EtgmOfflineScratch]::AttachJob()}
                catch{Write-Warning 'Offline scratch will be retained where descendant exit cannot be proved.' -WarningAction Continue}
            }
            $case=New-OfflineCase
            $scratch=$case.path
            $si=[Diagnostics.ProcessStartInfo]::new();$si.FileName=$bin;$si.WorkingDirectory=$repo;$si.UseShellExecute=$false;$si.RedirectStandardOutput=$true;$si.RedirectStandardError=$true
            foreach($v in '-NoProfile','-NonInteractive','-File',$f){$si.ArgumentList.Add($v)}
            $si.Environment['TEMP']=$scratch;$si.Environment['TMP']=$scratch;$si.Environment['ETGM_TEST_TEMP_OUTPUT']='1'
            Set-OfflineGitEnvironment $si
            $pr=[Diagnostics.Process]::new();$case.process=$pr;$pr.StartInfo=$si
            $clock=[Diagnostics.Stopwatch]::StartNew()
            $case.started=$pr.Start()
            if(!$case.started){throw 'Could not start offline PowerShell'}
            $case.stdout=$pr.StandardOutput;$case.stderr=$pr.StandardError
            $tout=$case.stdout.ReadToEndAsync();$terr=$case.stderr.ReadToEndAsync()
            $drained=[Threading.Tasks.Task]::WhenAll([Threading.Tasks.Task[]]@($pr.WaitForExitAsync(),$tout,$terr))
            $remaining=[Math]::Max(0,$TimeoutSeconds*1000-$clock.ElapsedMilliseconds)
            $case.timer=[Threading.CancellationTokenSource]::new()
            $deadline=[Threading.Tasks.Task]::Delay([TimeSpan]::FromMilliseconds($remaining),$case.timer.Token)
            $decision=[Threading.Tasks.Task]::WhenAny([Threading.Tasks.Task[]]@($deadline,$drained))
            $active.Add([pscustomobject]@{p=$p;pr=$pr;case=$case;clock=$clock;tout=$tout;terr=$terr;drained=$drained;decision=$decision})
        }catch{
            $detail=$_.Exception.Message
            if($null -ne $case){Close-OfflineCase $case}
            Put-Result $p BLOCKED $null 0 $detail
        }
    }
    foreach($job in $active.ToArray()){
        if(!$job.decision.IsCompleted){continue}
        $pr=$job.pr;$case=$job.case;$msg='';$exitCode=$null
        try{
            $timedOut=![object]::ReferenceEquals($job.decision.GetAwaiter().GetResult(),$job.drained)
            if($pr.HasExited){$case.exited=$true;$exitCode=$pr.ExitCode}
            if($timedOut){
                $status='TIMEOUT'
                $msg='Offline deadline expired before process exit and redirected output completed.'
            }else{
                $job.drained.GetAwaiter().GetResult()
                $case.exited=$true;$exitCode=$pr.ExitCode
                $msg=($job.tout.GetAwaiter().GetResult()+"`n"+$job.terr.GetAwaiter().GetResult()).Trim()
                $status=if($exitCode -ne 0){'FAIL'}elseif($msg -match '(?im)^\s*(?:SKIP(?:PED)?|BLOCKED|NOT[_ ]RUN)(?=[:\s]|$)'){'BLOCKED'}else{'PASS'}
            }
        }catch{
            $msg=$_.Exception.Message
            $status=if($null -ne $exitCode -and $exitCode -ne 0){'FAIL'}else{'BLOCKED'}
        }
        if($msg.Length -gt 2800){$msg=$msg.Substring($msg.Length-2800)}
        Put-Result $job.p $status $exitCode $job.clock.ElapsedMilliseconds $msg
        Close-OfflineCase $case
        [void]$active.Remove($job)
    }
    if($active.Count){Start-Sleep -Milliseconds 60}
}
}finally{
    # Snapshot the values: successful cleanup removes its own tracked entry.
    foreach($case in @($ownedScratch.Values)){Close-OfflineCase $case -Final}
    foreach($pin in $tempPins){$pin.Dispose()}
    if($processJob){$processJob.Dispose()}
}
$results=@(foreach($p in $ordered){$rows[$p]});$counts=[ordered]@{};foreach($s in 'PASS','FAIL','TIMEOUT','MISSING','BLOCKED','NOT_RUN_FAILFAST'){$counts[$s]=@($results|Where-Object status -eq $s).Count}
$code=if($counts.PASS -eq $results.Count -and $results.Count){0}else{1}
Write-Host "SUMMARY $Suite $(($counts.GetEnumerator()|%{"$($_.Key)=$($_.Value)"}) -join ' ')";foreach($r in $reasons){Write-Host $r}
if($report){[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($report));$stream=[IO.File]::Open($report,[IO.FileMode]::CreateNew);try{$payload=[Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Depth 6 -InputObject ([ordered]@{schemaVersion=1;suite=$Suite;normalizedChangedPaths=$normalized;selectionReasons=@($reasons);selectedIds=@($ordered);results=$results;summary=$counts;exitCode=$code})));$stream.Write($payload,0,$payload.Length)}finally{$stream.Dispose()}}
exit $code
