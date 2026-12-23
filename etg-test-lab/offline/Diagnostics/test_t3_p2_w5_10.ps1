#requires -Version 7.0
# T3-P2-W5-10 / #2687. All assemblies stay in memory. No Unity or Wwise required.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class HookSampleAudit2687
{
    const string Owner = "AuthoredAudioHookSampleCore", Holder = "authoredAudioHookSample";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static bool Target(SyntaxToken t) { return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == "aaHookTicks" || t.ValueText == "aaHookCalls"); }

    // Reject any outside use (stronger than looking only for assignments). Check inactive
    // source too so conditional code cannot silently reintroduce a writer.
    static bool Forbidden(SyntaxNode root, ClassDeclarationSyntax owner)
    {
        return root.DescendantTokens().Where(Target).Any(t => owner == null ||
            t.Parent.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault() != owner ||
            t.Parent.AncestorsAndSelf().OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0) ||
            t.Parent.AncestorsAndSelf().OfType<RefExpressionSyntax>().Any())
            || root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia))
                 .Any(t => SyntaxFactory.ParseTokens(t.ToString()).Any(Target));
    }

    public static string Project(string src, out string report)
    {
        string[] files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        ClassDeclarationSyntax core = null;
        FieldDeclarationSyntax holder = null;
        MethodDeclarationSyntax begin = null, post = null;
        foreach (string file in files)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), Options, file).GetRoot();
            var here = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == Owner);
            Check(!Forbidden(root, here), "external field access/ref/out or conditional escape: " + file);
            if (here != null)
            {
                Check(core == null && here.Parent is ClassDeclarationSyntax &&
                      ((ClassDeclarationSyntax)here.Parent).Identifier.ValueText == "EtgMultiplayerPlugin" &&
                      here.Modifiers.Any(SyntaxKind.PrivateKeyword) && here.Modifiers.Any(SyntaxKind.SealedKeyword), "instance core scope");
                core = here;
            }
            foreach (var h in root.DescendantNodes().OfType<FieldDeclarationSyntax>().Where(f => Flat(f.Declaration.Type) == Owner))
            {
                Check(holder == null && Flat(h) == "privatereadonly" + Owner + Holder + "=new" + Owner + "();", "one readonly instance holder");
                holder = h;
            }
            foreach (var m in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (m.Identifier.ValueText == "AllocFrameBegin") { Check(begin == null, "duplicate frame start"); begin = m; }
                if (m.Identifier.ValueText == "PostAuthoredAudio") { Check(post == null, "duplicate hook"); post = m; }
            }
        }
        Check(core != null && holder != null && begin != null && post != null && core.Parent == holder.Parent, "missing real projected members");
        // Two private primitive fields, scalar getter-only views and two void commands. No
        // field, ref, or mutable collection can escape from any member of this API.
        string[] members = { "privatelongaaHookTicks;", "privateintaaHookCalls;",
            "internallongTicks{get{returnaaHookTicks;}}", "internalintCalls{get{returnaaHookCalls;}}",
            "internalvoidBeginFrame(){aaHookTicks=0;aaHookCalls=0;}",
            "internalvoidRecordCall(longelapsedTicks){aaHookTicks+=elapsedTicks;aaHookCalls++;}" };
        Check(core.Members.Select(Flat).OrderBy(x => x).SequenceEqual(members.OrderBy(x => x)), "core storage, accessors or ordered commands changed");
        var reset = begin.Body.Statements.Single(s => Flat(s) == Holder + ".BeginFrame();");
        Check(Flat(begin.Body.Statements[begin.Body.Statements.IndexOf(reset) + 1]) == "AllocRecorderFrameBegin(Time.realtimeSinceStartup);", "reset before recorder");
        var calls = post.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(n => n.Expression.GetLastToken().ValueText == "RecordCall").ToArray();
        Check(calls.Length == 3 && calls.All(n => Flat(n) == "plugin." + Holder + ".RecordCall(System.Diagnostics.Stopwatch.GetTimestamp()-audioHookStart)"), "three raw-tick call sites");
        Check(calls.Count(n => n.Ancestors().OfType<FinallyClauseSyntax>().Any()) == 1, "regular count in finally");
        string[] probes = { "p.aaHookTicks += 7;", "++p.aaHookCalls;", "Change(ref p.aaHookTicks);", "Change(out p.aaHookCalls);" };
        foreach (var p in probes)
        {
            var root = CSharpSyntaxTree.ParseText("class Other { void M() { " + p + " } }", Options).GetRoot();
            Check(!root.ContainsDiagnostics && Forbidden(root, null), "negative control not rejected: " + p);
        }
        report = "src=" + files.Length + " fields=2 externalWrites=0 ref/out=0 mutableEscapes=0 negatives=" + probes.Length;
        var capture = ((ClassDeclarationSyntax)post.Parent).Members;
        var native = new System.Collections.Generic.List<SyntaxNode> { core, holder, begin, post };
        native.Add(capture.OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "ProjectileAnimationCall"));
        foreach (string name in new[] { "projectileAnimationCall", "authoredAudioNativePlaybackDepth" })
            native.Add(capture.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name)));
        foreach (string name in new[] { "PostAuthoredAudioNative", "AuthoredAudioBeginNativePlayback", "AuthoredAudioEndNativePlayback" })
            native.Add(capture.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name));
        return string.Join("\n", native.Select(n => n.ToString()));
    }
}
'@
$report = ''
$members = [HookSampleAudit2687]::Project($src, [ref]$report)
$fixture = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine
{
    public class Object {}
    public class GameObject { public GameObject transform { get { return this; } } public Vector3 position; }
    public struct Vector3 { public float x,y,z; }
}
namespace HookSample2687
{
    public class EtgMultiplayerPlugin
    {
        /* real members */
        static EtgMultiplayerPlugin Instance;
        bool IsClient;
        static bool quarantine, authoredAudioFastClient, failNative, failObserve;
        static int nativePosts;
        class tk2dSpriteAnimator : UnityEngine.Object {}
        static bool authoredAudioGunHooksReady { get { return false; } }
        const int AuthoredAudioNameLimit = 256;
        static uint nativeResult;
        static readonly Queue<long> stamps = new Queue<long>();
        // Deterministic values for the actual fully qualified Stopwatch calls in the projection.
        static class System { internal static class Diagnostics { internal static class Stopwatch {
            internal static long GetTimestamp() { return stamps.Dequeue(); }
        } } }
        static class AkSoundEngine { internal static uint PostEvent(string n, GameObject o) {
            nativePosts++; if (failNative) throw new ApplicationException("native"); return nativeResult;
        } }
        static class Time { internal const float realtimeSinceStartup = 1; }
        class Alloc { internal float aaFrameStartRealtime, allocT0; }
        readonly Alloc allocAttributionState = new Alloc();
        long allocMarkA;
        void AllocSelfTest() {} void AllocHookCamera() {} long AllocNow() { return 0; }
        int recorderStarts;
        void AllocRecorderFrameBegin(float t) { recorderStarts++; Check(authoredAudioHookSample.Ticks == 0 && authoredAudioHookSample.Calls == 0, "recorder observed stale sample"); }
        struct AuthoredAudioOrigin { internal EtgMultiplayerPlugin plugin; internal uint createdMs; internal float x,y,z; internal bool positionKnown; }
        struct AuthoredAudioEnemyOwner { internal object state; }
        struct AuthoredAudioEmitterOwner { internal object lease; }
        struct AuthoredAudioObservation {}
        class AuthoredAudioJournal<T> { internal void Reserve(ulong n) {} internal void Cancel(ulong n) {} }
        readonly AuthoredAudioJournal<AuthoredAudioObservation> authoredAudioJournal = new AuthoredAudioJournal<AuthoredAudioObservation>();
        class Scope { internal ulong NextSequence() { return 1; } internal void BeginPost() {} internal void EndPost() {} internal bool HasPostsInFlight { get { return false; } } }
        readonly Scope authoredAudioPostScope = new Scope();
        AuthoredAudioOrigin CaptureAuthoredAudioOrigin() { return new AuthoredAudioOrigin { plugin = this }; }
        AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(UnityEngine.Object s, int n) { return new AuthoredAudioEnemyOwner { state = null }; }
        static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(GameObject e) { return new AuthoredAudioEmitterOwner { lease = null }; }
        static bool IsQuarantinedAuthoredAudioSource(UnityEngine.Object s) { return quarantine; }

