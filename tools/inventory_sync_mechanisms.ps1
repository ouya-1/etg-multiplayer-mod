#requires -Version 7
<#
  tools/inventory_sync_mechanisms.ps1  (v2, I9 主审返工)
  ---------------------------------------------------------------------------
  离线「机制候选目录」工具。它**不是**全机制分母，也**不做**覆盖率结论：

    * 输出合同：catalogIsNotDenominator=true / coverageClaim='none' /
      partial=true / denominatorKnown=false / notCompletion=true；
    * 每个条目必须给 机制键 + 声明/入口来源 + 证据行 + 证据等级 + 为什么，
      不能由“同名文件相交”推出覆盖，也不能由声明推出实现；
    * 无法静态解析的东西（运行时注册、反射、Unity 资产、序列化数据、
      未提供的参考程序集）一律 UNKNOWN，绝不推成“无实现”；
    * 只读元数据 + 语法级语义提示，不执行任何 Unity/native/Wwise 方法体。

  入口：-SourceDirectory/-AssemblyPath/-MatrixPath/-OutputPath/-SyntheticModel
        [-ReferenceAssembly <额外参考程序集>] [-MatrixExpectSha] [-NativeExpectSha] [-Strict]
#>
[CmdletBinding()]
param(
    [string]$SourceDirectory,
    [string]$AssemblyPath,
    [string]$MatrixPath,
    [Parameter(Mandatory)][string]$OutputPath,
    [string]$SyntheticModel,
    [string[]]$ReferenceAssembly,
    [string]$MatrixExpectSha,
    [string]$NativeExpectSha,
    [switch]$Strict
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$toolPath = $PSCommandPath
$failures = [Collections.Generic.List[string]]::new()
$unknown = [Collections.Generic.List[object]]::new()
$modelGaps = [Collections.Generic.List[object]]::new()
$identityAssertions = [Collections.Generic.List[object]]::new()
$identityFailures = [Collections.Generic.List[string]]::new()
$inputs = [Collections.Generic.List[object]]::new()
$parsers = [Collections.Generic.List[object]]::new()

function Get-Sha([string]$path) {
    if (-not $path -or -not (Test-Path -LiteralPath $path)) { return $null }
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}
function Add-Unknown([string]$reason, [string]$where) { $unknown.Add([ordered]@{ reason = $reason; where = $where }) | Out-Null }
function Add-Input([string]$kind, [string]$path) {
    if (-not $path -or -not (Test-Path -LiteralPath $path)) { return $null }
    $i = Get-Item -LiteralPath $path
    $inputs.Add([ordered]@{ kind = $kind; path = $i.FullName; bytes = $i.Length; sha256 = (Get-Sha $i.FullName) }) | Out-Null
    return $i.FullName
}

# ---------------------------------------------------------------- 解析器依赖（只读）
$roslynRoot = Join-Path $repo 'tools/sync_audit/bin/Debug/net8.0'
foreach ($dll in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    $p = Join-Path $roslynRoot $dll
    if (-not (Test-Path -LiteralPath $p)) { throw "Roslyn dependency missing: $p" }
    Add-Type -Path $p
    $parsers.Add([ordered]@{ name = 'roslyn'; path = $p; sha256 = (Get-Sha $p) }) | Out-Null
}
$cecilPath = $null
foreach ($cand in @((Join-Path $repo 'tools/sync_audit/bin/Debug/net8.0/Mono.Cecil.dll'),
                    (Join-Path $repo 'tools/probe/bin/Debug/net8.0/Mono.Cecil.dll'))) {
    if (Test-Path -LiteralPath $cand) { $cecilPath = $cand; break }
}
if (-not $cecilPath) {
    $found = @(Get-ChildItem -LiteralPath $repo -Recurse -File -Filter 'Mono.Cecil.dll' -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' -eq $false } | Select-Object -First 1)
    if ($found) { $cecilPath = $found.FullName }
}
if (-not $cecilPath) { throw 'Mono.Cecil.dll not found in the repository tool outputs' }
Add-Type -Path $cecilPath
$parsers.Add([ordered]@{ name = 'cecil'; path = $cecilPath; sha256 = (Get-Sha $cecilPath) }) | Out-Null

# ---------------------------------------------------------------- 合成模型模式
$modelDir = $null; $expectedPath = $null; $synthetic = $false
if ($SyntheticModel) {
    $synthetic = $true
    $modelDir = [IO.Path]::GetFullPath($SyntheticModel)
    if (-not (Test-Path -LiteralPath $modelDir)) { throw "Synthetic model missing: $modelDir" }
    $expectedPath = Join-Path $modelDir 'expected.json'
    if (-not (Test-Path -LiteralPath $expectedPath)) { throw "Synthetic model needs expected.json: $expectedPath" }
    $SourceDirectory = Join-Path $modelDir 'model'
    if (-not (Test-Path -LiteralPath $SourceDirectory)) { throw "Synthetic model needs model/: $SourceDirectory" }
    if (-not $AssemblyPath) {
        $synthDll = Join-Path $modelDir 'Assembly-CSharp.dll'
        if (Test-Path -LiteralPath $synthDll) { $AssemblyPath = $synthDll }
    }
    # 可选：原生身份断言（合成模型用；核对每个候选的精确类型/签名/元数据身份，而不是"名字存在"）
    $identityPath = Join-Path $modelDir 'identity-assertions.json'
    if (Test-Path -LiteralPath $identityPath) {
        $identityDoc = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
        foreach ($a in @($identityDoc.assertions)) {
            if ($a) { $identityAssertions.Add($a) | Out-Null }
        }
    }
}
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $repo 'src' }

# ---------------------------------------------------------------- 输入身份
$srcFiles = @(Get-ChildItem -LiteralPath $SourceDirectory -Recurse -File -Filter '*.cs' |
    Where-Object { $_.FullName -notmatch '\\(bin|obj|node_modules)\\' } | Sort-Object FullName)
foreach ($f in $srcFiles) { Add-Input 'source' $f.FullName | Out-Null }
$hasMatrix = [bool](Add-Input 'matrix' $MatrixPath)
$assembly = Add-Input 'native-assembly' $AssemblyPath
$refAssemblies = [Collections.Generic.List[string]]::new()
# I12：pwsh -File 不能把"多个空格分隔的值"绑到数组参数（多出来的会变成位置参数错误），
# 所以 runner 用 '|' 分隔成**一个** token 传进来；同时，请求了却不存在的参考程序集必须显式失败，
# 绝不允许静默丢掉（丢一个参考程序集正好会让 base 链判定悄悄变松）。
foreach ($r in @($ReferenceAssembly)) {
    foreach ($part in @([string]$r -split '\|')) {
        $one = $part.Trim()
        if (-not $one) { continue }
        if (-not (Test-Path -LiteralPath $one)) {
            $failures.Add("REFERENCE_ASSEMBLY_MISSING: $one") | Out-Null
            continue
        }
        if (Add-Input 'reference-assembly' $one) { $refAssemblies.Add([IO.Path]::GetFullPath($one)) | Out-Null }
    }
}
Add-Input 'tool' $toolPath | Out-Null
if ($srcFiles.Count -eq 0) { $failures.Add('EMPTY_SOURCE_SET: no *.cs parsed; an empty set is never PASS') | Out-Null }

# ---------------------------------------------------------------- Roslyn 语法收集
function Get-Line([Microsoft.CodeAnalysis.SyntaxTree]$tree, $span) { return $tree.GetLineSpan($span).StartLinePosition.Line + 1 }
function Get-EnclosingMethod($node) {
    $o = $node
    while ($o -and -not ($o -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax])) { $o = $o.Parent }
    return $o
}
function Get-EnclosingTypeNode($node) {
    $o = $node
    while ($o -and -not ($o -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax])) { $o = $o.Parent }
    return $o
}
function Get-TypeChain($node) {
    if (-not $node) { return '<global>' }
    $parts = [Collections.Generic.List[string]]::new()
    $o = $node
    while ($o) {
        if ($o -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) { $parts.Insert(0, $o.Identifier.ValueText) }
        $o = $o.Parent
    }
    return ($parts -join '.')
}
function Get-NamespaceOf($node) {
    $o = $node
    while ($o) {
        if ($o -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax]) { return $o.Name.ToString() }
        $o = $o.Parent
    }
    return ''
}
function Test-KnownApiMember($expr, [string]$memberName, [string[]]$ownerTexts) {
    # 精确（Ordinal）判定"已知 API"的成员访问：成员名必须逐字符相同，接收者文本必须与已知写法逐字符相同。
    # 大小写不同（accesstools.method）、多一层前缀（NotAccessTools.Method）、别名未证 → 都不算已知 API，
    # 一律保持 UNKNOWN（主审 I12 原文探针）。
    if (-not ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax])) { return $false }
    if (-not [string]::Equals($expr.Name.Identifier.ValueText, $memberName, [StringComparison]::Ordinal)) { return $false }
    $owner = $expr.Expression.ToString()
    foreach ($t in @($ownerTexts)) { if ([string]::Equals($owner, $t, [StringComparison]::Ordinal)) { return $true } }
    return $false
}
function Get-CalleeLeaf([string]$callee) {
    # 调用表达式的最后一段（Ordinal 比较用；绝不用大小写不敏感正则）
    if (-not $callee) { return $null }
    $i = $callee.LastIndexOf('.')
    if ($i -lt 0) { return $callee }
    return $callee.Substring($i + 1)
}
function Get-TypeText($expr) {
    if ($null -eq $expr) { return $null }
    $t = $expr.ToString()
    if ($t.StartsWith('global::')) { $t = $t.Substring(8) }
    return $t
}
function Get-LiteralName($expr) {
    if ($null -eq $expr) { return [pscustomobject]@{ name = $null; dynamic = $true; text = '<none>' } }
    $text = $expr.ToString()
    if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax]) {
        return [pscustomobject]@{ name = $expr.Token.ValueText; dynamic = $false; text = $text }
    }
    if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        [string]::Equals($expr.Expression.ToString(), 'nameof', [StringComparison]::Ordinal) -and
        $expr.ArgumentList.Arguments.Count -eq 1) {
        $inner = $expr.ArgumentList.Arguments[0].Expression
        $n = if ($inner -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) { $inner.Name.Identifier.ValueText } else { $inner.ToString() }
        return [pscustomobject]@{ name = $n; dynamic = $false; text = $text }
    }
    return [pscustomobject]@{ name = $null; dynamic = $true; text = $text }
}
function Get-TypeArraySpec($expr) {
    # 只接受能静态确定的字面形式：
    #   Type.EmptyTypes / System.Type.EmptyTypes  -> 显式空签名（0 参数）
    #   new Type[0]（无 initializer、rank=1、长度字面量 0）-> 显式空签名（0 参数）
    #   new[] { typeof(A), typeof(B) } / new Type[] { ... } -> 显式参数类型序列
    #   其它（new Type[1]、new Type[Length()]、多 rank、null 元素、变量、字段引用）-> unknown（绝不猜）
    if ($null -eq $expr) { return [pscustomobject]@{ mode = 'none'; types = @(); text = '<none>' } }
    $text = $expr.ToString()
    if (Test-KnownApiMember $expr 'EmptyTypes' @('Type', 'System.Type')) {
        return [pscustomobject]@{ mode = 'empty'; types = @(); text = $text }
    }
    if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArrayCreationExpressionSyntax]) {
        if ($null -eq $expr.Initializer) {
            # 无 initializer 的 new Type[N]：只有 rank=1 且长度是字面量 '0' 才是空签名。
            # 其余（非零长度、动态长度、多维）一律 unknown —— 猜成 0 参数会把未知表达式送去精确绑定。
            $sizeIsZero = $false
            if (@($expr.Type.RankSpecifiers).Count -eq 1) {
                $sizes = @($expr.Type.RankSpecifiers[0].Sizes)
                if ($sizes.Count -eq 1 -and $sizes[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax]) {
                    if ([string]::Equals($sizes[0].ToString(), '0', [StringComparison]::Ordinal)) { $sizeIsZero = $true }
                }
            }
            if ($sizeIsZero) { return [pscustomobject]@{ mode = 'empty'; types = @(); text = $text } }
            return [pscustomobject]@{ mode = 'unknown'; types = @(); text = $text }
        }
        return [pscustomobject]@{ mode = 'literal-array'; types = @(Get-TypeOfElements $expr.Initializer); text = $text }
    }
    if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.ImplicitArrayCreationExpressionSyntax]) {
        if ($null -eq $expr.Initializer) { return [pscustomobject]@{ mode = 'unknown'; types = @(); text = $text } }
        return [pscustomobject]@{ mode = 'literal-array'; types = @(Get-TypeOfElements $expr.Initializer); text = $text }
    }
    if ($expr -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax] -and $text -eq 'null') {
        return [pscustomobject]@{ mode = 'none'; types = @(); text = $text }
    }
    return [pscustomobject]@{ mode = 'unknown'; types = @(); text = $text }
}
function Get-TypeOfElements($initializer) {
    if ($null -eq $initializer) { return @() }
    $out = [Collections.Generic.List[object]]::new()
    foreach ($e in @($initializer.Expressions)) {
        if ($e -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeOfExpressionSyntax]) {
            $out.Add([ordered]@{ kind = 'typeof'; text = (Get-TypeText $e.Type) }) | Out-Null
        } else {
            $out.Add([ordered]@{ kind = 'dynamic'; text = $e.ToString() }) | Out-Null
        }
    }
    return @($out)
}
function Get-TargetCall($call) {
    $callee = $call.Expression.ToString()
    $args = @($call.ArgumentList.Arguments)
    $res = [ordered]@{ type = $null; method = $null; paramCount = $null; dynamic = $true; text = $call.ToString()
        calleeText = $callee; apiRecognized = $false
        typeArrayMode = 'none'; typeArray = @(); typeArrayText = '<none>' }
    # 已知 API 必须精确匹配：成员名 Ordinal 相等且接收者文本恰为 AccessTools（大小写不同/带前缀都不算）。
    if ((Test-KnownApiMember $call.Expression 'Method' @('AccessTools')) -and $args.Count -ge 2) {
        $res.apiRecognized = $true
        $te = $args[0].Expression
        if ($te -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeOfExpressionSyntax]) { $res.type = Get-TypeText $te.Type }
        $ln = Get-LiteralName $args[1].Expression
        $res.method = $ln.name; $res.dynamic = $ln.dynamic
        if ($args.Count -ge 3) {
            $spec = Get-TypeArraySpec $args[2].Expression
            $res.typeArrayMode = $spec.mode; $res.typeArray = @($spec.types); $res.typeArrayText = $spec.text
            if ($spec.mode -eq 'empty') { $res.paramCount = 0 }
            elseif ($spec.mode -eq 'literal-array') { $res.paramCount = @($spec.types).Count }
        }
    } elseif (($call.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) -and
        [string]::Equals($call.Expression.Name.Identifier.ValueText, 'GetMethod', [StringComparison]::Ordinal) -and
        ($call.Expression.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeOfExpressionSyntax])) {
        $res.apiRecognized = $true
        $ownerExpr = $call.Expression.Expression
        $res.type = Get-TypeText $ownerExpr.Type
        if ($args.Count -ge 1) { $ln = Get-LiteralName $args[0].Expression; $res.method = $ln.name; $res.dynamic = $ln.dynamic }
        if ($args.Count -ge 2) {
            $spec = Get-TypeArraySpec $args[1].Expression
            $res.typeArrayMode = $spec.mode; $res.typeArray = @($spec.types); $res.typeArrayText = $spec.text
        }
    }
    if ($res.type -and $res.method) { $res.dynamic = $false }
    return [pscustomobject]$res
}
function Get-PatchTarget($inv) {
    $args = @($inv.ArgumentList.Arguments)
    if ($args.Count -lt 1) { return [pscustomobject]@{ type = $null; method = $null; paramCount = $null; dynamic = $true; text = $inv.ToString() } }
    $first = $args[0].Expression
    if ($first -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { return Get-TargetCall $first }
    return [pscustomobject]@{ type = $null; method = $null; paramCount = $null; dynamic = $true; text = $first.ToString() }
}

$methods = [Collections.Generic.List[object]]::new()
$fields = [Collections.Generic.List[object]]::new()
$cases = [Collections.Generic.List[object]]::new()
$invs = [Collections.Generic.List[object]]::new()
$patches = [Collections.Generic.List[object]]::new()
$typeDecls = [Collections.Generic.List[object]]::new()
# C#/.NET 标识符与参数类型名**区分大小写**：所有按名字索引的表一律用 Ordinal 比较器，
# 任何字符串比较也必须走 ordinal（PowerShell 的 -eq / 默认 Hashtable 都是忽略大小写的）。
$nameComparer = [StringComparer]::Ordinal
function Test-SameName([string]$a, [string]$b) { return [string]::Equals($a, $b, [StringComparison]::Ordinal) }
$staticUsings = [Collections.Hashtable]::new($nameComparer)
$syntaxErrors = [Collections.Generic.List[object]]::new()
$fileTexts = @{}
$parsedNodes = 0

foreach ($f in $srcFiles) {
    $text = [IO.File]::ReadAllText($f.FullName)
    $rel = $f.FullName.Substring($repo.Length + 1).Replace('\', '/')
    $fileTexts[$f.FullName] = $text
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    foreach ($d in @($tree.GetDiagnostics() | Where-Object { $_.Severity -eq [Microsoft.CodeAnalysis.DiagnosticSeverity]::Error })) {
        $syntaxErrors.Add([ordered]@{ file = $rel; error = $d.ToString() }) | Out-Null
    }
    $fileStatics = [Collections.Generic.List[string]]::new()
    foreach ($u in @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.UsingDirectiveSyntax] })) {
        if ($u.StaticKeyword.RawKind -ne 0 -and $u.Name) { $fileStatics.Add($u.Name.ToString()) | Out-Null }
    }
    $staticUsings[$rel] = @($fileStatics)
    foreach ($node in $tree.GetRoot().DescendantNodes()) {
        $parsedNodes++
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
            $hostType = Get-EnclosingTypeNode $node
            $methods.Add([ordered]@{ name = $node.Identifier.ValueText; file = $rel; line = (Get-Line $tree $node.Span)
                ownerType = (Get-TypeChain $hostType); namespace = (Get-NamespaceOf $node)
                parameters = @($node.ParameterList.Parameters).Count
                modifiers = $node.Modifiers.ToString() }) | Out-Null
        } elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax]) {
            $typeDecls.Add([ordered]@{ name = $node.Identifier.ValueText; chain = (Get-TypeChain $node)
                full = ((Get-NamespaceOf $node) + '.' + (Get-TypeChain $node)).TrimStart('.')
                file = $rel; line = (Get-Line $tree $node.Span); kind = $node.Kind().ToString() }) | Out-Null
        } elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $ftype = $node.Declaration.Type.ToString()
            foreach ($v in $node.Declaration.Variables) {
                $init = $v.Initializer
                $isLiteral = $false; $value = $null; $alias = $null
                if ($init) {
                    if ($init.Value -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax]) {
                        $isLiteral = $true; $value = $init.Value.Token.ValueText
                    } else { $alias = $init.Value.ToString() }
                }
                $hostType = Get-EnclosingTypeNode $v
                $fields.Add([ordered]@{ name = $v.Identifier.ValueText; type = $ftype; literal = $isLiteral
                    value = $value; alias = $alias; ownerType = (Get-TypeChain $hostType)
                    ownerFull = ((Get-NamespaceOf $v) + '.' + (Get-TypeChain $hostType)).TrimStart('.')
                    file = $rel; line = (Get-Line $tree $v.Span) }) | Out-Null
            }
        } elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax]) {
            $m = Get-EnclosingMethod $node
            $hostType = Get-EnclosingTypeNode $node
            $cases.Add([ordered]@{ label = $node.Value.ToString(); file = $rel; line = (Get-Line $tree $node.Span)
                ownerType = (Get-TypeChain $hostType)
                ownerFull = ((Get-NamespaceOf $node) + '.' + (Get-TypeChain $hostType)).TrimStart('.')
                method = if ($m) { $m.Identifier.ValueText } else { '<none>' }
                namespace = (Get-NamespaceOf $node) }) | Out-Null
        } elseif ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) {
            $callee = $node.Expression.ToString()
            $segs = $callee -split '\.'
            $receiver = if ($segs.Count -ge 2) { $segs[-2] } else { $null }
            $invs.Add([ordered]@{ callee = $callee; receiver = $receiver; file = $rel; line = (Get-Line $tree $node.Span)
                argCount = @($node.ArgumentList.Arguments).Count }) | Out-Null
            if ([string]::Equals((Get-CalleeLeaf $callee), 'Patch', [StringComparison]::Ordinal)) {
                $t = Get-PatchTarget $node
                $m = Get-EnclosingMethod $node
                $patches.Add([ordered]@{ installer = if ($m) { $m.Identifier.ValueText } else { '<none>' }
                    ownerFile = $rel; line = (Get-Line $tree $node.Span); target = $t.type; method = $t.method
                    paramCount = $t.paramCount; dynamic = $t.dynamic; text = $t.text
                    typeArrayMode = $t.typeArrayMode; typeArray = @($t.typeArray); typeArrayText = $t.typeArrayText }) | Out-Null
            }
        }
    }
}

