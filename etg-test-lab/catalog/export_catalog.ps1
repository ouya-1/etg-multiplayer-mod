#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$GameRoot = '',
    [string]$OutDir = '',
    [ValidateRange(1,3600)][int]$TimeoutSec = 90
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Full([string]$Path) {
    [IO.Path]::GetFullPath($Path, $PWD.ProviderPath).TrimEnd('\')
}
function Assert-Local([string]$Path) {
    if ($Path -notmatch '^[A-Za-z]:\\' -or
        $Path -match '(?i)\\(\.codex|userdata|steamcloud|remote)(\\|$)') {
        throw "不允许的路径: $Path"
    }
    for ($p = $Path; $p; $p = [IO.Path]::GetDirectoryName($p)) {
        if ((Test-Path -LiteralPath $p) -and
            ([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint)) {
            throw "不允许重解析点: $p"
        }
    }
}
function Need-File([string]$Path) {
    Assert-Local $Path
    if (-not [IO.File]::Exists($Path)) { throw "缺少必要文件: $Path" }
}
function Copy-PlainTree([string]$From, [string]$To) {
    Assert-Local $From
    if (-not [IO.Directory]::Exists($From)) { throw "缺少目录: $From" }
    $null = [IO.Directory]::CreateDirectory($To)
    foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($From)) {
        $attr = [IO.File]::GetAttributes($entry)
        if ($attr -band [IO.FileAttributes]::ReparsePoint) { throw "拒绝复制链接: $entry" }
        $dst = Join-Path $To ([IO.Path]::GetFileName($entry))
        if ($attr -band [IO.FileAttributes]::Directory) { Copy-PlainTree $entry $dst }
        else { [IO.File]::Copy($entry, $dst, $false) }
    }
}
function Load-MemoryAssembly([string]$Path) {
    $s = [IO.MemoryStream]::new([IO.File]::ReadAllBytes($Path))
    try { $null = [Runtime.Loader.AssemblyLoadContext]::Default.LoadFromStream($s) }
    finally { $s.Dispose() }
}
function Etg-Count {
    $ps = [Diagnostics.Process]::GetProcessesByName('EtG')
    try { return $ps.Length }
    finally { foreach ($p in $ps) { $p.Dispose() } }
}
function Compile-Library([string]$Source,[string]$Target,[string[]]$Refs,[switch]$Framework) {
    Need-File $Source
    $opts = @('/nologo','/noconfig','/utf8output','/langversion:5',
              '/debug-','/target:library',"/out:$Target")
    if (-not $Framework) { $opts += '/nostdlib+' }
    foreach ($r in $Refs) { Need-File $r; $opts += "/r:$r" }
    & $csc @opts $Source
    if ($LASTEXITCODE -ne 0 -or -not [IO.File]::Exists($Target)) {
        throw "编译失败: $Source"
    }
}

if (-not $IsWindows) { throw '需要 Windows 上的 PowerShell 7。' }
$oldOut = $env:ETG_LAB_CATALOG_OUT
$oldDone = $env:ETG_LAB_CATALOG_DONE
$lock = $owner = $work = $null
$code = 2
$success = $false
$residual = $null
try {
    if (-not $GameRoot) {
        $GameRoot = if ($env:ETG_GAME_ROOT) { $env:ETG_GAME_ROOT }
                    else { Join-Path $PSScriptRoot '..\..\..' }
    }
    if (-not $OutDir) { $OutDir = $PSScriptRoot }
    $GameRoot = Full $GameRoot
    $OutDir = Full $OutDir
    $lab = Full $PSScriptRoot
    $tempBase = Full $env:TEMP
    foreach ($p in @($GameRoot,$OutDir,$lab,$tempBase)) { Assert-Local $p }
    $cmp = [StringComparison]::OrdinalIgnoreCase
    if ($tempBase -match '(?i)\\(Steam|steamapps)(\\|$)' -or
        $tempBase.Equals($GameRoot,$cmp) -or $tempBase.StartsWith($GameRoot + '\',$cmp)) {
        throw 'TEMP 必须位于游戏和 Steam 目录之外。'
    }
    if (($OutDir.Equals($GameRoot,$cmp) -or $OutDir.StartsWith($GameRoot + '\',$cmp)) -and
        -not ($OutDir.Equals($lab,$cmp) -or $OutDir.StartsWith($lab + '\',$cmp))) {
        throw '游戏安装目录下仅允许向实验室目录写出产物。'
    }
    if ($OutDir -match '(?i)\\BepInEx(\\|$)') { throw '禁止向 BepInEx 目录写产物。' }

    $managed = Join-Path $GameRoot 'EtG_Data\Managed'
    $core = Join-Path $GameRoot 'BepInEx\core'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $source = Join-Path $lab 'CatalogExporterPlugin.cs'
    $summary = Join-Path $lab 'summarize_catalog.py'
    $modRoot = Split-Path -Parent (Split-Path -Parent $lab)
    $desktopSource = Join-Path $modRoot 'etg-test-lab\probes\ProbeBackgroundDesktop.cs'
    $patchSource = Join-Path $modRoot 'etg-test-lab\probes\ProbeSaveIsolationPatcher.cs'
    foreach ($f in @($csc,$source,$summary,$desktopSource,$patchSource,
          "$GameRoot\EtG.exe","$GameRoot\winhttp.dll","$managed\Assembly-CSharp.dll",
          "$core\Mono.Cecil.dll","$core\BepInEx.Preloader.dll","$core\BepInEx.dll","$core\0Harmony.dll")) {
        Need-File $f
    }
    $python = (Get-Command python -CommandType Application -ErrorAction Stop).Source
    $lockPath = Join-Path $tempBase 'etg_test_lab_duo.lock'
    Assert-Local $lockPath
    $lock = [IO.FileStream]::new($lockPath,[IO.FileMode]::OpenOrCreate,
        [IO.FileAccess]::ReadWrite,[IO.FileShare]::None,4096,[IO.FileOptions]::DeleteOnClose)
    if ((Etg-Count) -ne 0) { throw '已有 EtG 进程，拒绝启动。' }

    $work = Join-Path $tempBase ('etg-catalog-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $work
    $rt = Join-Path $work 'runtime'
    $bin = Join-Path $work 'bin'
    $bep = Join-Path $rt 'BepInEx'
    $save = Join-Path $rt 'save'
    $legacy = Join-Path $rt 'save-legacy'
    foreach ($d in @($bin,$rt,$save,$legacy,"$bep\plugins","$bep\patchers","$bep\config")) {
        $null = [IO.Directory]::CreateDirectory($d)
    }
    [IO.File]::WriteAllText("$work\lab-owned.txt",$work)
    [IO.File]::WriteAllText("$rt\generation-probe-owned.txt",$work)

    Copy-PlainTree "$GameRoot\EtG_Data" "$rt\EtG_Data"
    Copy-PlainTree $core "$bep\core"
    foreach ($name in @('EtG.exe','EtG.exe.config','UnityPlayer.dll','winhttp.dll',
          'steam_api.dll','steam_api64.dll','UnityCrashHandler32.exe','UnityCrashHandler64.exe')) {
        $src = Join-Path $GameRoot $name
        if ([IO.File]::Exists($src)) {
            Need-File $src
            [IO.File]::Copy($src,(Join-Path $rt $name),$false)
        }
    }
    foreach ($name in @('MonoBleedingEdge','Mono')) {
        $src = Join-Path $GameRoot $name
        if ([IO.Directory]::Exists($src)) { Copy-PlainTree $src (Join-Path $rt $name) }
    }

    $baseRefs = @("$managed\mscorlib.dll","$managed\System.dll","$managed\System.Core.dll")
    $pluginRefs = $baseRefs + @("$managed\UnityEngine.dll","$managed\Assembly-CSharp.dll",
                                "$core\BepInEx.dll","$core\0Harmony.dll")
    foreach ($r in @("$managed\UnityEngine.CoreModule.dll","$managed\Assembly-CSharp-firstpass.dll")) {
        if ([IO.File]::Exists($r)) { $pluginRefs += $r }
    }
    $pluginDll = "$bep\plugins\CatalogExporterPlugin.dll"
    $patchDll = "$bep\patchers\ProbeSaveIsolationPatcher.dll"
    $desktopDll = "$bin\ProbeBackgroundDesktop.dll"
    Compile-Library $source $pluginDll $pluginRefs
    Compile-Library $desktopSource $desktopDll @(
        "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\System.dll") -Framework
    Compile-Library $patchSource $patchDll ($baseRefs + @("$core\Mono.Cecil.dll"))

    foreach ($typeName in @('ProbeBackgroundDesktop','ProbeSaveIsolationPatcher','Mono.Cecil.AssemblyDefinition')) {
        if ($typeName -as [type]) { throw "已有同名程序集，请用新的 pwsh -NoProfile 运行: $typeName" }
    }
    Load-MemoryAssembly "$bep\core\Mono.Cecil.dll"
    Load-MemoryAssembly $patchDll
    Load-MemoryAssembly $desktopDll

    # 先在临时副本固化存档路径，避免 Doorstop 未加载时走原存档路径。
    $asmPath = "$rt\EtG_Data\Managed\Assembly-CSharp.dll"
    $patched = "$bin\Assembly-CSharp.dll"
    $resolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
    $resolver.AddSearchDirectory("$rt\EtG_Data\Managed")
    $rp = [Mono.Cecil.ReaderParameters]::new()
    $rp.AssemblyResolver = $resolver
    $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($asmPath, $rp)
    try {
        [ProbeSaveIsolationPatcher]::Apply($asm,$rt)
        $asm.Write($patched)
    } finally { $asm.Dispose(); $resolver.Dispose() }
    $check = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($patched)
    try {
        $types = @($check.MainModule.Types | Where-Object Name -eq 'SaveManager')
        if ($types.Count -ne 1) { throw 'SaveManager 不唯一。' }
        $ctors = @($types[0].Methods | Where-Object Name -eq '.cctor')
        if ($ctors.Count -ne 1) { throw 'SaveManager 初始化器不唯一。' }
        foreach ($field in @('SavePath','OldSavePath')) {
            $expected = if ($field -eq 'SavePath') { $save } else { $legacy }
            $writes = @($ctors[0].Body.Instructions | Where-Object {
                $_.OpCode.Name -eq 'stsfld' -and $_.Operand.Name -eq $field
            })
            if ($writes.Count -ne 1 -or $writes[0].Previous.OpCode.Name -ne 'ldstr' -or
                $writes[0].Previous.Operand -cne $expected) {
                throw "存档隔离预检失败: $field"
            }
        }
    } finally { $check.Dispose() }
    [IO.File]::SetAttributes($asmPath,[IO.FileAttributes]::Normal)
    [IO.File]::Copy($patched,$asmPath,$true)
    if ((Get-FileHash -LiteralPath $patched).Hash -ne (Get-FileHash -LiteralPath $asmPath).Hash) {
        throw '临时程序集校验失败。'
    }

    $raw = "$rt\catalog_raw.json"
    $done = "$rt\catalog.done"
    $env:ETG_LAB_CATALOG_OUT = $raw
    $env:ETG_LAB_CATALOG_DONE = $done
    if ((Etg-Count) -ne 0) { throw '启动前检测到其他 EtG 会话。' }
    $launchArgs = '-batchmode -nographics --doorstop-enable true --doorstop-target "{0}" -etgm-probe-save-dir "{1}" -logFile "{2}"' -f
        "$bep\core\BepInEx.Preloader.dll",$save,"$rt\unity.log"
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $owner = [ProbeBackgroundDesktop]::Start("$rt\EtG.exe",$launchArgs,$rt)
    while ($clock.Elapsed.TotalSeconds -lt $TimeoutSec) {
        if ([IO.File]::Exists("$rt\save-preloader-failure.txt")) { throw '存档隔离预加载失败。' }
        if ([IO.File]::Exists($done)) {
            $status = [IO.File]::ReadAllText($done).Trim()
            if ($status -match '^ERR') { throw "导出器失败: $status" }
            if ($status -ceq 'OK') { break }
        }
        if ($owner.Process.HasExited) { break }
        Start-Sleep -Milliseconds 200
    }
    if (-not [IO.File]::Exists($done) -or [IO.File]::ReadAllText($done).Trim() -cne 'OK') {
        throw '导出超时或缺少成功标记。'
    }
    $remaining = [Math]::Max(0,[int](1000 * ($TimeoutSec - $clock.Elapsed.TotalSeconds)))
    if (-not $owner.Process.WaitForExit($remaining)) { throw '导出完成但游戏未按时退出。' }
    if ($owner.Process.ExitCode -ne 0) { throw "游戏退出异常: $($owner.Process.ExitCode)" }
    $owner.Dispose()
    $owner = $null
    if ((Etg-Count) -ne 0) { throw '游戏残留，拒绝发布结果。' }

    foreach ($name in @('save-preloader.txt','save-patch.txt')) {
        Need-File "$rt\$name"
        if ([IO.File]::ReadAllText("$rt\$name").Trim() -ine $save) { throw "隔离标记不符: $name" }
    }
    Need-File $raw
    & $python -I -S -B $summary --raw $raw --out-json "$bin\catalog.json" --out-md "$bin\catalog_summary.md"
    if ($LASTEXITCODE -ne 0) { throw '目录汇总失败。' }
    $null = [IO.Directory]::CreateDirectory($OutDir)
    foreach ($name in @('catalog_raw.json','catalog.json','catalog_summary.md')) {
        $from = if ($name -eq 'catalog_raw.json') { $raw } else { Join-Path $bin $name }
        $to = Join-Path $OutDir $name
        Assert-Local $to
        $stage = Join-Path $OutDir ('.catalog-' + [guid]::NewGuid().ToString('N'))
        try {
            [IO.File]::Copy($from,$stage,$false)
            [IO.File]::Move($stage,$to,$true)
        } finally {
            if ([IO.File]::Exists($stage)) { [IO.File]::Delete($stage) }
        }
    }
    $success = $true
    $code = 0
    Write-Output "CATALOG_OUT=$OutDir"
} catch {
    Write-Error -Message $_.Exception.Message -ErrorAction Continue
} finally {
    try { if ($null -ne $owner) { $owner.Dispose() } }
    catch { $code = 2; Write-Warning $_.Exception.Message }
    try {
        $residual = Etg-Count
        Write-Output "RESIDUAL_ETG=$residual"
        if ($residual -ne 0) { $code = 2 }
    } catch {
        $code = 2
        Write-Output 'RESIDUAL_ETG=UNKNOWN'
    }
    $env:ETG_LAB_CATALOG_OUT = $oldOut
    $env:ETG_LAB_CATALOG_DONE = $oldDone
    try {
        if ($work -and $success -and $residual -eq 0) {
            Assert-Local $work
            $marker = Join-Path $work 'lab-owned.txt'
            if ([IO.File]::Exists($marker) -and [IO.File]::ReadAllText($marker) -ceq $work) {
                Remove-Item -LiteralPath $work -Recurse -Force
            } else { throw '临时目录归属未证实。' }
        } elseif ($work) { Write-Warning "失败现场保留于: $work" }
    } catch {
        $code = 2
        Write-Warning "临时目录清理未完成: $work"
    } finally {
        if ($null -ne $lock) { $lock.Dispose() }
    }
}
exit $code