        void ObserveAuthoredAudio(AuthoredAudioOrigin a,string n,GameObject e,UnityEngine.Object s,int i,uint p,AuthoredAudioEnemyOwner o,AuthoredAudioEmitterOwner l,ulong seq) { if (failObserve) throw new ApplicationException("observe"); }
        void AuthoredAudioObserveGunPost(string n, GameObject e) {}
        static int checks;
        static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
        static void Times(params long[] values) { Check(stamps.Count == 0, "unused timestamp"); foreach (long v in values) stamps.Enqueue(v); }
        void Sample(long ticks, int calls) { Check(authoredAudioHookSample.Ticks == ticks && authoredAudioHookSample.Calls == calls, "expected ticks/calls " + ticks + "/" + calls); }
        static uint Post() { return PostAuthoredAudio("evt", null, null, 1); }
        public static int Run()
        {
            var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
            a.Sample(0,0); b.Sample(0,0);
            Instance = a; a.IsClient = true; quarantine = true; authoredAudioFastClient = true;
            Times(100,107); Check(Post() == 0 && nativePosts == 0, "quarantine suppression"); a.Sample(7,1);
            quarantine = false; nativeResult = 0;
            Times(110,123); Check(Post() == 0 && nativePosts == 1, "fast client, no playing ID"); a.Sample(20,2);
            nativeResult = 71; Times(140,140); Check(Post() == 71, "zero ticks still counts"); a.Sample(20,3);
            failNative = true; Times(150);
            try { Post(); Check(false, "missing fast exception"); } catch (ApplicationException ex) { Check(ex.Message == "native", "wrong fast exception"); }
            a.Sample(20,3); // Original fast path counts only after PostEvent returns.
            a.IsClient = false; failNative = false; nativeResult = 0;
            Times(200,200 + 3000000000L); Check(Post() == 0, "regular no playing ID"); a.Sample(3000000020L,4);
            failNative = true; Times(260,279);
            try { Post(); Check(false, "missing regular exception"); } catch (ApplicationException ex) { Check(ex.Message == "native", "wrong regular exception"); }
            a.Sample(3000000039L,5);
            failNative = false; failObserve = true; Times(310,332);
            try { Post(); Check(false, "missing observation exception"); } catch (ApplicationException ex) { Check(ex.Message == "observe", "wrong observation exception"); }
            a.Sample(3000000061L,6); b.Sample(0,0);
            failObserve = false; Instance = b; nativeResult = 9;
            Times(400,419); Check(Post() == 9, "regular success"); b.Sample(19,1);
            a.AllocFrameBegin(); a.Sample(0,0); b.Sample(19,1); Check(a.recorderStarts == 1, "recorder not invoked");
            Instance = null; Times(500); Check(Post() == 9, "no plugin native return"); b.Sample(19,1);
            Check(stamps.Count == 0 && authoredAudioNativePlaybackDepth == 0, "unbalanced sample/native depth");
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition ($fixture.Replace('/* real members */', $members)) -CompilerOptions '/langversion:5','/warn:0'
$runtimeChecks = [HookSample2687.EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W5-10 $report routes=3 runtimeChecks=$runtimeChecks CSharp5=in-memory"