# ---------------------------------------------------------------- 源码类型索引（区分产品类型与原生类型）
$sourceTypes = [Collections.Hashtable]::new($nameComparer)
foreach ($t in $typeDecls) {
    if (-not $sourceTypes.ContainsKey($t.name)) { $sourceTypes[$t.name] = [Collections.Generic.List[object]]::new() }
    $sourceTypes[$t.name].Add($t) | Out-Null
}
function Test-SourceType([string]$typeName) {
    if (-not $typeName) { return $false }
    $leaf = ($typeName -split '\.')[-1]
    return $sourceTypes.ContainsKey($leaf)
}

# ---------------------------------------------------------------- 机制条目
$byKey = [Collections.Specialized.OrderedDictionary]::new($nameComparer)
function Add-Mechanism([string]$key, [string]$kind, [string]$status, [string]$entry, [string]$owner, [string]$resource,
                      [string[]]$evidence, [string]$binding, [string]$grade, [string]$why) {
    if ($byKey.Contains($key)) {
        $e = $byKey[$key]
        foreach ($x in $evidence) { if ($e.evidence -notcontains $x) { $e.evidence += $x } }
        if ($e.status -ne $status) { $e.statusConflicts += "$status@$entry"; if ($e.status -eq 'UNKNOWN' -and $status -ne 'UNKNOWN') { $e.status = $status } }
        return
    }
    $byKey[$key] = [ordered]@{ key = $key; kind = $kind; status = $status; entry = $entry; owner = $owner; resource = $resource
        evidence = @($evidence); statusConflicts = @(); sourceBinding = @($binding)
        evidenceGrade = $grade; why = $why }
}

