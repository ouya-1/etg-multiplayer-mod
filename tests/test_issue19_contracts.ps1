# #19 离线契约用例（I19-C1）：I19-D9-LIFE / I19-UTF8-ALIGN / I19-ID-PREFIX。
#
# 依据：task-2 metis 计划 §二 固定用例表；momus-19 A 段审核放行。
# 本脚本不启动游戏、不部署插件，只读源码/冻结 DLL 与本地编译。
#
# 用法（工作目录 = 仓库根，一行一条）：
#   pwsh -NoProfile -File tests\test_issue19_contracts.ps1 -ProductPath build\issue19-20261020a\EtgMultiplayerMod.dll -CompileRsp build\issue19-20261020a\product-compile.rsp -GameRoot "G:\SteamLibrary\steamapps\common\Enter the Gungeon" -Out build\issue19-contracts-20261020a
#
# 输出目录必须是全新目录（已存在即失败）；退出码 0 = 三个用例全 PASS。
param(
    [Parameter(Mandatory = $true)][string]$ProductPath,
    [Parameter(Mandatory = $true)][string]$CompileRsp,
    [Parameter(Mandatory = $true)][string]$GameRoot,
    [Parameter(Mandatory = $true)][string]$Out,
    [switch]$KeepWork
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$cwd = (Get-Location).Path

function Resolve-FullPath {
    param([string]$Path, [string]$Base)
    if ([IO.Path]::IsPathRooted($Path)) { return [IO.Path]::GetFullPath($Path) }
    return [IO.Path]::GetFullPath((Join-Path $Base $Path))
}
function Get-Sha256 {
    param([string]$Path)
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

$product = Resolve-FullPath $ProductPath $cwd
$rsp = Resolve-FullPath $CompileRsp $cwd
$game = Resolve-FullPath $GameRoot $cwd
$outDir = Resolve-FullPath $Out $cwd
$work = Join-Path $outDir 'work'
foreach ($item in @(
    @{ path = $product; label = 'ProductPath' },
    @{ path = $rsp; label = 'CompileRsp' },
    @{ path = (Join-Path $game 'EtG_Data\Managed\mscorlib.dll'); label = 'GameRoot/managed' }
)) {
    if (-not (Test-Path -LiteralPath $item.path)) { throw ('INPUT_MISSING ' + $item.label + ': ' + $item.path) }
}
if (Test-Path -LiteralPath $outDir) {
    throw ('OUTPUT_EXISTS: 输出目录必须全新: ' + $outDir)
}
$null = New-Item -ItemType Directory -Path $outDir
$null = New-Item -ItemType Directory -Path $work
$startedUtc = [DateTime]::UtcNow
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw ('CSC_MISSING: ' + $csc) }
$managed = Join-Path $game 'EtG_Data\Managed'
$cecil = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
if (-not (Test-Path -LiteralPath $cecil)) { throw ('CECIL_MISSING: ' + $cecil) }

$diagPath = Join-Path $repo 'src\EtgMultiplayerDiagnosticLog.cs'
$protoPath = Join-Path $repo 'src\EtgMultiplayerProtocol.cs'
foreach ($source in @($diagPath, $protoPath)) {
    if (-not (Test-Path -LiteralPath $source)) { throw ('SOURCE_MISSING: ' + $source) }
}
$diagText = [IO.File]::ReadAllText($diagPath)
$diagLines = [IO.File]::ReadAllLines($diagPath)
$protoText = [IO.File]::ReadAllText($protoPath)

# ---------------------------------------------------------------- 用例记录
$cases = [Collections.Generic.List[object]]::new()
$script:currentId = ''
$script:currentFailures = $null
$script:currentChecks = 0
function Begin-Case {
    param([string]$Id)
    $script:currentId = $Id
    $script:currentFailures = [Collections.Generic.List[string]]::new()
    $script:currentChecks = 0
}
function Assert-That {
    param([string]$Label, [bool]$Condition, [string]$Detail = '')
    $script:currentChecks++
    if ($Condition) { return }
    $text = $Label
    if ($Detail) { $text = $text + ' [' + $Detail + ']' }
    $script:currentFailures.Add($text)
    Write-Output ('ASSERT-FAIL ' + $script:currentId + ' ' + $text)
}
function End-Case {
    $status = 'PASS'
    if ($script:currentFailures.Count -gt 0) { $status = 'FAIL' }
    $detail = if ($status -eq 'PASS') {
        ($script:currentChecks.ToString([Globalization.CultureInfo]::InvariantCulture) + ' checks passed')
    } else {
        ($script:currentFailures -join '; ')
    }
    $cases.Add([ordered]@{ id = $script:currentId; status = $status; detail = $detail
        checks = $script:currentChecks })
    Write-Output ('CASE ' + $script:currentId + ' ' + $status + ' ' + $detail)
}

function Get-CallText {
    param([string]$Text, [string]$Needle)
    $start = $Text.IndexOf($Needle, [StringComparison]::Ordinal)
    if ($start -lt 0) { return $null }
    $depth = 0
    $inString = $false
    $escaped = $false
    for ($i = $start; $i -lt $Text.Length; $i++) {
        $c = $Text[$i]
        if ($inString) {
            if ($escaped) { $escaped = $false }
            elseif ($c -eq '\') { $escaped = $true }
            elseif ($c -eq '"') { $inString = $false }
            continue
        }
        if ($c -eq '"') { $inString = $true; continue }
        if ($c -eq '(') { $depth++ }
        elseif ($c -eq ')') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $i - $start + 1) }
        }
    }
    return $null
}

