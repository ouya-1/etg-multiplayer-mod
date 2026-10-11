// Syntax-only extraction through the already-installed Roslyn library.
// No source text, IL, game execution, or native resource bodies are emitted.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

internal static class SourceRefs
{
    private static StreamWriter output = null!;
    private static string inputId = "";
    private static int files;
    private static int refs;
    private static int failures;
    private static readonly HashSet<string> EventCalls = new(StringComparer.Ordinal)
        { "PostEvent", "PostEventByName", "ExecuteActionOnEvent", "PostAudioEvent", "PlayAudioEvent" };
    private static readonly HashSet<string> BankCalls = new(StringComparer.Ordinal)
        { "LoadBank", "LoadBankAsync", "UnloadBank", "LoadAndDecodeBank" };

    private static void Emit(object value) => output.WriteLine(JsonSerializer.Serialize(value));
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static object Span(SyntaxNode node)
    {
        var line = node.GetLocation().GetLineSpan();
        return new { utf16_start = node.SpanStart, utf16_length = node.Span.Length,
            line = line.StartLinePosition.Line + 1, column = line.StartLinePosition.Character + 1,
            end_line = line.EndLinePosition.Line + 1, end_column = line.EndLinePosition.Character + 1 };
    }
    private static void Gap(string code, object? evidence = null)
    {
        Emit(new { record_type = "gap", input_id = inputId, code, evidence });
    }
    private static void Reference(string kind, object key, SyntaxNode node, string origin, string? api = null)
    {
        refs++;
        Emit(new { record_type = "reference", input_id = inputId, kind, key, provenance = Span(node),
            detail = new { origin, api, binding = "syntax_only_not_semantic_callee_or_runtime_owner_proof" } });
    }
    private static object? Constant(ExpressionSyntax expr)
    {
        while (expr is ParenthesizedExpressionSyntax p) expr = p.Expression;
        if (expr is LiteralExpressionSyntax literal)
        {
            if (literal.IsKind(SyntaxKind.StringLiteralExpression)) return literal.Token.ValueText;
            if (literal.IsKind(SyntaxKind.NumericLiteralExpression))
            {
                try
                {
                    if (literal.Token.Value is byte or ushort or uint or ulong or sbyte or short or int or long)
                    {
                        var value = Convert.ToInt64(literal.Token.Value);
                        if (value >= 0 && value <= uint.MaxValue) return (uint)value;
                    }
                }
                catch (OverflowException) { }
            }
        }
        return null;
    }
    private static void Unbound(SyntaxNode node, string api, string reason)
    {
        Reference("unbound_reference", new { source_input_id = inputId, utf16_start = node.SpanStart,
            utf16_length = node.Span.Length, api, reason,
            expression_sha256 = Hash(Encoding.UTF8.GetBytes(node.ToString())) }, node, reason, api);
    }
    private static void Scalar(ExpressionSyntax expr, string category, string origin, string api)
    {
        var value = Constant(expr);
        if (value is string text && text.Length > 0)
        {
            Reference(category == "event" ? "named_event" : category,
                new { name = text }, expr, origin, api);
        }
        else if (value is uint number)
        {
            Reference(category == "event" ? "numeric_event_reference" : category,
                new { id = number }, expr, origin, api);
        }
        else Unbound(expr, api, "non_literal_or_empty_audio_argument");
    }
    private static string? MethodName(InvocationExpressionSyntax call) => call.Expression switch
    {
        IdentifierNameSyntax id => id.Identifier.ValueText,
        GenericNameSyntax gen => gen.Identifier.ValueText,
        MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax member => member.Name.Identifier.ValueText,
        _ => null
    };
    private static bool AudioField(string name) => name.Contains("AudioEvent", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("EventAudio", StringComparison.OrdinalIgnoreCase) || name.Contains("SoundEvent", StringComparison.OrdinalIgnoreCase);
    private static bool ConventionalEvent(string value) => new[] { "Play_", "Stop_", "Pause_", "Resume_" }
        .Any(p => value.StartsWith(p, StringComparison.Ordinal));

    private static void Scan(string path, string expected)
    {
        if (new FileInfo(path).Length > 16 * 1024 * 1024)
        {
            failures++;
            Gap("source_file_exceeds_16MiB_bound");
            return;
        }
        var raw = File.ReadAllBytes(path);
        if (Hash(raw) != expected)
        {
            failures++;
            Gap("source_hash_drift_before_parse");
            return;
        }
        // StreamReader performs BOM detection; Roslyn locations are UTF-16 coordinates,
        // deliberately not mislabeled as UTF-8 byte offsets.
        using var reader = new StreamReader(new MemoryStream(raw), new UTF8Encoding(false, true), true);
        var text = reader.ReadToEnd();
        var tree = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest), path);
        var root = tree.GetRoot();
        var errors = tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
        {
            failures++;
            Gap("source_syntax_errors", new { count = errors.Length,
                diagnostics = errors.Take(32).Select(e => new { e.Id,
                    utf16_start = e.Location.SourceSpan.Start, utf16_length = e.Location.SourceSpan.Length }).ToArray(),
                suppressed = Math.Max(0, errors.Length - 32) });
            return;
        }
        var disabled = root.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)).ToArray();
        if (disabled.Length > 0)
            Gap("unscanned_disabled_preprocessor_text", new { count = disabled.Length,
                utf16_length = disabled.Sum(t => t.Span.Length) });
        var covered = new List<TextSpan>();
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var name = MethodName(call);
            if (name == null) continue;
            var args = call.ArgumentList.Arguments;
            string? kind = EventCalls.Contains(name) ? "event" : BankCalls.Contains(name) ? "bank_dependency" :
                name == "SetRTPCValue" ? "game_parameter" : null;
            if (kind != null)
            {
                if (args.Count == 0) Unbound(call, name, "missing_audio_argument");
                else
                {
                    covered.Add(args[0].Expression.Span);
                    Scalar(args[0].Expression, kind, "source_call_argument", name);
                }
            }
            else if (name is "SetSwitch" or "SetState")
            {
                if (args.Count < 2) { Unbound(call, name, "missing_switch_or_state_argument"); continue; }
                covered.Add(args[0].Expression.Span);
                covered.Add(args[1].Expression.Span);
                var group = Constant(args[0].Expression);
                var value = Constant(args[1].Expression);
                if (group is null || value is null || group is string { Length: 0 } || value is string { Length: 0 })
                    Unbound(call, name, "dynamic_switch_or_state_argument");
                else Reference(name == "SetSwitch" ? "switch_reference" : "state_reference",
                    new { group, value }, call, "source_call_arguments", name);
            }
        }
        foreach (var variable in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
        {
            if (!AudioField(variable.Identifier.ValueText) || variable.Initializer == null) continue;
            var expr = variable.Initializer.Value;
            if (covered.Any(s => s.Contains(expr.Span))) continue;
            covered.Add(expr.Span);
            Scalar(expr, "event", "source_audio_field_initializer", variable.Identifier.ValueText);
        }
        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            var memberName = assignment.Left switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
                _ => ""
            };
            if (!AudioField(memberName) || covered.Any(s => s.Contains(assignment.Right.Span))) continue;
            covered.Add(assignment.Right.Span);
            Scalar(assignment.Right, "event", "source_audio_field_assignment", memberName);
        }
        foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
        {
            if (covered.Any(s => s.Contains(literal.Span))) continue;
            if (literal.IsKind(SyntaxKind.StringLiteralExpression) && ConventionalEvent(literal.Token.ValueText))
                Reference("named_event", new { name = literal.Token.ValueText }, literal,
                    "source_conventional_event_literal_candidate_not_API_proof");
        }
        if (Hash(File.ReadAllBytes(path)) != expected)
        {
            failures++;
            Gap("source_hash_drift_after_parse");
        }
    }

    private static int Main(string[] args)
    {
        if (args.Length != 4 || args[0] != "--inputs" || args[2] != "--out") return 64;
        using var stream = new FileStream(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        output = new StreamWriter(stream, new UTF8Encoding(false));
        foreach (var line in File.ReadLines(args[1]))
        {
            using var document = JsonDocument.Parse(line);
            var obj = document.RootElement;
            inputId = obj.GetProperty("id").GetString()!;
            var path = obj.GetProperty("path").GetString()!;
            var expected = obj.GetProperty("sha256").GetString()!;
            files++;
            try { Scan(path, expected); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                failures++;
                Gap("source_read_failure", new { error_type = error.GetType().Name });
            }
            Emit(new { record_type = "file_end", input_id = inputId });
        }
        output.Flush();
        Console.WriteLine(JsonSerializer.Serialize(new { files, references = refs, failures,
            scope = "offline_syntax_candidates_no_semantic_or_runtime_verification" }));
        return failures > 0 ? 2 : 0;
    }
}
