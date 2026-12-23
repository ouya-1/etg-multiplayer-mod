using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length != 2) throw new ArgumentException("Catalog <project> <fresh-output.jsonl>");
string project = Path.GetFullPath(args[0]);
using var output = new StreamWriter(new FileStream(args[1], FileMode.CreateNew), new UTF8Encoding(false));
int files = 0, members = 0;
foreach (string area in new[] { "decompiled", "src", "etg-test-lab" })
foreach (string path in Directory.EnumerateFiles(Path.Combine(project, area), "*.cs", SearchOption.AllDirectories).Order())
{
    string relative = Path.GetRelativePath(project, path).Replace('\\', '/');
    if (relative.Split('/').Any(x => x is "bin" or "obj" or "node_modules")) continue;
    byte[] bytes = File.ReadAllBytes(path);
    string hash = Convert.ToHexString(SHA256.HashData(bytes));
    string text = File.ReadAllText(path);
    var tree = CSharpSyntaxTree.ParseText(text);
    string fileId = "current-file:" + relative;
    Write(new { id = fileId, kind = "current_" + area + "_file", name = relative,
        path, sha256 = hash, size = bytes.Length, parser = "Roslyn syntax; not execution proof" });
    files++;
    foreach (var node in tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>())
    {
        if (node is BaseNamespaceDeclarationSyntax) continue;
        string name = node switch {
            BaseTypeDeclarationSyntax t => t.Identifier.ValueText,
            MethodDeclarationSyntax m => m.Identifier.ValueText,
            ConstructorDeclarationSyntax c => c.Identifier.ValueText,
            PropertyDeclarationSyntax p => p.Identifier.ValueText,
            DelegateDeclarationSyntax d => d.Identifier.ValueText,
            EventDeclarationSyntax e => e.Identifier.ValueText,
            BaseFieldDeclarationSyntax f => string.Join(",", f.Declaration.Variables.Select(v => v.Identifier.ValueText)),
            _ => node.Kind().ToString()
        };
        int end = node.ChildNodes().Where(n => n is BlockSyntax or ArrowExpressionClauseSyntax or AccessorListSyntax
            or MemberDeclarationSyntax).Select(n => n.SpanStart).DefaultIfEmpty(node.Span.End).Min();
        string signature = text.Substring(node.SpanStart, Math.Max(0, end - node.SpanStart)).Trim();
        Write(new { id = fileId + ":member:" + node.SpanStart, owner = fileId,
            kind = "current_" + area + "_declaration", name, signature, syntax = node.Kind().ToString(),
            evidence = new { path, sha256 = hash, line = tree.GetLineSpan(node.Span).StartLinePosition.Line + 1,
                start = node.SpanStart, length = node.Span.Length } });
        members++;
    }
    var errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    if (errors.Length != 0) Write(new { id = fileId + ":syntax-diagnostics", owner = fileId,
        kind = "catalog_parse_gap", name = relative, errors = errors.Select(e => e.ToString()).ToArray() });
}
Console.WriteLine($"CATALOG files={files} declarations={members}");
void Write(object value) => output.WriteLine(JsonSerializer.Serialize(value));