function Get-MethodBodyText {
    param([string]$Text, [string]$Signature)
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { return $null }
    $open = $Text.IndexOf('{', $start)
    if ($open -lt 0) { return $null }
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        $c = $Text[$i]
        if ($c -eq '{') { $depth++ }
        elseif ($c -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($start, $i - $start + 1) }
        }
    }
    return $null
}

function Get-EnclosingMethod {
    param([string[]]$Lines, [int]$LineIndex)
    $pattern = '^\s+(?:private|public|protected|internal|static)\s+[^;=]*?\b([A-Za-z_][A-Za-z0-9_]*)\s*\('
    for ($i = $LineIndex; $i -ge 0; $i--) {
        $match = [regex]::Match($Lines[$i], $pattern)
        if ($match.Success) { return $match.Groups[1].Value }
    }
    return ''
}

function Get-I4Values {
    param($Method)
    $values = [Collections.Generic.List[int]]::new()
    if ($null -eq $Method -or $null -eq $Method.Body) { return $values }
    foreach ($instruction in $Method.Body.Instructions) {
        $code = [string]$instruction.OpCode.Code
        switch ($code) {
            'Ldc_I4_M1' { $values.Add(-1) }
            'Ldc_I4_0' { $values.Add(0) }
            'Ldc_I4_1' { $values.Add(1) }
            'Ldc_I4_2' { $values.Add(2) }
            'Ldc_I4_3' { $values.Add(3) }
            'Ldc_I4_4' { $values.Add(4) }
            'Ldc_I4_5' { $values.Add(5) }
            'Ldc_I4_6' { $values.Add(6) }
            'Ldc_I4_7' { $values.Add(7) }
            'Ldc_I4_8' { $values.Add(8) }
            'Ldc_I4_S' { $values.Add([int]$instruction.Operand) }
            'Ldc_I4' { $values.Add([int]$instruction.Operand) }
        }
    }
    return $values
}

function Get-DiagnosticIdPrefixI4 {
    param([string]$Dll)
    # 用内存流读，避免 Cecil 持有文件句柄（变异 DLL 随后要删除）。
    $bytes = [IO.File]::ReadAllBytes($Dll)
    $stream = New-Object IO.MemoryStream(, $bytes)
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($stream)
    $type = $assembly.MainModule.GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    if ($null -eq $type) { return $null }
    $method = $type.Methods | Where-Object { $_.Name -eq 'DiagnosticIdPrefix' } | Select-Object -First 1
    if ($null -eq $method) { return $null }
    return Get-I4Values $method
}