# ---- hook：安装器 + 调用点 + 设计停用标记
$hookMethods = @($methods | Where-Object { $_.name -match '^Install[A-Za-z0-9]+Hooks$' })
foreach ($h in $hookMethods) {
    $callSites = @($invs | Where-Object { [string]::Equals((Get-CalleeLeaf ([string]$_.callee)), [string]$h.name, [StringComparison]::Ordinal) })
    $disabled = $false
    foreach ($k in $fileTexts.Keys) { if ($fileTexts[$k] -match ('//\s*try\s*\{\s*' + [regex]::Escape($h.name) + '\(')) { $disabled = $true } }
    $pt = @($patches | Where-Object { $_.installer -eq $h.name })
    $status = if ($callSites.Count -gt 0) { 'HAS_CALLSITE' } elseif ($disabled) { 'DISABLED_BY_DESIGN' } else { 'MISSING_CALLSITE' }
    if ($status -eq 'MISSING_CALLSITE') { Add-Unknown "hook installer $($h.name) has no invocation site in src" "$($h.file):$($h.line)" }
    $ev = @($callSites | ForEach-Object { "callsite $($_.file):$($_.line)" }) +
          @($pt | ForEach-Object { "patch $($_.ownerFile):$($_.line) -> $(if ($_.dynamic) { 'DYNAMIC ' + $_.text } else { $_.target + '.' + $_.method })" })
    Add-Mechanism ('hook:' + $h.name) 'hook' $status "$($h.file):$($h.line)" ([IO.Path]::GetFileNameWithoutExtension($h.file)) 'harmony-installer' $ev $h.file `
        'syntax' 'installer declaration plus invocation/patch observations; a callsite is static evidence only, not proof of runtime effect'
    foreach ($p in $pt) {
        if ($p.dynamic -or -not $p.target -or -not $p.method) {
            Add-Unknown "dynamic patch target in $($h.name): $($p.text)" "$($p.ownerFile):$($p.line)"
            Add-Mechanism ("hooktarget:unresolved:$($h.name):$($p.line)") 'hooktarget' 'UNKNOWN' "$($p.ownerFile):$($p.line)" $h.name 'native-target' @($p.text) $p.ownerFile `
                'syntax' 'target expression is not a literal type+method pair; it cannot be bound statically'
        } else {
            $key = "hooktarget:$($p.target).$($p.method)"
            if (Test-SourceType $p.target) {
                Add-Mechanism $key 'hooktarget' 'SOURCE_DECLARED' "$($p.ownerFile):$($p.line)" $h.name 'product-type-target' @($p.text) $p.ownerFile `
                    'syntax' 'target type is declared in the product sources, so native metadata binding does not apply'
            } else {
                Add-Mechanism $key 'hooktarget' 'PENDING_NATIVE_BIND' "$($p.ownerFile):$($p.line)" $h.name 'native-target' @($p.text) $p.ownerFile `
                    'syntax' 'explicit type+method target observed; metadata binding decided later in this run'
                if ($p.paramCount -ne $null) { $byKey[$key].evidence = @($byKey[$key].evidence) + @("arity=$($p.paramCount)") }
                $byKey[$key].typeQualified = ([string]$p.target -match '\.')
                if (-not $byKey[$key].Contains('callSiteTargets')) { $byKey[$key].callSiteTargets = [Collections.Generic.List[object]]::new() }
                $byKey[$key].callSiteTargets.Add([ordered]@{ file = $p.ownerFile; line = $p.line
                    typeText = [string]$p.target; method = [string]$p.method
                    typeArrayMode = [string]$p.typeArrayMode; typeArray = @($p.typeArray); typeArrayText = [string]$p.typeArrayText }) | Out-Null
            }
        }
    }
}

# ---- wire：按声明类型限定作用域
$msgConsts = @($fields | Where-Object { $_.type -match '^\s*(byte|ushort|int|uint)\s*$' -and $_.name -match '^Msg[A-Za-z0-9]+$' })
$leafOwners = [Collections.Hashtable]::new($nameComparer)
foreach ($c in $msgConsts) {
    if (-not $leafOwners.ContainsKey($c.name)) { $leafOwners[$c.name] = [Collections.Generic.List[string]]::new() }
    if (-not $leafOwners[$c.name].Contains($c.ownerType)) { $leafOwners[$c.name].Add($c.ownerType) | Out-Null }
}
$litByName = [Collections.Hashtable]::new($nameComparer)
foreach ($c in @($msgConsts | Where-Object { $_.literal })) {
    if (-not $litByName.ContainsKey($c.name)) { $litByName[$c.name] = [Collections.Generic.List[string]]::new() }
    if (-not $litByName[$c.name].Contains([string]$c.value)) { $litByName[$c.name].Add([string]$c.value) | Out-Null }
}
function Resolve-AliasValue([string]$aliasText) {
    if (-not $aliasText) { return $null }
    $leafName = ($aliasText -split '\.')[-1]
    if (-not $litByName.ContainsKey($leafName)) { return $null }
    $vals = @($litByName[$leafName])
    if ($vals.Count -ne 1) { return $null }
    return $vals[0]
}
$msgCases = @($cases | ForEach-Object {
        $leaf = ($_.label -split '\.')[-1]
        if ($leaf -match '^Msg[A-Za-z0-9]+$') {
            [ordered]@{ label = $_.label; leaf = $leaf; file = $_.file; line = $_.line; method = $_.method
                ownerType = $_.ownerType; ownerFull = $_.ownerFull; namespace = $_.namespace }
        }
    } | Where-Object { $_ })

function Resolve-CaseOwner([hashtable]$c) {
    $prefix = ($c.label -split '\.')[0..([Math]::Max(0, ($c.label -split '\.').Count - 2))] -join '.'
    $cand = @($msgConsts | Where-Object { $_.name -eq $c.leaf })
    if ($cand.Count -eq 0) { return [ordered]@{ resolved = $false; owner = $null; reason = 'no declaration for this case label exists in the product sources' } }
    if ($c.label -ne $c.leaf) {
        $hit = @($cand | Where-Object { $_.ownerType -eq $prefix -or $_.ownerFull.EndsWith('.' + $prefix) -or $_.ownerType.EndsWith('.' + $prefix) })
        if ($hit.Count -eq 1) { return [ordered]@{ resolved = $true; owner = $hit[0].ownerType; reason = "qualified case label $($c.label)" } }
        if ($hit.Count -gt 1) { return [ordered]@{ resolved = $false; owner = $null; reason = "qualified case label $($c.label) matches $(@($hit).Count) declarations" } }
        return [ordered]@{ resolved = $false; owner = $null; reason = "qualified case label $($c.label) does not match any parsed declaration" }
    }
    $local = @($cand | Where-Object { $_.ownerType -eq $c.ownerType })
    if ($local.Count -ge 1) { return [ordered]@{ resolved = $true; owner = $c.ownerType; reason = 'label resolves inside the enclosing type' } }
    $statics = @($staticUsings[$c.file])
    if ($statics.Count -gt 0) {
        $viaStatic = @($cand | Where-Object { $o = $_.ownerType; @($statics | Where-Object { $_ -eq $o -or $_.EndsWith('.' + $o) }).Count -gt 0 })
        if ($viaStatic.Count -eq 1) { return [ordered]@{ resolved = $true; owner = $viaStatic[0].ownerType; reason = 'label resolves through a using-static import' } }
        if ($viaStatic.Count -gt 1) { return [ordered]@{ resolved = $false; owner = $null; reason = 'label matches multiple using-static importers' } }
    }
    $sameFile = @($cand | Where-Object { $_.file -eq $c.file })
    if ($sameFile.Count -eq 1) { return [ordered]@{ resolved = $true; owner = $sameFile[0].ownerType; reason = 'label resolves to the only declaration in the same file' } }
    if ($cand.Count -eq 1) { return [ordered]@{ resolved = $true; owner = $cand[0].ownerType; reason = 'label resolves to the only declaration in the compilation' } }
    return [ordered]@{ resolved = $false; owner = $null
        reason = "unqualified label $($c.leaf) is declared in $(@($leafOwners[$c.leaf]).Count) types (" + (@($leafOwners[$c.leaf]) -join ',') + ') and the switch scope does not disambiguate it' }
}
$caseResolution = [Collections.Generic.List[object]]::new()
foreach ($c in $msgCases) {
    $r = Resolve-CaseOwner $c
    $c.resolved = $r.resolved; $c.owner = $r.owner; $c.reason = $r.reason
    $caseResolution.Add([ordered]@{ label = $c.label; leaf = $c.leaf; file = $c.file; line = $c.line; method = $c.method
        caseOwner = $c.ownerType; resolvedOwner = $r.owner; resolved = $r.resolved; reason = $r.reason }) | Out-Null
    if (-not $r.resolved) {
        Add-Unknown ("case scope unresolved: " + $r.reason) "$($c.file):$($c.line)"
    }
}
$handlerCases = @($msgCases | Where-Object { $_.method -match 'Handle|Process|Dispatch|Receive|OnMessage|Tick|Consume|Apply' })
$validatorCases = @($msgCases | Where-Object { $_.method -match 'Validate|IsComplete|IsShape|Shape|Size|Check' })

