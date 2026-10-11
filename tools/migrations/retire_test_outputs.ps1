#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$Execute,
    [switch]$SelfTest,
    [string]$Plan = 'local/gitea-migration-20261011/test-output-retirement-plan.json'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$game = Split-Path $project -Parent
$policyPath = Join-Path $PSScriptRoot 'test-output-retention.json'
$planPath = [IO.Path]::GetFullPath((Join-Path $project $Plan))
$reportRoot = Join-Path $project 'local/gitea-migration-20261011'
if (-not $planPath.StartsWith($reportRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The retirement plan must stay in the migration report directory.'
}

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public sealed class RetirementItem {
    public string Path;
    public string Kind;
    public long Files;
    public long Bytes;
    public string Fingerprint;
}
public sealed class RetirementNode {
    public bool Kept;
    public long Files;
    public long Bytes;
    public string Fingerprint;
    public List<RetirementItem> Items = new List<RetirementItem>();
}
public sealed class RetirementScanner {
    readonly string root;
    readonly string mode;
    readonly HashSet<string> exact;
    readonly HashSet<string> trees;
    public List<string> ReparsePoints = new List<string>();
    public List<string> Retained = new List<string>();
    public RetirementScanner(string root, string mode, string[] exact, string[] trees) {
        this.root = System.IO.Path.GetFullPath(root).TrimEnd('\\');
        this.mode = mode;
        this.exact = new HashSet<string>(exact, StringComparer.OrdinalIgnoreCase);
        this.trees = new HashSet<string>(trees, StringComparer.OrdinalIgnoreCase);
    }
    static string Hash(string text) {
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
    }
    string Relative(string path) { return path.Substring(root.Length + 1).Replace('\\', '/'); }
    public static void AssertWithin(string root, string path) {
        root = System.IO.Path.GetFullPath(root).TrimEnd('\\');
        path = System.IO.Path.GetFullPath(path);
        if (!path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Target is outside the approved root: " + path);
        var current = path;
        while (current.Length >= root.Length) {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Reparse point in target ancestry: " + current);
            current = System.IO.Path.GetDirectoryName(current);
            if (current == null) break;
        }
    }
    bool KeepFile(string relative, FileInfo file) {
        if (exact.Contains(relative)) return true;
        if (mode != "local") return false;
        var parts = relative.Split('/');
        if (parts.Length == 1) return true;
        var name = file.Name;
        var ext = file.Extension.ToLowerInvariant();
        if (relative.Contains("/audit-content-store-") || relative.Contains("/python-deps/") ||
            relative.Contains("/__pycache__/") || relative.Contains("/bin/") ||
            relative.Contains("/obj/") || relative.Contains("/.git/"))
            return false;
        // Keep authored scripts and harnesses, not repeated product source freezes.
        if (ext == ".ps1" || ext == ".py" || ext == ".patch" || ext == ".csproj")
            return true;
        if (ext == ".cs" && parts.Any(p => p.Contains("before-src")))
            return true;
        if (ext == ".cs" && !name.StartsWith("EtgMultiplayer", StringComparison.OrdinalIgnoreCase))
            return true;
        if (file.Length > 1024 * 1024) return false;
        var metadata = ext == ".json" || ext == ".jsonl" || ext == ".md" ||
                       ext == ".txt" || ext == ".log";
        if (!metadata) return false;
        if (parts[0].StartsWith("sync-audit-", StringComparison.Ordinal))
            return parts.Length == 2;
        if (parts[0] == "sync-implementation-20261009-084000")
            return parts.Length <= 3;
        return parts.Length == 2;
    }
    public RetirementNode Scan(string path, bool classify) {
        var attributes = File.GetAttributes(path);
        if ((attributes & FileAttributes.ReparsePoint) != 0) {
            if (!classify) throw new IOException("Reparse point in deletion tree: " + path);
            ReparsePoints.Add(path);
            return new RetirementNode { Kept = true, Fingerprint = Hash("reparse:" + path) };
        }
        var directory = (attributes & FileAttributes.Directory) != 0;
        var relative = path == root ? "" : Relative(path);
        if (classify && directory && trees.Contains(relative)) {
            Retained.Add(path);
            return new RetirementNode { Kept = true, Fingerprint = Hash("retained:" + path) };
        }
        var node = new RetirementNode();
        if (!directory) {
            var file = new FileInfo(path);
            node.Files = 1;
            node.Bytes = file.Length;
            // Force-deleting a Git object can clear ReadOnly on its surviving hard links.
            node.Fingerprint = Hash(file.Name + "|" + file.Length + "|" +
                                    file.LastWriteTimeUtc.Ticks + "|" +
                                    (int)(attributes & ~FileAttributes.ReadOnly));
            node.Kept = classify && KeepFile(relative, file);
            if (node.Kept) Retained.Add(path);
            else node.Items.Add(new RetirementItem { Path = path, Kind = "file", Files = 1,
                Bytes = node.Bytes, Fingerprint = node.Fingerprint });
            return node;
        }
        var signature = new StringBuilder();
        foreach (var child in Directory.EnumerateFileSystemEntries(path).OrderBy(p => p, StringComparer.Ordinal)) {
            var result = Scan(child, classify);
            node.Files += result.Files;
            node.Bytes += result.Bytes;
            node.Kept |= result.Kept;
            signature.Append(System.IO.Path.GetFileName(child)).Append('|').Append(result.Fingerprint).Append('\n');
            node.Items.AddRange(result.Items);
        }
        node.Fingerprint = Hash(signature.ToString());
        if (!node.Kept && path != root) {
            node.Items.Clear();
            node.Items.Add(new RetirementItem { Path = path, Kind = "tree",
                Files = node.Files, Bytes = node.Bytes, Fingerprint = node.Fingerprint });
        }
        return node;
    }
}
'@

if ($SelfTest) {
    $fixture = Join-Path $reportRoot ('retirement-selftest-' + [Guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory((Join-Path $fixture 'old/bin')) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $fixture 'active')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $fixture 'old/bin/output.dll'), 'regenerable')
    [IO.File]::WriteAllText((Join-Path $fixture 'old/test.ps1'), 'fixture')
    [IO.File]::WriteAllText((Join-Path $fixture 'active/input.txt'), 'necessary')
    $scan = [RetirementScanner]::new($fixture, 'local', @(), @('active'))
    $value = $scan.Scan($fixture, $true)
    if ($value.Items.Count -ne 1 -or $value.Items[0].Kind -ne 'tree' -or
        $scan.Retained.Count -ne 2) { throw 'Retention classification self-test failed.' }
    $before = $value.Items[0].Fingerprint
    [IO.File]::WriteAllText((Join-Path $fixture 'old/bin/new.dll'), 'concurrent addition')
    if ($scan.Scan($value.Items[0].Path, $false).Fingerprint -eq $before) {
        throw 'Concurrent addition was not detected.'
    }
    foreach ($outside in @($fixture, $reportRoot, ($fixture + '-sibling'))) {
        $rejected = $false
        try { [RetirementScanner]::AssertWithin($fixture, $outside) } catch { $rejected = $true }
        if (-not $rejected) { throw 'Root or outside-root path was accepted.' }
    }
    $junction = Join-Path $fixture 'old/link'
    New-Item -ItemType Junction -Path $junction -Target (Join-Path $fixture 'active') | Out-Null
    $linked = $scan.Scan($fixture, $true)
    if ($scan.ReparsePoints.Count -ne 1) { throw 'Junction was not excluded.' }
    $rejected = $false
    try { $scan.Scan((Join-Path $fixture 'old'), $false) | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'A deletion tree containing a junction was accepted.' }
    $rejected = $false
    try { [RetirementScanner]::AssertWithin($fixture, (Join-Path $junction 'input.txt')) } catch { $rejected = $true }
    if (-not $rejected) { throw 'Junction ancestry was accepted.' }
    if ([IO.Path]::GetFullPath($junction) -cne (Join-Path $fixture 'old/link')) {
        throw 'Unexpected self-test junction path.'
    }
    Remove-Item -LiteralPath $junction -Force
    [IO.Directory]::CreateDirectory((Join-Path $fixture 'sample-before-src')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $fixture 'sample-before-src/EtgMultiplayerExample.cs'), 'regression input')
    [IO.File]::WriteAllText((Join-Path $fixture 'old/EtgMultiplayerExample.cs'), 'obsolete output')
    $sourceScan = [RetirementScanner]::new($fixture, 'local', @(), @('active'))
    $sourceResult = $sourceScan.Scan($fixture, $true)
    if (-not $sourceScan.Retained.Contains((Join-Path $fixture 'sample-before-src/EtgMultiplayerExample.cs')) -or
        -not ($sourceResult.Items.Path -contains (Join-Path $fixture 'old/EtgMultiplayerExample.cs'))) {
        throw 'Regression source input classification failed.'
    }
    $hidden = Join-Path $fixture 'cache/.git'
    [IO.Directory]::CreateDirectory($hidden) | Out-Null
    [IO.File]::SetAttributes($hidden, [IO.FileAttributes]::Directory -bor [IO.FileAttributes]::Hidden)
    [IO.File]::WriteAllText((Join-Path $hidden 'config'), 'disposable test repository')
    $hiddenResult = $sourceScan.Scan($hidden, $true)
    if ($hiddenResult.Kept -or $hiddenResult.Files -ne 1 -or
        ([IO.File]::GetAttributes($hidden) -band [IO.FileAttributes]::Directory) -eq 0) {
        throw 'Hidden cache directory classification failed.'
    }
    $original = Join-Path $fixture 'old/shared.bin'
    $hardLink = Join-Path $fixture 'cache/shared.bin'
    [IO.File]::WriteAllText($original, 'shared disposable Git object')
    New-Item -ItemType HardLink -Path $hardLink -Target $original | Out-Null
    [IO.File]::SetAttributes($original, [IO.File]::GetAttributes($original) -bor [IO.FileAttributes]::ReadOnly)
    $hardLinkBefore = $sourceScan.Scan($hardLink, $false).Fingerprint
    $contentBefore = (Get-FileHash -LiteralPath $hardLink).Hash
    [RetirementScanner]::AssertWithin($fixture, $original)
    Remove-Item -LiteralPath $original -Force
    if ($sourceScan.Scan($hardLink, $false).Fingerprint -cne $hardLinkBefore -or
        (Get-FileHash -LiteralPath $hardLink).Hash -cne $contentBefore) {
        throw 'Deleting a readonly hard link changed the surviving content identity.'
    }
    [IO.File]::WriteAllText($hardLink, 'changed disposable Git object')
    if ($sourceScan.Scan($hardLink, $false).Fingerprint -ceq $hardLinkBefore) {
        throw 'A changed hard-linked file was not detected.'
    }
    [RetirementScanner]::AssertWithin($reportRoot, $fixture)
    Remove-Item -LiteralPath $fixture -Recurse -Force
    Write-Output 'PASS: retention, tree collapse, concurrent additions, boundaries, junctions, regression sources, hidden caches, and readonly hard links.'
    exit 0
}