Add-Type -Path $cecil

# ---------------------------------------------------------------- I19-D9-LIFE
Begin-Case 'I19-D9-LIFE'
$completeCall = Get-CallText $diagText 'LogBoth("Diagnostic upload complete: "'
Assert-That 'completion-log-call-present' ($null -ne $completeCall) 'DiagnosticUploadWorker 完成行'
if ($null -ne $completeCall) {
    Assert-That 'completion-log-no-id' (-not ($completeCall -cmatch '(?<![A-Za-z0-9_])id(?![A-Za-z0-9_])')) $completeCall
    Assert-That 'completion-log-no-id-fields' (-not ($completeCall -cmatch 'diagnosticUploadId|messageId|DiagnosticIdPrefix')) $completeCall
    Assert-That 'completion-log-has-shape' ($completeCall.Contains('fileName') -and $completeCall.Contains('payload.Length')) $completeCall
}
$logBothCalls = [Collections.Generic.List[string]]::new()
$cursor = 0
while ($true) {
    $index = $diagText.IndexOf('LogBoth(', $cursor, [StringComparison]::Ordinal)
    if ($index -lt 0) { break }
    $call = Get-CallText $diagText.Substring($index) 'LogBoth('
    if ($null -ne $call) {
        $logBothCalls.Add($call)
        $cursor = $index + $call.Length
    } else { $cursor = $index + 8 }
}
# 2026-10-20 R1 撤销清理删除标题行安装/失败两处 LogBoth 调用（原 9 → 7）。
Assert-That 'logboth-call-sites-found' ($logBothCalls.Count -ge 7) ('count=' + $logBothCalls.Count)
foreach ($call in $logBothCalls) {
    Assert-That 'logboth-args-carry-no-id' (-not ($call -cmatch '(?<![A-Za-z0-9_])id(?![A-Za-z0-9_])|diagnosticUploadId|messageId|DiagnosticIdPrefix')) $call
}

$idUsageLines = @(0..($diagLines.Count - 1) | Where-Object { $diagLines[$_].Contains('diagnosticUploadId') })
Assert-That 'id-usage-lines-found' ($idUsageLines.Count -ge 5) ('count=' + $idUsageLines.Count)
$allowedMethods = @('SnapshotDiagnosticRowState', 'SetDiagnosticStep', 'SetDiagnosticDone',
    'OnDiagnosticLogRowClicked', 'DiagnosticRowText', 'DiagnosticUploadWorker')
foreach ($lineIndex in $idUsageLines) {
    $method = Get-EnclosingMethod $diagLines $lineIndex
    $isFieldDeclaration = ($method -eq '') -and ($diagLines[$lineIndex] -cmatch '^\s+private\s+(readonly\s+)?string\s+diagnosticUploadId')
    Assert-That 'id-only-in-ui-state-methods' (($allowedMethods -contains $method) -or $isFieldDeclaration) (
        ('line=' + ($lineIndex + 1) + ' method=' + $method + ' text=' + $diagLines[$lineIndex].Trim()))
    Assert-That 'id-not-written-to-file-or-log' (-not ($diagLines[$lineIndex] -cmatch 'File\.|StreamWriter|LogBoth|WriteAll|AppendAll')) (
        ('line=' + ($lineIndex + 1) + ' text=' + $diagLines[$lineIndex].Trim()))
}
$clears = ([regex]::Matches($diagText, 'diagnosticUploadId = "";')).Count
Assert-That 'id-cleared-on-transitions' ($clears -ge 2) ('clears=' + $clears)
Assert-That 'json-package-has-no-id-key' (-not ($diagText -cmatch 'json\.Append\(",\\?"id\\?"')) 'BuildDiagnosticPackageJson'
Assert-That 'json-package-builder-no-id-field' (-not ($diagText -cmatch 'BuildDiagnosticPackageJson[^}]*diagnosticUploadId')) 'BuildDiagnosticPackageJson'
$clipboardCalls = ([regex]::Matches($diagText, 'ClipboardBridge\.SetText\(id\)')).Count
Assert-That 'clipboard-copy-path-present' ($clipboardCalls -ge 1) ('clipboardCalls=' + $clipboardCalls)
$clipboardLines = @(0..($diagLines.Count - 1) | Where-Object { $diagLines[$_].Contains('ClipboardBridge.SetText') })
foreach ($lineIndex in $clipboardLines) {
    $method = Get-EnclosingMethod $diagLines $lineIndex
    Assert-That 'clipboard-only-in-ui-methods' (($method -eq 'DiagnosticRowText') -or ($method -eq 'OnDiagnosticLogRowClicked')) (
        ('line=' + ($lineIndex + 1) + ' method=' + $method))
}
End-Case
# ---------------------------------------------------------------- I19-UTF8-ALIGN
Begin-Case 'I19-UTF8-ALIGN'
$harnessSource = Join-Path $work 'Utf8AlignHarness.cs'
$harnessExe = Join-Path $work 'Utf8AlignHarness.exe'
$harnessCode = @'
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Mono.Cecil;
using Mono.Cecil.Cil;

