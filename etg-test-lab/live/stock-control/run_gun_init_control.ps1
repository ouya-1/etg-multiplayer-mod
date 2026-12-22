# Requires PowerShell 7 on Windows. Default: compile only. -Run starts ONE game.
# Stock assemblies plus a diagnostic plugin and the lab's save-path preloader; not pure stock.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$GameRoot, [switch]$Run, [string]$ModEvidence, [string]$TrustedMirrorManifest,
      [ValidateRange(30,1800)][int]$TimeoutSec=240)
$ErrorActionPreference='Stop'
function PhysicalPath([string]$p) {
    if (!('StockCanonicalPath' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
public static class StockCanonicalPath {
    [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string p,uint access,uint share,IntPtr sa,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder path,uint n,uint flags);
    public static string Resolve(string path) {
        using(var h=CreateFile(path,0,7,IntPtr.Zero,3,0x02000000,IntPtr.Zero)) {
            if(h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            var b=new StringBuilder(32768);
            uint n=GetFinalPathNameByHandle(h,b,(uint)b.Capacity,0);
            if(n==0 || n>=(uint)b.Capacity) throw new Win32Exception(Marshal.GetLastWin32Error());
            string s=b.ToString();
            if(!s.StartsWith(@"\\?\",StringComparison.Ordinal) || s.Length<7 || s[5]!=':')
                throw new InvalidOperationException("Not a local DOS volume");
            return s.Substring(4);
        }
    }
}
'@
    }
    [StockCanonicalPath]::Resolve($p)
}
function LocalPath([string]$p) {
    $p=[IO.Path]::GetFullPath($p)
    if ($p -notmatch '^[A-Za-z]:\\' -or $p.Substring(2).Contains(':')) { throw "Not a local path: $p" }
    $p=[IO.Path]::TrimEndingDirectorySeparator($p)
    for ($q=$p;$q;$q=[IO.Path]::GetDirectoryName($q)) {
        if ((Test-Path -LiteralPath $q) -and ((Get-Item -Force -LiteralPath $q).Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Reparse point: $q"}
    }
    if (Test-Path -LiteralPath $p) {
        $pathInfo=Resolve-Path -LiteralPath $p -ErrorAction Stop
        if ($pathInfo.Provider.Name -ne 'FileSystem') {throw 'Expected filesystem path'}
        $p=[IO.Path]::TrimEndingDirectorySeparator((PhysicalPath $pathInfo.ProviderPath))
    }
    $p
}
function Inside([string]$child,[string]$parent) {
    $cmp=[StringComparison]::OrdinalIgnoreCase
    return $child.Equals($parent,$cmp) -or $child.StartsWith($parent.TrimEnd('\')+'\',$cmp)
}
function AssertSeparate([string]$root,[string]$tmp) {
    foreach ($dir in $root,$tmp) {if (!(Test-Path -LiteralPath $dir -PathType Container)){throw "Missing directory: $dir"}}
    $root=LocalPath $root; $tmp=LocalPath $tmp
    if ((Inside $tmp $root) -or (Inside $root $tmp) -or $tmp -match '\\(steam|steamapps|userdata|locallow|saved games|dodge ?roll|enter the gungeon)(\\|$)') {
        throw 'TEMP must be outside the installation.'
    }
}
function CheckTree([string]$p) {
    $null=LocalPath $p
    if (Get-ChildItem -LiteralPath $p -Recurse -Force -Attributes ReparsePoint | Select-Object -First 1) {throw "Reparse point in $p"}
}
# A file list generated from this same installation is not independent provenance.
# The supplied trusted JSON maps relative paths below game/ and single/BepInEx/core/
# to SHA-256 from a known clean, matching game + loader distribution.
function ConfirmPinnedPayload([string]$out,[string]$hostDir,[string]$b,[string]$manifest) {
    if (!$manifest){throw 'Live control requires a trusted matching clean mirror SHA-256 manifest.'}
    $pins=Get-Content -Raw -LiteralPath (LocalPath $manifest) | ConvertFrom-Json -AsHashtable
    if ($pins -isnot [Collections.IDictionary] -or !$pins.Count){throw 'Invalid mirror manifest'}
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($f in Get-ChildItem -LiteralPath $hostDir,"$b\core" -File -Recurse -Force) {
        $rel=[IO.Path]::GetRelativePath($out,$f.FullName).Replace('\','/')
        if ($rel -ceq 'game/doorstop_config.ini') {continue} # exact file just generated below
        if ((!$seen.Add($rel)) -or $pins[$rel] -notmatch '^[a-fA-F0-9]{64}$' -or
            (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash -ine $pins[$rel]) {throw "Not independently pinned: $rel"}
    }
    if ($pins.Count -ne $seen.Count){throw 'Missing or duplicate mirror entries'}
}
function ConfirmMirror([string]$out,[string]$rt,[string]$hostDir,[string]$b) {
    CheckTree $out
    foreach ($dir in $rt,$hostDir,$b) {
        if (!(Inside (LocalPath $dir) (LocalPath $out))) {throw "Escaped mirror: $dir"}
    }
    foreach ($pair in @(@("$b\plugins",'GunInitControl.dll'),@("$b\patchers",'ProbeSaveIsolationPatcher.dll'))) {
        $items=@(Get-ChildItem -LiteralPath $pair[0] -Force)
        if ($items.Count -ne 1 -or $items[0].PSIsContainer -or $items[0].Name -cne $pair[1]) {throw "Unexpected payload in $($pair[0])"}
    }
    $coreNames=@('0Harmony','0Harmony20','BepInEx','BepInEx.Harmony','BepInEx.Preloader','HarmonyXInterop','Mono.Cecil','Mono.Cecil.Mdb','Mono.Cecil.Pdb','Mono.Cecil.Rocks','MonoMod.RuntimeDetour','MonoMod.Utils')
    foreach ($f in (Get-ChildItem -LiteralPath $rt,$hostDir -File -Recurse -Force)) {
        if ($f.Name -match 'EtgMultiplayer|ETGM[._-]|RuntimeDiffProbe|ScanDriver|SweepDriver|GenerationProbe') {throw "Forbidden mirror file: $($f.FullName)"}
        if ($f.Extension -notin '.dll','.exe'){continue}
        $asm=$null
        try {$asm=[Reflection.AssemblyName]::GetAssemblyName($f.FullName).Name} catch [BadImageFormatException] {}
        if ($asm -match 'EtgMultiplayer|ETGM[._-]|RuntimeDiffProbe|ScanDriver|SweepDriver|GenerationProbe') {throw "Forbidden mirror assembly: $asm"}
        if ((Inside $f.FullName "$b\core") -and ($asm -notin $coreNames -or $asm -ine $f.BaseName)) {throw "Unapproved loader binary: $($f.FullName)"}
        if ($f.DirectoryName -in "$b\plugins","$b\patchers" -and $asm -ine $f.BaseName) {throw 'Fixture binary identity mismatch'}
    }
}
$GameRoot=LocalPath $GameRoot
$temp=LocalPath $env:TEMP
AssertSeparate $GameRoot $temp
$exe=Join-Path $GameRoot EtG.exe
$core=Join-Path $GameRoot 'BepInEx\core'
$m=Join-Path $GameRoot 'EtG_Data\Managed'
$lab=Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
foreach ($p in $exe,$csc,"$core\BepInEx.Preloader.dll","$core\BepInEx.dll","$core\Mono.Cecil.dll","$m\Assembly-CSharp.dll") { $null=LocalPath $p; if (!(Test-Path -LiteralPath $p -PathType Leaf)){throw "Missing: $p"} }
if ([Diagnostics.Process]::GetProcessesByName('EtG').Length) {throw 'EtG already running; left untouched.'}
$lock=[IO.File]::Open((LocalPath (Join-Path $temp 'etg-test-lab.lock')),'OpenOrCreate','ReadWrite','None')
$owner=$null
try {
    $out=Join-Path $temp ('etg-stock-'+[Guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $out
    $rt=Join-Path $out 'single'
    $b=Join-Path $rt 'BepInEx'
    $null=New-Item -ItemType Directory -Path "$b\plugins","$b\patchers","$b\config","$rt\save","$rt\save-legacy","$out\bin"
    $refs=@("$m\mscorlib.dll","$m\System.dll","$m\System.Core.dll")
    if ($Run -and !$TrustedMirrorManifest){throw 'Live control requires a clean SHA-256 mirror manifest.'}
    $base=@('/nologo','/noconfig','/nostdlib+','/langversion:5','/target:library')
    $deps=$refs+@("$m\UnityEngine.dll","$m\UnityEngine.CoreModule.dll","$m\Assembly-CSharp.dll","$m\Assembly-CSharp-firstpass.dll","$core\BepInEx.dll")
    $args1=@($deps|ForEach-Object {"/r:$_"})
    & $csc @base @args1 "/out:$b\plugins\GunInitControl.dll" "$PSScriptRoot\GunInitControl.cs"
    if ($LASTEXITCODE) {throw "GunInitControl csc exit $LASTEXITCODE"}
    $args2=@(($refs+@("$core\Mono.Cecil.dll"))|ForEach-Object {"/r:$_"})
    & $csc @base @args2 "/out:$b\patchers\ProbeSaveIsolationPatcher.dll" "$lab\probes\ProbeSaveIsolationPatcher.cs"
    if ($LASTEXITCODE) {throw "Isolation patcher csc exit $LASTEXITCODE"}
    & $csc /nologo /langversion:5 /target:library "/out:$out\bin\OwnedDesktop.dll" "$lab\probes\ProbeBackgroundDesktop.cs"
    if ($LASTEXITCODE) {throw "Owned desktop csc exit $LASTEXITCODE"}
    Write-Output "Isolated output: $out"
    if (!$Run) {Write-Output 'BUILD ONLY; live control NOT_RUN'; return}
    # Never start a formal installation directly. Clone stock data/loader into a new runtime.
    foreach ($d in (Join-Path $GameRoot 'EtG_Data'),$core) {CheckTree $d}
    $hostDir=Join-Path $out 'game'
    $null=New-Item -ItemType Directory -Path $hostDir
    foreach ($name in 'EtG.exe','winhttp.dll') {
        $path=LocalPath (Join-Path $GameRoot $name)
        Copy-Item -LiteralPath $path -Destination $hostDir
    }
    foreach ($name in 'UnityPlayer.dll','steam_api.dll','steam_api64.dll') {
        $path=LocalPath (Join-Path $GameRoot $name)
        if (Test-Path -LiteralPath $path) {Copy-Item -LiteralPath $path -Destination $hostDir}
    }
    Copy-Item -LiteralPath (Join-Path $GameRoot 'EtG_Data') -Destination "$hostDir\EtG_Data" -Recurse
    Copy-Item -LiteralPath $core -Destination "$b\core" -Recurse
    [IO.File]::WriteAllText("$rt\generation-probe-owned.txt",$out)
    $target="$b\core\BepInEx.Preloader.dll"
    [IO.File]::WriteAllText("$hostDir\doorstop_config.ini","[UnityDoorstop]"+[Environment]::NewLine+"enabled=true"+[Environment]::NewLine+"targetAssembly=$target"+[Environment]::NewLine+"[General]"+[Environment]::NewLine+"enabled=true"+[Environment]::NewLine+"target_assembly=$target"+[Environment]::NewLine)
    Add-Type -Path "$out\bin\OwnedDesktop.dll"
    # The exact job handle (not a PID/name) covers even short-lived/detached descendants.
    # Inspect the helper contract before any launch; fail closed if its implementation changes.
    $jobField=[ProbeBackgroundDesktop].GetField('job',[Reflection.BindingFlags]'Instance,NonPublic')
    if (!$jobField -or $jobField.FieldType -ne [IntPtr]) {throw 'Owned job handle unavailable'}
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class GunControlJob {
    [StructLayout(LayoutKind.Sequential)] struct Accounting {
        public long user,kernel,periodUser,periodKernel;
        public uint faults,total,active,terminated;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool QueryInformationJobObject(IntPtr job,int kind,out Accounting info,int size,IntPtr ret);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool TerminateJobObject(IntPtr job,uint exitCode);
    public static uint Active(IntPtr job) {
        Accounting a;
        if(job==IntPtr.Zero || !QueryInformationJobObject(job,1,out a,Marshal.SizeOf(typeof(Accounting)),IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return a.active;
    }
    public static void Stop(IntPtr job) {
        if(!TerminateJobObject(job,1)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
}
'@
    ConfirmMirror $out $rt $hostDir $b
    ConfirmPinnedPayload $out $hostDir $b $TrustedMirrorManifest
    $old=$env:ETG_STOCK_RT
    try {
        $env:ETG_STOCK_RT=$rt
        if ([Diagnostics.Process]::GetProcessesByName('EtG').Length) {throw 'EtG started during setup; left untouched.'}
        $quote=[char]34
        $a="-screen-fullscreen 0 --doorstop-enable true --doorstop-target $quote$target$quote -etgm-probe-save-dir $quote$rt\save$quote -logFile $quote$rt\unity.log$quote"
        $owner=[ProbeBackgroundDesktop]::Start("$hostDir\EtG.exe",$a,$hostDir)
        if (!$owner.Process.WaitForExit($TimeoutSec*1000)) {throw 'Owned EtG timeout.'}
        if ($owner.Process.ExitCode -ne 0) {throw "Owned EtG exit $($owner.Process.ExitCode)"}
    } finally {
        $env:ETG_STOCK_RT=$old
        if ($owner) {
            try {
                $jobHandle=$jobField.GetValue($owner)
                if ([GunControlJob]::Active($jobHandle)) {[GunControlJob]::Stop($jobHandle)}
                $w=[Diagnostics.Stopwatch]::StartNew()
                do {$res=[GunControlJob]::Active($jobHandle); if (!$res){break}; Start-Sleep -Milliseconds 100} while ($w.ElapsedMilliseconds -lt 5000)
                Write-Output "Owned job residual=$res"
                if ($res) {throw 'Residual processes in the owned job'}
            } finally {$owner.Dispose()}
        }
    }
    if (!(Test-Path -LiteralPath "$rt\contrast.json")) {throw "No complete evidence: inspect $rt"}
    $evidence=@("$rt\contrast.json")
    if ($ModEvidence) {$evidence+=LocalPath $ModEvidence}
    & python -S -B "$lab\sweep\test_stock_init_contrast.py" @evidence
    if ($LASTEXITCODE) {throw "Inconclusive/invalid contrast; see $rt"}
} finally { $lock.Dispose() }