$policy = Get-Content -LiteralPath $policyPath -Raw | ConvertFrom-Json
if ($policy.schema -ne 1 -or $policy.status -ne 'APPROVED') { throw 'Retention policy has not been approved.' }
function Find-Strings($Value) {
    if ($Value -is [string]) { $Value; return }
    if ($Value -is [Collections.IDictionary]) {
        foreach ($v in $Value.Values) { Find-Strings $v }
    } elseif ($Value -is [Management.Automation.PSCustomObject]) {
        foreach ($p in $Value.PSObject.Properties) { Find-Strings $p.Value }
    } elseif ($Value -is [Collections.IEnumerable]) {
        foreach ($v in $Value) { Find-Strings $v }
    }
}
$metadataIdentities = @()
$directFiles = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($source in $policy.metadataSources) {
    $sourcePath = [IO.Path]::GetFullPath((Join-Path $project $source))
    [RetirementScanner]::AssertWithin($project, $sourcePath)
    $metadataIdentities += [ordered]@{ path = $sourcePath; sha256 = (Get-FileHash -LiteralPath $sourcePath).Hash }
    foreach ($text in (Find-Strings (Get-Content -LiteralPath $sourcePath -Raw | ConvertFrom-Json))) {
        $relative = $text.Replace('\', '/')
        if ($relative.StartsWith($project.Replace('\', '/') + '/', [StringComparison]::OrdinalIgnoreCase)) {
            $relative = $relative.Substring($project.Length + 1)
        }
        if ($relative -notmatch '^(build|local)/' -or -not (Test-Path -LiteralPath (Join-Path $project $relative) -PathType Leaf)) {
            continue
        }
        $file = Get-Item -LiteralPath (Join-Path $project $relative)
        [RetirementScanner]::AssertWithin($project, $file.FullName)
        if ($file.Length -le 16MB) { $null = $directFiles.Add($relative) }
    }
}
$buildExact = @($policy.buildFiles) + @($directFiles | Where-Object { $_.StartsWith('build/') } | ForEach-Object { $_.Substring(6) })
$localExact = @($policy.localFiles) + @($directFiles | Where-Object { $_.StartsWith('local/') } | ForEach-Object { $_.Substring(6) })
$roots = @(
    @{ path = Join-Path $project 'build'; mode = 'build'; exact = $buildExact; trees = @($policy.buildTrees) },
    @{ path = Join-Path $project 'local'; mode = 'local'; exact = $localExact; trees = @($policy.localTrees) },
    @{ path = Join-Path $game 'build'; mode = 'build'; exact = @(); trees = @() }
)
function Write-NewJson([string]$Path, $Value) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Value | ConvertTo-Json -Depth 30) + "`n")
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew)
    try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
}
function Assert-Idle {
    $busy = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -match '^(EtG|Unity|dotnet|csc|python|pythonw|py)$'
    })
    if ($busy.Count) { throw "Relevant processes are still running: $($busy.ProcessName -join ', ')" }
}
Assert-Idle
if (-not $Execute) {
    $items = [Collections.Generic.List[object]]::new()
    $retained = [Collections.Generic.List[string]]::new()
    $links = [Collections.Generic.List[string]]::new()
    foreach ($root in $roots) {
        [RetirementScanner]::AssertWithin((Split-Path $root.path -Parent), $root.path)
        $scanner = [RetirementScanner]::new($root.path, $root.mode, [string[]]$root.exact, [string[]]$root.trees)
        $scan = $scanner.Scan($root.path, $true)
        foreach ($item in $scan.Items) { $items.Add($item) }
        foreach ($path in $scanner.Retained) { $retained.Add($path) }
        foreach ($path in $scanner.ReparsePoints) { $links.Add($path) }
    }
    $record = [ordered]@{
        schema = 2; fingerprintMode = 'name-size-mtime-attributes-without-readonly-v2'
        created = Get-Date -Format o; authorization = '2026-10-12: minimal necessary local; retire non-V1-V47 build outputs'
        policySha256 = (Get-FileHash -LiteralPath $policyPath).Hash
        metadataSources = $metadataIdentities
        roots = @($roots.path); operations = @($items.ToArray()); retained = @($retained.ToArray())
        skippedReparsePoints = @($links.ToArray())
        deletedLogicalBytes = ($items | Measure-Object Bytes -Sum).Sum
        deletedFileCount = ($items | Measure-Object Files -Sum).Sum
        historicalReplay = 'Not guaranteed; historical manifests are unchanged.'
    }
    Write-NewJson $planPath $record
    [pscustomobject]$record | Select-Object created,deletedLogicalBytes,deletedFileCount,@{n='operations';e={$_.operations.Count}},
        @{n='retained';e={$_.retained.Count}},@{n='skippedReparsePoints';e={$_.skippedReparsePoints.Count}}
    exit 0
}