class Utf8AlignHarness
{
    static int checks;
    static int failures;
    static string[] probeDirectories;

    static Assembly ResolveHandler(object sender, ResolveEventArgs args)
    {
        string name = new AssemblyName(args.Name).Name + ".dll";
        foreach (string directory in probeDirectories)
        {
            string path = System.IO.Path.Combine(directory, name);
            if (System.IO.File.Exists(path)) return Assembly.LoadFrom(path);
        }
        return null;
    }

    static void Check(bool condition, string name, string detail)
    {
        checks++;
        if (!condition)
        {
            failures++;
            Console.WriteLine("CHECK FAIL " + name + " :: " + detail);
        }
    }

    static string MethodFingerprint(string path)
    {
        return MethodFingerprint(AssemblyDefinition.ReadAssembly(path));
    }

    static string MethodFingerprint(byte[] bytes)
    {
        return MethodFingerprint(AssemblyDefinition.ReadAssembly(new MemoryStream(bytes)));
    }

    static string MethodFingerprint(AssemblyDefinition definition)
    {
        TypeDefinition type = definition.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
        if (type == null) return "";
        StringBuilder text = new StringBuilder();
        foreach (MethodDefinition method in type.Methods)
        {
            if (method.Name != "AlignToCodePoint" && method.Name != "AlignAfterNewline") continue;
            if (method.Body == null) { text.Append(method.Name + ":nobody;"); continue; }
            text.Append(method.Name + ":" + method.Body.Instructions.Count + ":");
            foreach (VariableDefinition variable in method.Body.Variables)
                text.Append(variable.VariableType.FullName).Append(',');
            foreach (var instruction in method.Body.Instructions)
                text.Append(instruction.OpCode.Code).Append('|');
            text.Append(';');
        }
        return text.ToString();
    }

    static byte[] StripTypeInitializer(string path)
    {
        AssemblyDefinition definition = AssemblyDefinition.ReadAssembly(path);
        TypeDefinition type = definition.MainModule.GetType("EtgMultiplayer.EtgMultiplayerPlugin");
        if (type != null)
        {
            MethodDefinition initializer = type.Methods.FirstOrDefault(method => method.Name == ".cctor");
            if (initializer != null) type.Methods.Remove(initializer);
        }
        MemoryStream stream = new MemoryStream();
        definition.Write(stream);
        return stream.ToArray();
    }

    static bool StrictDecode(byte[] data, int offset, int length)
    {
        try
        {
            new UTF8Encoding(false, true).GetString(data, offset, length);
            return true;
        }
        catch (Exception) { return false; }
    }

