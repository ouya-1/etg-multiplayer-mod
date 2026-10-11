using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;

namespace EtgMultiplayer.SteamSocketsTests
{
    public static class Assert
    {
        public static void True(bool value, string message)
        {
            if (!value) throw new Exception(message);
        }
        public static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(message + " expected=" + expected + " actual=" + actual);
        }
        public static void Throws<T>(Action action, string message) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception(message);
        }
    }

    public sealed class TestCase
    {
        public string Id, Requirement, Name;
        public Action Run;
        public TestCase(string id, string requirement, string name, Action run)
        {
            Id = id; Requirement = requirement; Name = name; Run = run;
        }
    }

    public sealed class CaseResult
    {
        public string id, requirement, name, status, detail;
        public double milliseconds;
    }

    public sealed class TestReport
    {
        public int schemaVersion = 1;
        public string scope, candidateFactory, startedUtc, status;
        public bool productVerified = false;
        public string verificationLimit;
        public int passed, failed, blocked;
        public List<CaseResult> cases = new List<CaseResult>();
    }

    public static class HarnessProgram
    {
        public static int Main(string[] args)
        {
            if (args.Length < 4) return 3;
            string mode = args[0], output = args[1], factoryName = args[2], filter = args[3];
            if (filter == "ALL") filter = "";
            TestReport report = new TestReport {
                scope = mode == "Fixture" ? "fixture-self-test"
                    : mode == "Native" ? "native-bridge-loader"
                    : mode == "Adapter" ? "product-sockets-adapter"
                    : "candidate-managed-contract",
                candidateFactory = factoryName, startedUtc = DateTime.UtcNow.ToString("o"),
                verificationLimit = mode == "Fixture"
                    ? "Only the test fixture was exercised. No product or Steam API validation."
                    : mode == "Native"
                        ? "Only the mod's native loader and the built bridge DLL were exercised (stamp, architecture, exports, ABI/DTO layout). No Steam runtime, gameplay or real P2P was validated."
                        : mode == "Adapter"
                            ? "The product SteamSocketsTransport was exercised against a DTO-level fake bridge only. No Steam runtime, no real bridge DLL, no gameplay and no real P2P routing was validated."
                            : "Only selected managed contracts. Native ABI, SDK ownership, gameplay and real P2P remain unverified."
            };
            string blockedReason = null;
            ICandidateFactory factory = null;
            List<TestCase> cases;
            if (mode == "Fixture") cases = FixtureTests.All();
            else if (mode == "Adapter")
            {
                // AdapterTests.cs 引用产品的 Sockets adapter 与其绑定类型，所以它只在 Adapter 模式参与编译；
                // 与 Native 一样用反射解析，让 Fixture/Candidate 模式继续只编译夹具与候选源。
                Type adapter = Assembly.GetExecutingAssembly().GetType("EtgMultiplayer.SteamSocketsTests.AdapterTests", false);
                if (adapter == null) { blockedReason = "Adapter test cases were not compiled."; cases = new List<TestCase>(); }
                else
                {
                    cases = (List<TestCase>)adapter.GetMethod("All", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                        .Invoke(null, null);
                    // 审查修复用例（R01–R09）与 AdapterTests 同一模式编译；分文件只是让"计划用例"
                    // 与"审查回归用例"各有归属，用例号仍然连续（A01–A24 计划，A25 起审查）。
                    Type review = Assembly.GetExecutingAssembly().GetType(
                        "EtgMultiplayer.SteamSocketsTests.ReviewFixTests", false);
                    if (review != null)
                        cases.AddRange((List<TestCase>)review.GetMethod("All",
                            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, null));
                    // 计划 P2.5（§6.4/§6.5/§7.1）的连接尝试状态机用例：同样是只在 Adapter 模式编译的
                    // 独立文件，所以在这里单独解析；夹具不存在时其它模式照常跑。
                    Type connectFlow = Assembly.GetExecutingAssembly().GetType(
                        "EtgMultiplayer.SteamSocketsTests.ConnectFlowTests", false);
                    if (connectFlow != null)
                        cases.AddRange((List<TestCase>)connectFlow.GetMethod("All",
                            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, null));
                }
            }
            else if (mode == "Native")
            {
                // NativeTests.cs 只在 Native 模式参与编译（它引用产品的绑定类型），所以这里用反射解析，
                // 让 Fixture/Candidate 模式继续只编译夹具与候选源。
                Type native = Assembly.GetExecutingAssembly().GetType("EtgMultiplayer.SteamSocketsTests.NativeTests", false);
                string bridgePath = args.Length >= 5 ? args[4] : "";
                if (native == null) { blockedReason = "Native test cases were not compiled."; cases = new List<TestCase>(); }
                else
                {
                    if (bridgePath.Length == 0) blockedReason = "Native mode needs the bridge path as the fifth argument.";
                    else
                    {
                        try
                        {
                            native.GetMethod("Configure", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                                .Invoke(null, new object[] { bridgePath, output });
                        }
                        catch (Exception error) { blockedReason = "Configuring native cases failed: " + error.GetBaseException().Message; }
                    }
                    cases = (List<TestCase>)native.GetMethod("All", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                        .Invoke(null, null);
                }
            }
            else
            {
                Type type = Assembly.GetExecutingAssembly().GetType(factoryName, false);
                if (type == null) blockedReason = "Candidate factory missing; no Sockets product implementation was compiled.";
                else if (!typeof(ICandidateFactory).IsAssignableFrom(type)) blockedReason = "Factory does not implement ICandidateFactory.";
                else
                {
                    try { factory = (ICandidateFactory)Activator.CreateInstance(type); }
                    catch (Exception error) { blockedReason = "Factory construction failed: " + error.GetBaseException().Message; }
                }
                cases = CandidateTests.All(factory);
            }
            foreach (TestCase test in cases)
            {
                if (filter.Length != 0 && test.Id != filter) continue;
                CaseResult row = new CaseResult { id = test.Id, requirement = test.Requirement, name = test.Name };
                System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    if (blockedReason != null) throw new NotSupportedException(blockedReason);
                    test.Run();
                    row.status = "PASS"; row.detail = ""; report.passed++;
                }
                catch (NotSupportedException error)
                {
                    row.status = "BLOCKED"; row.detail = error.Message; report.blocked++;
                }
                catch (Exception error)
                {
                    row.status = "FAIL"; row.detail = error.GetType().Name + ": " + error.Message; report.failed++;
                }
                timer.Stop();
                row.milliseconds = timer.Elapsed.TotalMilliseconds;
                report.cases.Add(row);
                Console.WriteLine("{0} {1} [{2}] {3} {4}", row.status, row.id, row.requirement, row.name, row.detail);
            }
            if (report.cases.Count == 0)
            {
                report.blocked++;
                report.cases.Add(new CaseResult { id = filter, status = "BLOCKED", detail = "Unknown case filter." });
            }
            report.status = report.failed > 0 ? "FAIL" : report.blocked > 0 ? "BLOCKED" : "PASS";
            File.WriteAllText(Path.Combine(output, "results.json"),
                new JavaScriptSerializer().Serialize(report));
            Console.WriteLine("SUMMARY scope={0} pass={1} fail={2} blocked={3} productVerified=false",
                report.scope, report.passed, report.failed, report.blocked);
            return report.failed > 0 ? 1 : report.blocked > 0 ? 2 : 0;
        }
    }
}