foreach ($c in $msgConsts) {
    $mine = @($msgCases | Where-Object { $_.resolved -and $_.owner -eq $c.ownerType -and $_.leaf -eq $c.name })
    $hs = @($mine | Where-Object { $_.method -match 'Handle|Process|Dispatch|Receive|OnMessage|Tick|Consume|Apply' })
    $vs = @($mine | Where-Object { $_.method -match 'Validate|IsComplete|IsShape|Shape|Size|Check' })
    $unresolved = @($msgCases | Where-Object { -not $_.resolved -and $_.leaf -eq $c.name })
    $status = if ($hs.Count -gt 0) { 'HANDLER_CASE_PRESENT' } elseif ($vs.Count -gt 0) { 'VALIDATOR_CASE_PRESENT' }
              elseif ($unresolved.Count -gt 0) { 'CASE_UNRESOLVED' } else { 'DECLARED_ONLY' }
    $why = if ($status -eq 'HANDLER_CASE_PRESENT') { 'a switch case in a handler-shaped method resolves to this declaring type; static evidence only, it does not prove the player-visible effect' }
           elseif ($status -eq 'VALIDATOR_CASE_PRESENT') { 'only shape-validator cases resolve to this declaring type; no handler case was found' }
           elseif ($status -eq 'CASE_UNRESOLVED') { 'a same-named case exists but its switch scope does not resolve to this declaring type' }
           else { 'constant is declared without any case that resolves to this declaring type' }
    if ($status -eq 'DECLARED_ONLY') { Add-Unknown "message $($c.name) has no switch case resolving to $($c.ownerType)" "$($c.file):$($c.line)" }
    $resolvedValue = if ($c.literal) { $c.value } else { Resolve-AliasValue $c.alias }
    if (-not $c.literal -and -not $resolvedValue) { Add-Unknown "message alias $($c.name) = $($c.alias) is not resolvable to a unique literal value" "$($c.file):$($c.line)" }
    $val = if ($c.literal) { $c.value } elseif ($resolvedValue) { $resolvedValue + ' (alias ' + $c.alias + ')' } else { 'alias:' + $c.alias + ' (unresolved)' }
    $ev = @($hs | ForEach-Object { "handler case $($_.file):$($_.line) in $($_.method)" }) +
          @($vs | ForEach-Object { "validator case $($_.file):$($_.line) in $($_.method)" }) +
          @($unresolved | ForEach-Object { "unresolved case $($_.file):$($_.line) in $($_.method)" })
    Add-Mechanism ("wire:" + $c.ownerType + '.' + $c.name) 'wire' $status "$($c.file):$($c.line)" $c.ownerType ("message " + $val) $ev $c.file `
        'syntax' $why
}
# 声明但从未被 case 引用的同名重复声明：逐个登记为独立机制（不同声明类型 = 不同键）
foreach ($c in $msgCases) {
    if ($c.resolved) { continue }
    if (@($msgConsts | Where-Object { $_.name -eq $c.leaf }).Count -eq 0) {
        Add-Unknown "case label $($c.label) has no declaration in the product sources" "$($c.file):$($c.line)"
        Add-Mechanism ("wire-unresolved:" + $c.ownerType + '.' + $c.leaf) 'wire' 'CASE_WITHOUT_DECLARATION' "$($c.file):$($c.line)" $c.ownerType 'message' @("case in $($c.method)") $c.file `
            'semantic-unavailable' 'the case label has no matching constant declaration in the parsed sources'
    }
}