    static int Main(string[] args)
    {
        string product = System.IO.Path.GetFullPath(args[0]);
        string gameRoot = System.IO.Path.GetFullPath(args[1]);
        probeDirectories = new string[]
        {
            System.IO.Path.GetDirectoryName(product),
            System.IO.Path.Combine(System.IO.Path.Combine(gameRoot, "EtG_Data"), "Managed"),
            System.IO.Path.Combine(System.IO.Path.Combine(gameRoot, "BepInEx"), "core")
        };
        AppDomain.CurrentDomain.AssemblyResolve += ResolveHandler;
        // 产品类型带静态构造（大量 AccessTools/Unity 静态字段初始化），在 Unity 外直接反射调用会崩。
        // 这里只剥离该类型自己的 .cctor（不修改任何方法体），执行冻结 DLL 的原方法 IL；
        // 剥离前后对两个目标方法做 IL 指纹比对，证明方法体未被改动。
        string fingerprintBefore = MethodFingerprint(product);
        byte[] stripped = StripTypeInitializer(product);
        Assembly assembly = Assembly.Load(stripped);
        string fingerprintAfter = MethodFingerprint(stripped);
        Check(fingerprintBefore.Length > 0 && fingerprintBefore == fingerprintAfter,
            "method-bodies-unchanged", fingerprintBefore + " vs " + fingerprintAfter);
        Type type = assembly.GetType("EtgMultiplayer.EtgMultiplayerPlugin", false);
        if (type == null) { Console.WriteLine("CHECK FAIL type-load :: EtgMultiplayer.EtgMultiplayerPlugin"); return 2; }
        MethodInfo align = type.GetMethod("AlignToCodePoint", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo alignNewline = type.GetMethod("AlignAfterNewline", BindingFlags.NonPublic | BindingFlags.Static);
        if (align == null || alignNewline == null)
        {
            Console.WriteLine("CHECK FAIL method-load :: align=" + (align != null) + " alignNewline=" + (alignNewline != null));
            return 2;
        }

        string[] corpus = new string[]
        {
            "",
            "a",
            "hello world",
            "\u8bca\u65ad\u65e5\u5fd7",
            "\u8bca\u65ad\u20ac\u65e5\u5fd7",
            "AB\u20ac\u20acCD",
            "line1\nline2\r\n\u8bca\u65ad\n\u20ac\u20ac\n\U0001F600\n",
            "\u4e2d\u6587\u6d4b\u8bd5\u5b57\u7b26\u4e32\u000a\u4e2d\u6587\u7ed3\u5c3e",
            "\U0001F600\U0001F601\U0001F602abc",
            "AAAA\u20ac\u20ac\u20ac\u20ac\u20ac\u20ac\u20ac\u20acBBBB"
        };

        foreach (string text in corpus)
        {
            byte[] data = new UTF8Encoding(false).GetBytes(text);
            for (int from = 0; from <= data.Length; from++)
            {
                int result = (int)align.Invoke(null, new object[] { data, from });
                Check(result >= 0 && result <= data.Length, "align-range", text + " from=" + from + " r=" + result);
                if (result > 0 && result < data.Length)
                    Check((data[result] & 0xC0) != 0x80, "align-start-byte", text + " from=" + from + " r=" + result);
                bool fromIsStart = from == 0 || from >= data.Length || (data[from] & 0xC0) != 0x80;
                if (fromIsStart && from < data.Length) Check(result == from, "align-idempotent", text + " from=" + from + " r=" + result);
                if (result > 0) Check(StrictDecode(data, 0, result), "align-prefix-decodable", text + " from=" + from + " r=" + result);
                Check(result == 0 || result >= from, "align-never-backwards", text + " from=" + from + " r=" + result);

                int nl = (int)alignNewline.Invoke(null, new object[] { data, from });
                int expected = data.Length;
                for (int i = Math.Max(0, from); i < data.Length; i++)
                    if (data[i] == (byte)'\n') { expected = i + 1; break; }
                Check(nl == expected, "align-newline-position", text + " from=" + from + " r=" + nl + " expected=" + expected);
                Check(nl >= from && nl <= data.Length, "align-newline-range", text + " from=" + from + " r=" + nl);
                if (nl > 0) Check(StrictDecode(data, 0, nl), "align-newline-prefix-decodable", text + " from=" + from + " r=" + nl);
            }
        }

        byte[] regression = new UTF8Encoding(false).GetBytes("AAAA\u20ac\u20ac\u20ac\u20ac\u20ac\u20ac\u20ac\u20ac");
        int half = regression.Length / 2;
        Check((regression[half] & 0xC0) == 0x80, "regression-half-inside-multibyte", "half=" + half);
        int fallback = (int)align.Invoke(null, new object[] { regression, half });
        Check((regression[fallback] & 0xC0) != 0x80, "regression-fallback-start-byte", "r=" + fallback);
        Check(StrictDecode(regression, 0, fallback), "regression-prefix-decodable", "r=" + fallback);
        Check(StrictDecode(regression, fallback, regression.Length - fallback), "regression-suffix-decodable", "r=" + fallback);

        foreach (string text in corpus)
        {
            if (text.Length == 0) continue;
            byte[] kept = new UTF8Encoding(false).GetBytes(text);
            int cut = kept.Length / 2;
            int lineCut = (int)alignNewline.Invoke(null, new object[] { kept, cut });
            if (lineCut <= 0 || lineCut >= kept.Length) lineCut = (int)align.Invoke(null, new object[] { kept, kept.Length / 2 });
            Check(lineCut >= 0 && lineCut <= kept.Length, "degrade-cut-range", text + " cut=" + lineCut);
            if (lineCut > 0) Check(StrictDecode(kept, 0, lineCut), "degrade-head-decodable", text + " cut=" + lineCut);
            Check(StrictDecode(kept, lineCut, kept.Length - lineCut), "degrade-tail-decodable", text + " cut=" + lineCut);
        }

        Console.WriteLine("UTF8-HARNESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
'@
[IO.File]::WriteAllText($harnessSource, $harnessCode, (New-Object Text.UTF8Encoding($false)))
$harnessCecil = Join-Path $work 'Mono.Cecil.dll'
Copy-Item -LiteralPath $cecil -Destination $harnessCecil -Force
$harnessCompile = @(& $csc -nologo -noconfig -nostdlib+ -codepage:65001 -langversion:5 '-target:exe' "-out:$harnessExe" "-r:$managed\mscorlib.dll" "-r:$managed\System.dll" "-r:$managed\System.Core.dll" "-r:$harnessCecil" $harnessSource 2>&1)
$harnessCompile | Set-Content -LiteralPath (Join-Path $work 'utf8-compile.log') -Encoding utf8
Assert-That 'utf8-harness-compiles' ($LASTEXITCODE -eq 0) ($harnessCompile -join ' ')
if ($LASTEXITCODE -eq 0) {
    $harnessOutput = @(& $harnessExe $product $game 2>&1)
    $harnessExit = $LASTEXITCODE
    $harnessOutput | Set-Content -LiteralPath (Join-Path $work 'utf8-run.log') -Encoding utf8
    Assert-That 'utf8-harness-exit-0' ($harnessExit -eq 0) ($harnessOutput -join ' ')
    $summary = @($harnessOutput | Where-Object { $_ -like 'UTF8-HARNESS*' }) | Select-Object -Last 1
    Assert-That 'utf8-harness-summary' ($null -ne $summary -and $summary -match 'failures=0') ($summary -join ' ')
}
End-Case

# ---------------------------------------------------------------- I19-ID-PREFIX
Begin-Case 'I19-ID-PREFIX'
$revisionMatch = [regex]::Match($protoText, 'public\s+const\s+byte\s+Revision\s*=\s*(\d+)\s*;')
$revisionDeclarations = ([regex]::Matches($protoText, 'public\s+const\s+byte\s+Revision\s*=')).Count
Assert-That 'protocol-revision-declared-once' ($revisionMatch.Success -and $revisionDeclarations -eq 1) ('declarations=' + $revisionDeclarations)
$revision = 0
if ($revisionMatch.Success) { $revision = [int]$revisionMatch.Groups[1].Value }
Assert-That 'protocol-revision-in-range' ($revision -gt 0 -and $revision -le 255) ('revision=' + $revision)
$prefixBody = Get-MethodBodyText $diagText 'private string DiagnosticIdPrefix()'
Assert-That 'id-prefix-method-present' ($null -ne $prefixBody) 'DiagnosticIdPrefix'
if ($null -ne $prefixBody) {
    Assert-That 'id-prefix-reads-runtime-revision' ($prefixBody.Contains('WireProtocol.Revision')) $prefixBody
    Assert-That 'id-prefix-has-no-hardcoded-protocol' (-not ($prefixBody -cmatch '\b1[0-9]{2}\b')) $prefixBody
}
$workerBody = Get-MethodBodyText $diagText 'private void DiagnosticUploadWorker()'
Assert-That 'worker-id-construction-uses-prefix' ($null -ne $workerBody -and $workerBody.Contains('DiagnosticIdPrefix() + "-"')) 'DiagnosticUploadWorker'

$frozenI4 = Get-DiagnosticIdPrefixI4 $product
Assert-That 'frozen-dll-id-prefix-method' ($null -ne $frozenI4 -and $frozenI4.Count -gt 0) 'Mono.Cecil DiagnosticIdPrefix'
if ($null -ne $frozenI4 -and $frozenI4.Count -gt 0) {
    Assert-That 'frozen-il-immediate-equals-source-revision' ($frozenI4 -contains $revision) (
        'il=' + ($frozenI4 -join ',') + ' source=' + $revision)
}

$identityPath = Join-Path (Split-Path -Parent $product) 'identity.json'
if (Test-Path -LiteralPath $identityPath) {
    $identity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
    Assert-That 'frozen-identity-matches-product' ($identity.dllSha256 -eq (Get-Sha256 $product)) (
        'identity.dllSha256=' + $identity.dllSha256 + ' actual=' + (Get-Sha256 $product))
} else {
    Write-Output ('NOTE identity.json 缺失（冻结前）：' + $identityPath)
}

$rspLines = @(Get-Content -LiteralPath $rsp | Where-Object { $_.Trim().Length -gt 0 } |
    ForEach-Object { $_.Trim().Trim('"', ' ') })
$protocolSources = @($rspLines | Where-Object { $_ -like '*EtgMultiplayerProtocol.cs' })
$outArgs = @($rspLines | Where-Object { $_ -like '-out:*' })
Assert-That 'rsp-has-single-protocol-source' ($protocolSources.Count -eq 1) (($protocolSources -join ',') + ' count=' + $protocolSources.Count)
Assert-That 'rsp-has-out-arg' ($outArgs.Count -eq 1) ($outArgs -join ',')
if ($protocolSources.Count -eq 1 -and $outArgs.Count -eq 1 -and $revision -gt 0) {
    $mutantRevision = $revision + 1
    if ($mutantRevision -gt 255) { $mutantRevision = $revision - 1 }
    $originalProtocol = $protocolSources[0]
    $mutantProtocol = Join-Path $work 'EtgMultiplayerProtocol.cs'
    $declaration = 'public const byte Revision = ' + $revision + ';'
    Assert-That 'rsp-protocol-source-on-disk' (Test-Path -LiteralPath $originalProtocol) $originalProtocol
    if (Test-Path -LiteralPath $originalProtocol) {
        $protocolSourceText = [IO.File]::ReadAllText($originalProtocol)
        $mutation = 'public const byte Revision = ' + $mutantRevision + ';'
        Assert-That 'mutation-pattern-present' ($protocolSourceText.Contains($declaration)) $declaration
        [IO.File]::WriteAllText($mutantProtocol, $protocolSourceText.Replace($declaration, $mutation),
            (New-Object Text.UTF8Encoding($false)))
        $mutantDll = Join-Path $work 'EtgMultiplayerMod-mutant.dll'
        $mutantArgs = foreach ($line in $rspLines) {
            if ($line -eq $originalProtocol) { $mutantProtocol }
            elseif ($line -like '-out:*') { '-out:' + $mutantDll }
            else { $line }
        }
        $mutantRsp = Join-Path $work 'mutant-compile.rsp'
        [IO.File]::WriteAllLines($mutantRsp, @($mutantArgs | ForEach-Object { '"' + $_ + '"' }),
            (New-Object Text.UTF8Encoding($true)))
        $mutantCompile = @(& $csc -noconfig "@$mutantRsp" 2>&1)
        $mutantCompile | Set-Content -LiteralPath (Join-Path $work 'mutant-compile.log') -Encoding utf8
        Assert-That 'mutant-rebuild-succeeds' ($LASTEXITCODE -eq 0) ($mutantCompile -join ' ')
        if ($LASTEXITCODE -eq 0 -and (Test-Path -LiteralPath $mutantDll)) {
            $mutantI4 = Get-DiagnosticIdPrefixI4 $mutantDll
            Assert-That 'mutant-il-immediate-changed' ($null -ne $mutantI4 -and $mutantI4 -contains $mutantRevision) (
                'il=' + ($mutantI4 -join ',') + ' mutantRevision=' + $mutantRevision)
            Assert-That 'mutant-il-no-old-immediate' (-not ($mutantI4 -contains $revision)) ('il=' + ($mutantI4 -join ','))
        }
    }
}
End-Case

# ---------------------------------------------------------------- 收尾/结果
$allPass = (@($cases | Where-Object { $_.status -ne 'PASS' }).Count -eq 0)
$workBytes = 0
if (Test-Path -LiteralPath $work) {
    $workBytes = [long](Get-ChildItem -LiteralPath $work -Recurse -File -Force | Measure-Object Length -Sum).Sum
}
$result = [ordered]@{
    schema = 1
    caseSet = 'I19-CONTRACTS'
    status = if ($allPass) { 'PASS' } else { 'FAIL' }
    started = $startedUtc.ToString('o')
    completed = [DateTime]::UtcNow.ToString('o')
    productPath = $product
    productSha256 = Get-Sha256 $product
    compileRsp = $rsp
    compileRspSha256 = Get-Sha256 $rsp
    sources = [ordered]@{
        diagnosticLog = [ordered]@{ path = $diagPath; sha256 = Get-Sha256 $diagPath }
        protocol = [ordered]@{ path = $protoPath; sha256 = Get-Sha256 $protoPath }
    }
    revision = $revision
    cases = @($cases.ToArray())
    boundaries = @(
        'D9 runtime half (real upload log contains no id=) is NOT run: App-A/App-B credentials are absent (task-2 section 5).',
        '30 MiB degrade behavior is NOT run: I19-UTF8-ALIGN covers cut-point safety only.',
        'I19-UTF8-ALIGN executes the frozen DLL method bodies after stripping only the product type .cctor (needed outside Unity); the IL fingerprints of both methods are compared before/after and must match.',
        'H/C role prefixes are covered by the native case I19-ID-PREFIX-NATIVE, not here.'
    )
    cleanup = [ordered]@{
        status = if ($KeepWork) { 'RETAINED_KEEPWORK' } else { 'CLEANED' }
        workDirectoryBytesBefore = $workBytes
        note = if ($KeepWork) { '-KeepWork：保留 work 目录供复核' } else { '删除 driver/exe/变异 build 与临时源码；保留 result.json' }
    }
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $outDir 'result.json') -Encoding utf8
if (-not $KeepWork -and (Test-Path -LiteralPath $work)) {
    $before = $workBytes
    Remove-Item -LiteralPath $work -Recurse -Force
    $after = 0
    if (Test-Path -LiteralPath $work) {
        $after = [long](Get-ChildItem -LiteralPath $work -Recurse -File -Force | Measure-Object Length -Sum).Sum
    }
    Write-Output ('CLEANUP work before=' + $before + ' after=' + $after)
}
Write-Output ('RESULT ' + $result.status + ' ' + (Join-Path $outDir 'result.json'))
if (-not $allPass) { exit 1 }
exit 0