$record = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json
if ($record.schema -ne 2 -or $record.fingerprintMode -cne 'name-size-mtime-attributes-without-readonly-v2' -or
    $record.policySha256 -cne (Get-FileHash -LiteralPath $policyPath).Hash -or
    (Compare-Object @($record.roots) @($roots.path))) { throw 'Plan/policy/root identity mismatch.' }
if (($record.metadataSources | ConvertTo-Json -Compress) -cne ($metadataIdentities | ConvertTo-Json -Compress)) {
    throw 'Current checkpoint metadata changed after planning.'
}
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
function Assert-Operation($Item, $Root) {
    if ($Item.Kind -notin @('tree', 'file')) { throw "Unsupported operation: $($Item.Kind)" }
    [RetirementScanner]::AssertWithin($Root.path, $Item.Path)
    $scanner = [RetirementScanner]::new($Root.path, $Root.mode, [string[]]$Root.exact, [string[]]$Root.trees)
    $actual = $scanner.Scan($Item.Path, $true)
    $isDirectory = ([IO.File]::GetAttributes($Item.Path) -band [IO.FileAttributes]::Directory) -ne 0
    if ($actual.Kept -or $actual.Fingerprint -cne $Item.Fingerprint -or
        $actual.Files -ne $Item.Files -or $actual.Bytes -ne $Item.Bytes -or
        ($isDirectory -ne ($Item.Kind -eq 'tree'))) {
        throw "Target changed or violates retention policy: $($Item.Path)"
    }
}
# Verify every target before the first deletion, including nested junctions and new files.
foreach ($item in $record.operations) {
    $matched = @($roots | Where-Object { $item.Path.StartsWith($_.path + '\', [StringComparison]::OrdinalIgnoreCase) })
    if ($matched.Count -ne 1 -or -not $seen.Add($item.Path)) { throw "Invalid target: $($item.Path)" }
    Assert-Operation $item $matched[0]
}
Assert-Idle
$resultPath = [IO.Path]::ChangeExtension($planPath, 'result.json')
if (Test-Path -LiteralPath $resultPath) { throw "Result already exists: $resultPath" }
$done = [Collections.Generic.List[string]]::new()
$failure = $null
$freeBefore = ([IO.DriveInfo]::new($project.Substring(0, 3))).AvailableFreeSpace
try {
    foreach ($item in $record.operations) {
        $matched = @($roots | Where-Object { $item.Path.StartsWith($_.path + '\', [StringComparison]::OrdinalIgnoreCase) })
        Assert-Operation $item $matched[0]
        if ($item.Kind -eq 'tree') { Remove-Item -LiteralPath $item.Path -Recurse -Force }
        elseif ($item.Kind -eq 'file') { Remove-Item -LiteralPath $item.Path -Force }
        else { throw "Unsupported operation: $($item.Kind)" }
        if (Test-Path -LiteralPath $item.Path) { throw "Target still exists: $($item.Path)" }
        $done.Add($item.Path)
    }
} catch { $failure = $_.Exception.Message }
$result = [ordered]@{
    schema = 1; status = $(if ($failure) { 'FAIL' } else { 'PASS' }); finished = Get-Date -Format o
    planSha256 = (Get-FileHash -LiteralPath $planPath).Hash
    deleted = @($done.ToArray()); expectedOperations = $record.operations.Count; error = $failure
    freeSpaceDelta = ([IO.DriveInfo]::new($project.Substring(0, 3))).AvailableFreeSpace - $freeBefore
    nativeExecuted = $false
}
Write-NewJson $resultPath $result
if (-not $failure) {
    Write-NewJson (Join-Path $project 'local/sync-implementation-20261009-084000/outputs-retired.json') ([ordered]@{
        schema = 1; status = 'RETIRED_BY_USER_SCOPE'; date = Get-Date -Format o
        plan = $planPath; planSha256 = $result.planSha256; result = $resultPath
        sourceOrProductEdited = $false; historicalManifestsEdited = $false
        protectionReplay = '旧 before.json 及大型审计链仅作历史记录，不再要求原样回放；新任务使用当前实际输入建立新记录。'
    })
}
[pscustomobject]$result | Select-Object status,expectedOperations,@{n='deletedOperations';e={$_.deleted.Count}},freeSpaceDelta,error
if ($failure) { throw $failure }