# ---- profile / register / ownercall / state
$profileConsts = @($fields | Where-Object { $_.name -match '^ActiveProfile[A-Za-z]+$' -and $_.literal -and $_.value -match '^0x[0-9A-Fa-f]+$|^\d+$' })
foreach ($p in $profileConsts) {
    $n = if ($p.value -match '^0x') { [Convert]::ToInt32($p.value, 16) } else { [int]$p.value }
    Add-Mechanism ("profile:active-item:$n") 'profile' 'DECLARED_ONLY' "$($p.file):$($p.line)" ([IO.Path]::GetFileNameWithoutExtension($p.file)) "active-item profile $n" @($p.name) $p.file `
        'syntax' 'profile constant is declared; this run does not resolve its consumers, so it is not an implementation claim'
}
$nums = @($profileConsts | ForEach-Object { if ($_.value -match '^0x') { [Convert]::ToInt32($_.value, 16) } else { [int]$_.value } } | Sort-Object -Unique)
if ($nums.Count -ge 2) {
    $profileFiles = ($profileConsts.file | Sort-Object -Unique) -join ', '
    for ($i = 1; $i -le $nums[-1]; $i++) { if ($nums -notcontains $i) { Add-Unknown "active-item profile number $i is not declared (gap in 1..$($nums[-1]))" $profileFiles } }
}
$registerMethods = @($methods | Where-Object { $_.name -match '^Register[A-Za-z0-9]+$' -or $_.name -match '^Adopt[A-Za-z0-9]*Baseline$' })
foreach ($r in $registerMethods) {
    $uses = @($invs | Where-Object { $_.callee -match ('(^|\.)' + [regex]::Escape($r.name) + '$') -and -not ($_.file -eq $r.file -and $_.line -eq $r.line) })
    $status = if ($uses.Count -gt 0) { 'HAS_USE' } else { 'MISSING_USE' }
    if ($status -eq 'MISSING_USE') { Add-Unknown "registration surface $($r.name) has no invocation in src" "$($r.file):$($r.line)" }
    Add-Mechanism ("register:$($r.name)") 'register' $status "$($r.file):$($r.line)" ([IO.Path]::GetFileNameWithoutExtension($r.file)) 'owner/resource-registration' `
        @($uses | Select-Object -First 6 | ForEach-Object { "use $($_.file):$($_.line)" }) $r.file 'syntax' 'declaration plus call sites; a call site is static evidence, not proof of runtime registration'
}
foreach ($u in @($invs | Where-Object { $_.callee -match '^[A-Za-z0-9_.]+\.Register[A-Za-z0-9]+$' })) {
    $parts = $u.callee -split '\.'
    if ($parts.Count -lt 2) { continue }
    $receiver = $parts[-2]; $name = $parts[-1]
    if (Test-SourceType $receiver) {
        Add-Mechanism ("ownercall:$name@$($u.file):$($u.line)") 'ownercall' 'OBSERVED' "$($u.file):$($u.line)" $receiver 'product-type-registration' @($u.callee) $u.file `
            'syntax' 'receiver is a type declared in the product sources'
    } elseif ($receiver -cmatch '^[A-Z]') {
        Add-Mechanism ("ownercall:$name@$($u.file):$($u.line)") 'ownercall' 'OBSERVED' "$($u.file):$($u.line)" $receiver 'unknown-receiver-registration' @($u.callee) $u.file `
            'semantic-unavailable' 'receiver is neither a parsed product type nor a resolvable native type; no semantic model is available in this offline run'
        Add-Unknown "register call receiver $receiver is not resolvable to a product type or a supplied metadata type" "$($u.file):$($u.line)"
    } else {
        Add-Mechanism ("ownercall:$name@$($u.file):$($u.line)") 'ownercall' 'OBSERVED' "$($u.file):$($u.line)" $receiver 'instance-registration' @($u.callee) $u.file `
            'syntax' 'receiver is a lower-case identifier, i.e. an instance/owner adapter call'
    }
}

# ---------------------------------------------------------------- 矩阵组入口 → state 族（纯状态机/时钟/租约）
$matrixRows = [Collections.Generic.List[object]]::new()
$matrixEntryFiles = [Collections.Generic.List[string]]::new()
if ($hasMatrix) {
    $mt = [IO.File]::ReadAllText($MatrixPath)
    foreach ($m in @([regex]::Matches($mt, '(?s)\{(?:(?!\}).)*?"group"\s*:\s*"(?<g>[a-z0-9-]+)".*?"entry"\s*:\s*"(?<e>[^"]+)"'))) {
        $g = $m.Groups['g'].Value; $e = $m.Groups['e'].Value
        $f = (($e -split ':')[0]).Trim()
        $matrixRows.Add([ordered]@{ group = $g; entry = $e; file = $f }) | Out-Null
        if (-not $matrixEntryFiles.Contains($f)) { $matrixEntryFiles.Add($f) | Out-Null }
    }
}
$entryFileSet = @{}
foreach ($f in $matrixEntryFiles) { $entryFileSet[$f] = $true }
# 路径比较：产品里 entry 写 src/X.cs，合成模型里写短名；允许「相等」或「以 /+entry 结尾」。
function Test-RelPath([string]$rel, [string]$entry) {
    $b = ([string]$rel) -replace '\\', '/'
    $x = ([string]$entry) -replace '\\', '/'
    return ($b -eq $x -or $b.EndsWith('/' + $x, [StringComparison]::OrdinalIgnoreCase))
}
function Test-EntryFile([string]$binding) {
    foreach ($f in $matrixEntryFiles) { if (Test-RelPath $binding $f) { return $true } }
    return $false
}
$stateVerb = 'Begin|Complete|Fail|Cancel|Suspend|Resume|Publish|Release|Acquire|Renew|Expire|Lease|Advance|Budget|Deadline|Reconcile|Commit|Adopt|Apply|Tick|Start|Stop|Try|Restore|Capture'
foreach ($f in $matrixEntryFiles) {
    $inSource = @($srcFiles | Where-Object { Test-RelPath ($_.FullName.Substring($repo.Length + 1)) $f })
    if ($inSource.Count -eq 0) { continue }
    $frel = ($inSource[0].FullName.Substring($repo.Length + 1)).Replace('\', '/')
    $group = @($matrixRows | Where-Object { Test-RelPath $_.file $f } | ForEach-Object { $_.group } | Sort-Object -Unique)
    foreach ($m in @($methods | Where-Object { (Test-RelPath $_.file $f) -and $_.name -match $stateVerb })) {
        Add-Mechanism ("state:$($m.ownerType).$($m.name)") 'state' 'SURFACE_ONLY' "$($frel):$($m.line)" $m.ownerType `
            ("declared surface for group " + ($group -join ',')) @("declaration $($frel):$($m.line)") $frel `
            'syntax' 'state/clock/lease semantics are NOT modeled by this catalogue; the declaration is recorded as an explainable entry, not as implementation or absence'
    }
}

# ---------------------------------------------------------------- 原生元数据绑定（精确类型 + 精确签名 + 歧义）
# v3 规则（主审 I10 要求）：
#   * 类型只按精确名字匹配：完全限定名比对全名；简单名比对各程序集里的短名并要求唯一。
#     **绝不按叶子名回退**（WrongNamespace.Native 不许绑到 Example.Native）。
#   * 方法按调用点可静态确定的签名解析：Type.EmptyTypes => 0 参数；字面量 Type[] => 精确参数类型序列；
#     没有显式签名而存在多个重载 => AMBIGUOUS_OVERLOADS（永不挑第一个）。
#   * 派生/基类同时声明同名方法 => AMBIGUOUS_HIDING；泛型方法或非字面量签名 => UNKNOWN。
#   * 身份 = 声明类型 + 方法 + 完整参数类型 + 泛型参数个数 + flags + 所属程序集 sha256 + MVID + type/method token。
$nativeTypes = [Collections.Hashtable]::new($nameComparer)          # fullName -> List<entry>（跨程序集同名并存，用于歧义判定；Ordinal 精确）
$nativeBySimple = [Collections.Hashtable]::new($nameComparer)       # simpleName -> List<fullName>（Ordinal 精确）
$nativeAssemblies = [Collections.Generic.List[object]]::new()
function Add-NativeAssembly([string]$path) {
    $def = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($path)
    $sha = Get-Sha $path
    $mvid = [string]$def.MainModule.Mvid
    $count = 0
    $typeIndex = [Collections.Hashtable]::new($nameComparer)
    $queue = [Collections.Generic.Queue[object]]::new()
    foreach ($t in $def.MainModule.Types) { $queue.Enqueue($t) }
    while ($queue.Count -gt 0) {
        $type = $queue.Dequeue()
        $entry = [ordered]@{ fullName = $type.FullName; simpleName = $type.Name; namespace = $type.Namespace
            assemblySha = $sha; assemblyMvid = $mvid; typeToken = $type.MetadataToken.ToInt32()
            base = if ($type.BaseType) { $type.BaseType.FullName } else { $null }
            baseScopeKind = $null; baseScopeName = $null; baseScopeMvid = $null
            methods = [Collections.Hashtable]::new($nameComparer) }
        if ($type.BaseType) {
            # v4（主审 I11 反例）：base 只留 FullName 会丢程序集 scope，同名类型就会互相顶替。
            # 必须记录真实 scope 身份：同模块 / AssemblyNameReference 全名 / 其它不可解析。
            $bs = $type.BaseType.Scope
            if ($bs -is [Mono.Cecil.ModuleDefinition]) {
                $entry.baseScopeKind = 'module'; $entry.baseScopeMvid = [string]$bs.Mvid
            } elseif ($bs -is [Mono.Cecil.AssemblyNameReference]) {
                $entry.baseScopeKind = 'assembly'; $entry.baseScopeName = [string]$bs.FullName
            } elseif ($bs -is [Mono.Cecil.TypeReference]) {
                $entry.baseScopeKind = 'nested'
            } else {
                $entry.baseScopeKind = 'unresolvable'
            }
        }
        foreach ($m in $type.Methods) {
            $pnames = [Collections.Generic.List[string]]::new()
            foreach ($p in $m.Parameters) { $pnames.Add([string]$p.ParameterType.FullName) | Out-Null }
            $md = [ordered]@{ name = $m.Name; declaringType = $type.FullName; declaringSimple = $type.Name
                parameterTypes = @($pnames); paramCount = $m.Parameters.Count; genericArity = $m.GenericParameters.Count
                token = $m.MetadataToken.ToInt32(); isStatic = $m.IsStatic; isVirtual = $m.IsVirtual
                isAbstract = $m.IsAbstract; isPublic = $m.IsPublic; hasBody = $m.HasBody
                assemblySha = $sha; assemblyMvid = $mvid }
            if (-not $entry.methods.ContainsKey($m.Name)) { $entry.methods[$m.Name] = [Collections.Generic.List[object]]::new() }
            $entry.methods[$m.Name].Add($md) | Out-Null
            $count++
        }
        if (-not $nativeTypes.ContainsKey($type.FullName)) { $nativeTypes[$type.FullName] = [Collections.Generic.List[object]]::new() }
        $nativeTypes[$type.FullName].Add($entry) | Out-Null
        if (-not $typeIndex.ContainsKey($type.FullName)) { $typeIndex[$type.FullName] = $entry }
        if (-not $nativeBySimple.ContainsKey($type.Name)) { $nativeBySimple[$type.Name] = [Collections.Generic.List[string]]::new() }
        if (-not $nativeBySimple[$type.Name].Contains($type.FullName)) { $nativeBySimple[$type.Name].Add($type.FullName) | Out-Null }
        foreach ($nt in $type.NestedTypes) { $queue.Enqueue($nt) }
    }
    $nativeAssemblies.Add([ordered]@{ path = $path; name = [string]$def.Name.FullName; sha256 = $sha; mvid = $mvid; types = $count; typeIndex = $typeIndex }) | Out-Null
    return $count
}
$assemblyInfo = $null
if ($assembly) {
    try {
        $null = Add-NativeAssembly $assembly
        $mainEntry = $null
        foreach ($e in $nativeAssemblies) { if ([string]$e.path -eq [string]$assembly) { $mainEntry = $e; break } }
        if ($null -eq $mainEntry) { throw "main assembly was not indexed: $assembly" }
        $methodTotal = 0
        foreach ($list in $nativeTypes.Values) {
            foreach ($te in @($list)) {
                foreach ($ml in $te.methods.Values) { $methodTotal += @($ml).Count }
            }
        }
        $assemblyInfo = [ordered]@{ path = $assembly; sha256 = $mainEntry.sha256; mvid = $mainEntry.mvid
            bytes = (Get-Item -LiteralPath $assembly).Length; types = $mainEntry.types; methods = $methodTotal
            reader = 'Mono.Cecil metadata only (no IL execution, no decompilation)' }
    } catch { Add-Unknown ("native metadata unreadable: " + $_.Exception.Message) $assembly }
}
foreach ($ra in @($refAssemblies)) {
    try { $null = Add-NativeAssembly $ra } catch { Add-Unknown ("reference assembly unreadable: " + $_.Exception.Message) $ra }
}
function Get-NativeTypeCandidates([string]$typeText) {
    $out = [Collections.Generic.List[object]]::new()
    if ($typeText -match '\.') {
        if ($nativeTypes.ContainsKey($typeText)) { foreach ($e in $nativeTypes[$typeText]) { $out.Add($e) | Out-Null } }
    } else {
        if ($nativeBySimple.ContainsKey($typeText)) {
            foreach ($f in $nativeBySimple[$typeText]) { foreach ($e in $nativeTypes[$f]) { $out.Add($e) | Out-Null } }
        }
    }
    return @($out)
}
function Normalize-TypeName([string]$t) {
    if (-not $t) { return '' }
    $x = (($t.Trim()) -replace '^global::', '')
    # C# 关键字别名只在全小写时成立（int 是别名，Int/INT 不是）→ 关键字表必须 Ordinal。
    $map = [Collections.Hashtable]::new($nameComparer)
    $map['int'] = 'System.Int32'; $map['string'] = 'System.String'; $map['bool'] = 'System.Boolean'
    $map['byte'] = 'System.Byte'; $map['sbyte'] = 'System.SByte'; $map['short'] = 'System.Int16'
    $map['ushort'] = 'System.UInt16'; $map['uint'] = 'System.UInt32'; $map['long'] = 'System.Int64'
    $map['ulong'] = 'System.UInt64'; $map['float'] = 'System.Single'; $map['double'] = 'System.Double'
    $map['char'] = 'System.Char'; $map['object'] = 'System.Object'; $map['void'] = 'System.Void'
    if ($map.ContainsKey($x)) { return $map[$x] }
    return $x
}
function Test-NativeSignature($method, $spec) {
    if ($spec.mode -eq 'unknown') { return 'unknown' }
    if ($spec.mode -eq 'none') { return $true }
    if ($spec.mode -eq 'empty') { return ($method.paramCount -eq 0) }
    if (@($spec.types | Where-Object { $_.kind -ne 'typeof' }).Count -gt 0) { return 'unknown' }
    if (@($spec.types).Count -ne $method.paramCount) { return $false }
    for ($i = 0; $i -lt @($spec.types).Count; $i++) {
        $want = Normalize-TypeName ([string]@($spec.types)[$i].text)
        $have = Normalize-TypeName ([string]$method.parameterTypes[$i])
        if (-not (Test-SameName $want $have)) { return $false }   # 参数类型名 Ordinal 精确
    }
    return $true
}
function Describe-Spec($spec) {
    if ($spec.mode -eq 'empty') { return ' (Type.EmptyTypes => 0 parameters)' }
    if ($spec.mode -eq 'literal-array') { return ' (Type[] {' + ((@($spec.types) | ForEach-Object { $_.text }) -join ', ') + '})' }
    if ($spec.mode -eq 'unknown') { return ' (non-literal Type[] at the call site)' }
    return ' (no explicit Type[] at the call site)'
}
function Resolve-NativeMethod($target) {
    $spec = $target.spec
    $res = [ordered]@{ status = 'UNKNOWN'; reason = $null; resolvedType = $null; declaringType = $null
        method = [string]$target.method; parameterTypes = @(); genericArity = $null; token = $null; typeToken = $null
        isStatic = $null; isVirtual = $null; isAbstract = $null; isPublic = $null; hasBody = $null; depth = $null
        assemblySha = $null; assemblyMvid = $null; candidates = @(); chainComplete = $null; chainStop = $null }
    $cands = @(Get-NativeTypeCandidates ([string]$target.typeText))
    if ($cands.Count -eq 0) {
        $res.reason = "type '$($target.typeText)' has no exact (case-sensitive) name match in the supplied metadata; no leaf-name fallback is performed, and other assemblies were not supplied, so it cannot be called absent"
        return $res
    }
    $distinct = @($cands | ForEach-Object { $_.assemblyMvid + '|' + $_.fullName } | Sort-Object -Unique -CaseSensitive)
    if ($distinct.Count -gt 1) {
        $res.status = 'AMBIGUOUS_TYPE'
        $res.reason = "type '$($target.typeText)' matches $($distinct.Count) distinct type definitions in the supplied assemblies: " + ($distinct -join ', ')
        $res.candidates = @($cands | ForEach-Object { [ordered]@{ fullName = $_.fullName; assemblySha = $_.assemblySha; assemblyMvid = $_.assemblyMvid; typeToken = $_.typeToken } })
        return $res
    }
    $type = @($cands)[0]
    $res.resolvedType = $type.fullName; $res.declaringType = $type.fullName
    $res.assemblySha = $type.assemblySha; $res.assemblyMvid = $type.assemblyMvid; $res.typeToken = $type.typeToken
    $res.depth = 0
    if ($spec.mode -eq 'unknown') {
        $res.reason = 'the call site passes a non-literal type array, so the exact signature cannot be fixed statically: ' + [string]$spec.text
        return $res
    }
    $cur = $type; $depth = 0
    $levels = [Collections.Generic.List[object]]::new()
    $chainComplete = $true; $chainStop = $null
    $visited = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $null = $visited.Add(([string]$cur.assemblyMvid + '|' + [string]$cur.fullName))
    while ($true) {
        if ($cur.methods.ContainsKey($target.method)) { $levels.Add([ordered]@{ type = $cur; depth = $depth }) | Out-Null }
        if (-not $cur.base) {
            # 真正的类型系统根以 BaseType 为空为准（System.Object 在真实 BCL 里就是 BaseType 为空）。
            # 绝不能把"基类型 FullName 等于自己"当成正常根：不同程序集可以有同名类型。
            $chainStop = 'the chain ends at a type whose BaseType is empty (type-system root)'
            break
        }
        if ($depth -ge 12) { $chainComplete = $false; $chainStop = 'the base chain exceeded 12 levels'; break }
        $baseName = [string]$cur.base
        $next = $null
        if ($cur.baseScopeKind -eq 'module') {
            $ownerAsm = $null
            foreach ($e in $nativeAssemblies) { if ([string]$e.mvid -eq [string]$cur.baseScopeMvid) { $ownerAsm = $e; break } }
            if ($null -eq $ownerAsm) {
                $chainComplete = $false
                $chainStop = "base type '$baseName' is declared in module $($cur.baseScopeMvid), which was not supplied"
                break
            }
            $next = $ownerAsm.typeIndex[$baseName]
            if ($null -eq $next) {
                $chainComplete = $false
                $chainStop = "base type '$baseName' is not declared in its own module $($cur.baseScopeMvid)"
                break
            }
        } elseif ($cur.baseScopeKind -eq 'assembly') {
            # 按真实 AssemblyNameReference 身份解析（name/version/culture/PublicKeyToken 全名比对），
            # 绝不按类型名字在所有已供给程序集里兜底挑选。
            $scopeMatches = @($nativeAssemblies | Where-Object { Test-SameName ([string]$_.name) ([string]$cur.baseScopeName) })
            if ($scopeMatches.Count -eq 0) {
                $chainComplete = $false
                $chainStop = "base type '$baseName' requires assembly scope '$($cur.baseScopeName)', which was not supplied"
                break
            }
            if ($scopeMatches.Count -gt 1) {
                $chainComplete = $false
                $chainStop = "assembly scope '$($cur.baseScopeName)' matches $($scopeMatches.Count) supplied assemblies, so the chain cannot be followed unambiguously"
                break
            }
            $next = $scopeMatches[0].typeIndex[$baseName]
            if ($null -eq $next) {
                $chainComplete = $false
                $chainStop = "base type '$baseName' is not declared in the scoped assembly '$($cur.baseScopeName)'"
                break
            }
        } else {
            $chainComplete = $false
            $chainStop = "the scope of base type '$baseName' is '$($cur.baseScopeKind)' and cannot be resolved from the supplied assemblies"
            break
        }
        $key = [string]$next.assemblyMvid + '|' + [string]$next.fullName
        if (-not $visited.Add($key)) {
            $chainComplete = $false
            $chainStop = "the base chain revisits '$($next.fullName)' (cycle or a same-named type in another assembly), so it cannot be proven complete"
            break
        }
        $cur = $next; $depth++
    }
    $res.chainComplete = $chainComplete; $res.chainStop = $chainStop
    if ($levels.Count -eq 0) {
        if (-not $chainComplete) {
            $res.status = 'UNKNOWN'
            $res.reason = "the exact type is present but its base chain could not be walked completely ($chainStop), so the absence of method '$($target.method)' cannot be asserted"
            return $res
        }
        $res.status = 'NOT_FOUND_IN_METADATA'
        $res.reason = "the exact type is present and its whole base chain was walked inside the supplied metadata, but method '$($target.method)' is not declared on it or on any base type"
        return $res
    }
    if ($levels.Count -gt 1) {
        $res.status = 'AMBIGUOUS_HIDING'
        $res.reason = "method '$($target.method)' is declared on $($levels.Count) levels of the base chain, so member hiding/override cannot be decided statically: " + ((@($levels) | ForEach-Object { $_.type.fullName + '@depth' + $_.depth }) -join ', ')
        $res.candidates = @($levels | ForEach-Object { [ordered]@{ declaringType = $_.type.fullName; depth = $_.depth } })
        return $res
    }
    $level = @($levels)[0]; $owner = $level.type; $depth = $level.depth
    $res.declaringType = $owner.fullName; $res.depth = $depth
    $res.assemblySha = $owner.assemblySha; $res.assemblyMvid = $owner.assemblyMvid; $res.typeToken = $owner.typeToken
    $overloads = @($owner.methods[$target.method])
    $matched = [Collections.Generic.List[object]]::new()
    $sawUnknown = $false
    foreach ($m in $overloads) {
        $verdict = Test-NativeSignature $m $spec
        # 注意：$true -eq 'unknown' 会被 PowerShell 强转成 $true，必须先判类型
        if ($verdict -is [string]) { $sawUnknown = $true; continue }
        if ($verdict -eq $true) { $matched.Add($m) | Out-Null }
    }
    if ($sawUnknown -and $matched.Count -eq 0) {
        $res.reason = 'the call-site type array contains non-literal elements, so no exact signature can be fixed'
        return $res
    }
    if ($matched.Count -eq 0) {
        if (-not $chainComplete) {
            # 本层同名但签名不匹配、且 base 链没走完：更深或别的程序集的基类可能声明匹配重载，
            # 局部未匹配不能推断全链缺失（主审 I11 静态复查要求）。
            $res.status = 'UNKNOWN'
            $res.reason = "name '$($target.method)' exists on $($owner.fullName) with $($overloads.Count) overload(s) but none matches the statically known call-site signature" + (Describe-Spec $spec) + "; the base chain could not be walked completely ($chainStop), so a base type may still declare a matching overload and absence cannot be asserted"
            return $res
        }
        $res.status = 'NOT_FOUND_IN_METADATA'
        $res.reason = "name exists on $($owner.fullName) with $($overloads.Count) overload(s), but none matches the statically known call-site signature" + (Describe-Spec $spec) + "; the whole base chain was walked inside the supplied metadata, so no matching overload exists on it either"
        return $res
    }
    if ($matched.Count -gt 1) {
        $res.status = 'AMBIGUOUS_OVERLOADS'
        $res.reason = "$($matched.Count) overloads on $($owner.fullName) match the statically known call-site information" + (Describe-Spec $spec) + '; the first overload is never chosen'
        $res.candidates = @($matched | ForEach-Object { [ordered]@{ declaringType = $_.declaringType; parameterTypes = @($_.parameterTypes)
            genericArity = $_.genericArity; token = $_.token; assemblyMvid = $_.assemblyMvid } })
        return $res
    }
    $m0 = @($matched)[0]
    $res.parameterTypes = @($m0.parameterTypes); $res.genericArity = $m0.genericArity; $res.token = $m0.token
    $res.isStatic = $m0.isStatic; $res.isVirtual = $m0.isVirtual; $res.isAbstract = $m0.isAbstract
    $res.isPublic = $m0.isPublic; $res.hasBody = $m0.hasBody
    if ($m0.genericArity -gt 0) {
        $res.status = 'UNKNOWN'
        $res.reason = "the only signature match is a generic method (generic arity $($m0.genericArity)) and the call site supplies no type arguments, so the exact metadata target cannot be fixed"
        return $res
    }
    $res.status = if ($depth -eq 0) { 'BOUND_NATIVE' } else { 'BOUND_NATIVE_INHERITED' }
    $res.reason = if ($depth -eq 0) { 'exact type + exact signature resolved in the supplied metadata' } else { "exact signature resolved on base type $($owner.fullName) at inheritance depth $depth" }
    return $res
}
$nativeChecked = 0; $nativeBound = 0; $nativeInherited = 0; $nativeMissing = 0; $nativeUnknown = 0; $nativeAmbiguous = 0
foreach ($k in @($byKey.Keys)) {
    $m = $byKey[$k]
    if ($m.status -ne 'PENDING_NATIVE_BIND') { continue }
    if (-not $k.StartsWith('hooktarget:')) { continue }
    $rest = $k.Substring('hooktarget:'.Length)
    $dot = $rest.LastIndexOf('.')
    if ($dot -lt 1) { $m.status = 'UNKNOWN'; $m.why = 'target key has no type qualification'; continue }
    $typeName = $rest.Substring(0, $dot); $methodName = $rest.Substring($dot + 1)
    $nativeChecked++
    if ($null -eq $assemblyInfo) {
        $m.status = 'UNKNOWN'; $m.why = 'no native metadata was available, so the target stays unknown'
        $nativeUnknown++
        Add-Unknown "native metadata unavailable for $typeName.$methodName" $m.entry
        continue
    }
    # 每个调用点独立解析（同一 key 可能有多个调用点、不同 Type[]）；聚合结论取最保守的那个。
    $siteResults = [Collections.Generic.List[object]]::new()
    $siteResolutions = [Collections.Generic.List[object]]::new()
    foreach ($ct in @($m.callSiteTargets)) {
        $spec = [ordered]@{ mode = [string]$ct.typeArrayMode; types = @($ct.typeArray); text = [string]$ct.typeArrayText }
        $r = Resolve-NativeMethod ([ordered]@{ typeText = [string]$ct.typeText; method = [string]$ct.method; spec = $spec })
        $siteResolutions.Add($r) | Out-Null
        $siteResults.Add([ordered]@{ file = $ct.file; line = $ct.line; typeText = $ct.typeText; method = $ct.method
            typeArrayMode = $ct.typeArrayMode; typeArrayText = $ct.typeArrayText; status = $r.status
            declaringType = $r.declaringType; parameterTypes = @($r.parameterTypes); token = $r.token
            assemblySha256 = $r.assemblySha; assemblyMvid = $r.assemblyMvid; reason = $r.reason
            chainComplete = $r.chainComplete; chainStop = $r.chainStop }) | Out-Null
    }
    $boundSites = @($siteResolutions | Where-Object { $_.status -in @('BOUND_NATIVE', 'BOUND_NATIVE_INHERITED') })
    $uniqueBound = @($boundSites | ForEach-Object { $_.assemblyMvid + '|' + $_.declaringType + '|' + $_.token } | Sort-Object -Unique -CaseSensitive)
    $aggregate = $null
    if ($boundSites.Count -gt 0 -and $uniqueBound.Count -eq 1) { $aggregate = @($boundSites)[0] }
    elseif ($uniqueBound.Count -gt 1) {
        $aggregate = [ordered]@{ status = 'AMBIGUOUS_OVERLOADS'; declaringType = $null; parameterTypes = @(); token = $null
            assemblySha = $null; assemblyMvid = $null; typeToken = $null; depth = $null; genericArity = $null
            reason = "call sites on the same mechanism key resolve to $($uniqueBound.Count) different metadata methods: " + ($uniqueBound -join ', ')
            candidates = @($boundSites | ForEach-Object { [ordered]@{ declaringType = $_.declaringType; token = $_.token; parameterTypes = @($_.parameterTypes) } }) }
    } else {
        $amb = @($siteResolutions | Where-Object { $_.status -like 'AMBIGUOUS_*' })
        if ($amb.Count -gt 0) { $aggregate = @($amb | Sort-Object { switch ($_.status) { 'AMBIGUOUS_TYPE' { 0 } 'AMBIGUOUS_HIDING' { 1 } default { 2 } } })[0] }
        else {
            $unk = @($siteResolutions | Where-Object { $_.status -eq 'UNKNOWN' })
            if ($unk.Count -gt 0) { $aggregate = @($unk)[0] } else { $aggregate = @($siteResolutions)[0] }
        }
    }
    $m.status = [string]$aggregate.status
    $m.nativeIdentity = [ordered]@{ assemblySha256 = $aggregate.assemblySha; assemblyMvid = $aggregate.assemblyMvid
        requestedType = $typeName; resolvedType = $aggregate.resolvedType; declaringType = $aggregate.declaringType
        method = $methodName; parameterTypes = @($aggregate.parameterTypes); parameterCount = @($aggregate.parameterTypes).Count
        genericArity = $aggregate.genericArity; typeToken = $aggregate.typeToken; methodToken = $aggregate.token
        isStatic = $aggregate.isStatic; isVirtual = $aggregate.isVirtual; isAbstract = $aggregate.isAbstract
        depth = $aggregate.depth; status = $aggregate.status
        baseChainComplete = $aggregate.chainComplete; baseChainStop = $aggregate.chainStop
        resolvedOn = if ($null -ne $aggregate.depth) { if ([int]$aggregate.depth -eq 0) { 'declaring type' } else { 'base chain' } } else { $null } }
    $m.nativeResolution = [ordered]@{ rule = 'exact type name (no leaf fallback) + exact call-site signature; ambiguity is reported instead of guessing'
        callSites = @($siteResults)
        candidates = @($aggregate.candidates)
        mixedCallSites = (($siteResults | ForEach-Object { $_.status } | Sort-Object -Unique).Count -gt 1) }
    $m.why = $aggregate.reason
    $m.evidence = @($m.evidence) + @("metadata: assembly=$($aggregate.assemblySha) mvid=$($aggregate.assemblyMvid) declaring=$($aggregate.declaringType) method=$methodName($((@($aggregate.parameterTypes) -join ','))) token=$($aggregate.token) status=$($aggregate.status)")
    switch ($m.status) {
        'BOUND_NATIVE' { $nativeBound++; $m.evidenceGrade = 'metadata' }
        'BOUND_NATIVE_INHERITED' { $nativeBound++; $nativeInherited++; $m.evidenceGrade = 'metadata' }
        'NOT_FOUND_IN_METADATA' { $nativeMissing++ }
        'AMBIGUOUS_OVERLOADS' { $nativeAmbiguous++ ; Add-Unknown ("native target ambiguous: " + $aggregate.reason) $m.entry }
        'AMBIGUOUS_TYPE' { $nativeAmbiguous++ ; Add-Unknown ("native target ambiguous: " + $aggregate.reason) $m.entry }
        'AMBIGUOUS_HIDING' { $nativeAmbiguous++ ; Add-Unknown ("native target ambiguous: " + $aggregate.reason) $m.entry }
        default { $nativeUnknown++; Add-Unknown ("native target unresolved: " + $aggregate.reason) $m.entry }
    }
}

# ---------------------------------------------------------------- 原生身份断言
# 断言核对的是"精确类型/方法/参数个数/元数据 token 是否真的解析出来"，
# 不是"名字在文件里出现过"；任一字段不符即记失败（-Strict 下非 0）。
$identityChecked = 0
foreach ($a in $identityAssertions) {
    $identityChecked++
    $akey = [string]$a.key
    if (-not $byKey.Contains($akey)) { $identityFailures.Add("NATIVE_IDENTITY_KEY_MISSING: $akey") | Out-Null; continue }
    $mech = $byKey[$akey]
    $ni = $mech.nativeIdentity
    if ($null -eq $ni) { $identityFailures.Add("NATIVE_IDENTITY_ABSENT: $akey has no metadata identity") | Out-Null; continue }
    $fields = @($a.PSObject.Properties | ForEach-Object { $_.Name })
    if ($fields -contains 'status' -and [string]$ni.status -ne [string]$a.status) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey status expected '$($a.status)' actual '$($ni.status)'") | Out-Null }
    if ($fields -contains 'resolvedType' -and [string]$ni.resolvedType -ne [string]$a.resolvedType) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey resolvedType expected '$($a.resolvedType)' actual '$($ni.resolvedType)'") | Out-Null }
    if ($fields -contains 'declaringType' -and [string]$ni.declaringType -ne [string]$a.declaringType) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey declaringType expected '$($a.declaringType)' actual '$($ni.declaringType)'") | Out-Null }
    if ($fields -contains 'method' -and [string]$ni.method -ne [string]$a.method) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey method expected '$($a.method)' actual '$($ni.method)'") | Out-Null }
    if ($fields -contains 'parameters' -and [string]$ni.parameterCount -ne [string]$a.parameters) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey parameters expected '$($a.parameters)' actual '$($ni.parameterCount)'") | Out-Null }
    if ($fields -contains 'parameterTypes') {
        $want = (@($a.parameterTypes) -join ',')
        $have = (@($ni.parameterTypes) -join ',')
        if ($want -ne $have) { $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey parameterTypes expected '[$want]' actual '[$have]'") | Out-Null }
    }
    if ($fields -contains 'tokenPresent' -and ([bool]$a.tokenPresent) -ne ($null -ne $ni.methodToken)) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey token present expected '$($a.tokenPresent)' actual '$($null -ne $ni.methodToken)'") | Out-Null }
    if ($fields -contains 'assemblyShaPresent' -and ([bool]$a.assemblyShaPresent) -ne (([string]$ni.assemblySha256).Length -eq 64)) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey assemblySha256 present expected '$($a.assemblyShaPresent)' actual '$($ni.assemblySha256)'") | Out-Null }
    if ($fields -contains 'assemblyMvidPresent' -and ([bool]$a.assemblyMvidPresent) -ne (([string]$ni.assemblyMvid).Length -gt 0)) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey assemblyMvid present expected '$($a.assemblyMvidPresent)' actual '$($ni.assemblyMvid)'") | Out-Null }
    if ($fields -contains 'candidateCount') {
        $n = @($mech.nativeResolution.candidates).Count
        if ([int]$a.candidateCount -ne $n) { $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey candidateCount expected '$($a.candidateCount)' actual '$n'") | Out-Null }
    }
    if ($fields -contains 'reasonMatch' -and ([string]$ni.status -eq '' -or ([string]$mech.why) -notmatch [string]$a.reasonMatch)) {
        $identityFailures.Add("NATIVE_IDENTITY_MISMATCH: $akey reason expected to match '$($a.reasonMatch)' actual '$($mech.why)'") | Out-Null }
}
foreach ($f in $identityFailures) { $failures.Add($f) | Out-Null }

# ---------------------------------------------------------------- 组覆盖（无覆盖率结论）
$groupCoverage = [ordered]@{}
if ($hasMatrix) {
    $groups = @($matrixRows | ForEach-Object { $_.group } | Sort-Object -Unique)
    foreach ($g in $groups) {
        $rows = @($matrixRows | Where-Object { $_.group -eq $g })
        $files = @($rows | ForEach-Object { $_.file } | Sort-Object -Unique)
        $keyed = @($byKey.Values | Where-Object {
                if ($_.kind -eq 'state') { return $false }
                foreach ($f in $files) { if (Test-RelPath $_.sourceBinding[0] $f) { return $true } }
                return $false
            })
        $surface = @($byKey.Values | Where-Object {
                if ($_.kind -ne 'state') { return $false }
                foreach ($f in $files) { if (Test-RelPath $_.sourceBinding[0] $f) { return $true } }
                return $false
            })
        $missingFiles = @($files | Where-Object { $f = $_; @($srcFiles | Where-Object { Test-RelPath ($_.FullName.Substring($repo.Length + 1)) $f }).Count -eq 0 })
        $groupCoverage[$g] = [ordered]@{ matrixRows = $rows.Count; entryFiles = $files.Count; entryFilesMissingFromSource = $missingFiles
            familyKeyed = $keyed.Count; stateSurface = $surface.Count
            status = if ($keyed.Count -gt 0) { 'FAMILY_BOUND_SURFACE' } elseif ($surface.Count -gt 0) { 'SURFACE_ONLY_UNMODELED_SEMANTICS' } else { 'UNMODELED' }
            note = 'counts are candidate-catalogue entries bound by file, not verified coverage of the acceptance rows' }
        if ($keyed.Count -eq 0) {
            $modelGaps.Add([ordered]@{ group = $g; entryFiles = $files
                reason = if ($surface.Count -gt 0) { 'no family in this catalogue models the entry semantics; only declared surfaces are recorded' } else { 'no candidate of any family is bound to the entry files; this is a catalogue model gap, not proof that the product lacks the mechanism' } }) | Out-Null
        }
    }
    if ($groups.Count -lt 8) { $failures.Add("MATRIX_GROUP_COUNT: parsed $($groups.Count) group ids, expected the frozen 8") | Out-Null }
    foreach ($f in $matrixEntryFiles) {
        $exists = @($srcFiles | Where-Object { Test-RelPath ($_.FullName.Substring($repo.Length + 1)) $f }).Count -gt 0
        if (-not $exists) { $failures.Add("MATRIX_ENTRY_FILE_MISSING: matrix entry file not found under the source root: $f") | Out-Null }
    }
} else { $failures.Add('MATRIX_MISSING: group cross-check impossible') | Out-Null }

# ---------------------------------------------------------------- 文件级交集（明确不是覆盖率）
$fileIntersection = [ordered]@{ mechanismsTotal = $byKey.Count; boundToMatrixEntryFiles = 0; note = 'file-level intersection only: it counts candidates whose source file also appears as a matrix entry file. It does NOT verify that any acceptance row validates them, and it is not a coverage, completion or denominator ratio.' }
foreach ($m in $byKey.Values) {
    if (Test-EntryFile $m.sourceBinding[0]) { $fileIntersection['boundToMatrixEntryFiles'] = $fileIntersection['boundToMatrixEntryFiles'] + 1 }
}

# ---------------------------------------------------------------- 定稿
foreach ($spec in @(@{ expect = $MatrixExpectSha; path = $MatrixPath; label = 'MATRIX' },
                    @{ expect = $NativeExpectSha; path = $AssemblyPath; label = 'NATIVE_ASSEMBLY' })) {
    if (-not $spec.expect) { continue }
    if (-not $spec.path -or -not (Test-Path -LiteralPath $spec.path)) { $failures.Add("$($spec.label)_SHA_UNCHECKABLE: input path missing") | Out-Null; continue }
    $actual = (Get-FileHash -LiteralPath $spec.path -Algorithm SHA256).Hash
    if ($actual -ne ([string]$spec.expect).ToUpperInvariant()) { $failures.Add("$($spec.label)_SHA_MISMATCH: expected $(([string]$spec.expect).ToUpperInvariant()) actual $actual") | Out-Null }
}
foreach ($d in @($byKey.Values | Where-Object { @($_.statusConflicts).Count -gt 0 })) {
    $failures.Add("STATUS_CONFLICT: $($d.key) :: " + (@($d.statusConflicts) -join ',')) | Out-Null
}
$syntaxErrors | ForEach-Object { $failures.Add("SYNTAX_ERROR: $($_.file) :: $($_.error)") | Out-Null }
$statusCounts = [ordered]@{}
foreach ($m in $byKey.Values) { $k = [string]$m.status; if (-not $statusCounts.Contains($k)) { $statusCounts[$k] = 0 }; $statusCounts[$k]++ }

$catalog = [ordered]@{
    schema = 'issue14-mechanism-catalog-v2'
    catalogIsNotDenominator = $true
    coverageClaim = 'none'
    partial = $true
    denominatorKnown = $false
    notCompletion = $true
    title = 'mechanism candidate catalogue (not a denominator, not a coverage measurement)'
    mode = if ($synthetic) { 'synthetic-model' } else { 'current-product' }
    generatedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
    pump = 'Roslyn syntax + Mono.Cecil read-only metadata; no execution, no decompilation, no Unity, no game start'
    evidenceGrades = [ordered]@{
        syntax = 'observed in parsed source text (declaration, case label, call site)'
        metadata = 'resolved in supplied read-only assembly metadata: exact type name (no leaf fallback) + exact call-site signature (Type.EmptyTypes / literal Type[]) + declaring type + full parameter types + assembly sha256 + MVID + type/method token; ambiguity and generics stay UNKNOWN/AMBIGUOUS'
        'semantic-unavailable' = 'the syntactic fact exists but its scope/type cannot be resolved offline'
    }
    parsers = $parsers
    inputs = $inputs
    assembly = $assemblyInfo
    counts = [ordered]@{
        parsedFiles = $srcFiles.Count; parsedNodes = $parsedNodes; parsedMethods = $methods.Count; parsedFields = $fields.Count
        parsedCases = $cases.Count; parsedInvocations = $invs.Count; parsedPatches = $patches.Count; parsedTypes = $typeDecls.Count
        mechanisms = $byKey.Count
        hooks = @($byKey.Values | Where-Object { $_.kind -eq 'hook' }).Count
        hookTargets = @($byKey.Values | Where-Object { $_.kind -eq 'hooktarget' }).Count
        wireMessages = @($byKey.Values | Where-Object { $_.kind -eq 'wire' }).Count
        wireDeclarations = $msgConsts.Count
        profiles = @($byKey.Values | Where-Object { $_.kind -eq 'profile' }).Count
        registers = @($byKey.Values | Where-Object { $_.kind -eq 'register' }).Count
        ownercalls = @($byKey.Values | Where-Object { $_.kind -eq 'ownercall' }).Count
        stateSurfaces = @($byKey.Values | Where-Object { $_.kind -eq 'state' }).Count
        nativeChecked = $nativeChecked; nativeBound = $nativeBound; nativeInherited = $nativeInherited
    nativeMissing = $nativeMissing; nativeUnknown = $nativeUnknown; nativeAmbiguous = $nativeAmbiguous
    nativeIdentityRule = 'exact type name (never a leaf fallback) + exact statically known signature (Type.EmptyTypes / literal Type[]) + declaring type + full parameter types + assembly sha256 + MVID + type/method token; ambiguity and generics stay UNKNOWN/AMBIGUOUS instead of guessing'
        unknown = $unknown.Count
    }
    dedup = [ordered]@{
        rule = 'one mechanism per (family, stable identity); wire identity is declaringType+constant name, so the same leaf name in two declaring types is two mechanisms and a declaration is never counted twice'
        wireDeclarationsNote = 'wireDeclarations is an observation facet (declared constants), not an extra set of mechanisms; every wire mechanism has at least one declaration and is counted once'
    }
    statusCounts = $statusCounts
    groupCoverage = $groupCoverage
    modelGaps = @($modelGaps)
    matrixFileIntersection = $fileIntersection
    caseResolution = @($caseResolution)
    identityCheck = [ordered]@{ assertions = $identityChecked; failures = @($identityFailures)
        rule = 'every asserted candidate must carry the exact resolved/declaring type, parameter count and metadata token; a name that only appears in a file is never a binding' }
    unknownEntries = @($unknown)
    failures = @($failures)
    limits = @(
        'the catalogue is built from static syntax and read-only metadata; it is not the set of all player-visible mechanisms',
        'runtime registration, reflection, Unity asset data and serialized data are UNKNOWN, never inferred as absent',
        'a callsite or case label is static evidence only; it does not prove the mechanism runs or affects players',
        'traffic laterally: only the supplied assemblies were consulted; other reference assemblies stay UNKNOWN',
        'file-level intersections with the frozen matrix are NOT coverage measurements'
    )
    mechanisms = @($byKey.Values | Sort-Object key)
}
if ($expectedPath) {
    $expected = [IO.File]::ReadAllText($expectedPath) | ConvertFrom-Json
    $keys = @($expected.keys)
    $catalog.expectedCheck = [ordered]@{ expectedStatus = $expected.status; expectedKeys = $keys
        matched = @($keys | Where-Object { $byKey.Contains([string]$_) })
        missing = @($keys | Where-Object { -not $byKey.Contains([string]$_) }) }
}
$json = $catalog | ConvertTo-Json -Depth 14
$bytes = [Text.UTF8Encoding]::new($false).GetBytes($json + "`n")
$fs = [IO.File]::Open($OutputPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }

Write-Output ("PARSED files={0} nodes={1} methods={2} fields={3} cases={4} invocations={5} patches={6} types={7}" -f `
    $srcFiles.Count, $parsedNodes, $methods.Count, $fields.Count, $cases.Count, $invs.Count, $patches.Count, $typeDecls.Count)
$c = $catalog.counts
Write-Output ("CATALOG mechanisms={0} hooks={1} hooktargets={2} wireMessages={3} wireDeclarations={4} profiles={5} registers={6} ownercalls={7} stateSurfaces={8}" -f `
    $c.mechanisms, $c.hooks, $c.hookTargets, $c.wireMessages, $c.wireDeclarations, $c.profiles, $c.registers, $c.ownercalls, $c.stateSurfaces)
Write-Output ("NATIVE checked={0} bound={1} inherited={2} missing={3} unknown={4} ambiguous={5}" -f $c.nativeChecked, $c.nativeBound, $c.nativeInherited, $c.nativeMissing, $c.nativeUnknown, $c.nativeAmbiguous)
Write-Output ("IDENTITY assertions={0} failures={1}" -f $identityChecked, @($identityFailures).Count)
Write-Output ("CONTRACT catalogIsNotDenominator=True coverageClaim=none partial=True denominatorKnown=False notCompletion=True failures={0}" -f @($failures).Count)
foreach ($f in $failures) { Write-Output ("FAIL " + $f) }
Write-Output ("CATALOGFILE " + $OutputPath)
if ($Strict -and @($failures).Count -gt 0) { exit 3 }
exit 0
