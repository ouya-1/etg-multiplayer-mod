using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace EtgMultiplayer.SteamSocketsTests
{
    // 计划 §14.3 第 1 关 / README §7 N01–N03 的托管侧实现：加载 Mod 自有的 bridge，
    // 校验 stamp、架构、ABI、DTO 偏移与导出表，并证明加载器的拒绝路径不会静默降级。
    // 这些用例加载的是构建脚本产出的真实 DLL（含 build stamp），不是假件。
    public static class NativeTests
    {
        internal static string BridgePath = "";
        internal static string WorkDirectory = "";

        internal static void Configure(string bridgePath, string workDirectory)
        {
            BridgePath = bridgePath == null ? "" : bridgePath;
            WorkDirectory = workDirectory == null ? "" : workDirectory;
        }

        private const string StampSuffix = ".build.txt";
        private static readonly string[] StampKeys = new string[] {
            "buildId", "abiVersion", "moduleBytes", "moduleSha256", "sdkHeaderId"
        };

        private static string StampPath(string bridgePath) { return bridgePath + StampSuffix; }

        private static string StampValue(string bridgePath, string key)
        {
            string path = StampPath(bridgePath);
            if (!File.Exists(path)) throw new Exception("build stamp missing: " + path);
            foreach (string line in File.ReadAllLines(path))
            {
                int separator = line.IndexOf('=');
                if (separator <= 0) continue;
                if (line.Substring(0, separator).Trim() == key) return line.Substring(separator + 1).Trim();
            }
            throw new Exception("build stamp has no " + key + ": " + path);
        }

        private static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] digest = sha.ComputeHash(stream);
                string text = "";
                for (int i = 0; i < digest.Length; i++) text += digest[i].ToString("x2");
                return text;
            }
        }

        // 用真实 stamp 的其余字段，加一个“与磁盘文件相符”的尺寸/哈希，组成完整 stamp。
        private static string StampText(string realStampSource, long length, string sha256, string overrideKey, string overrideValue)
        {
            string text = "";
            foreach (string key in StampKeys)
            {
                string value;
                if (overrideKey == key) value = overrideValue;
                else if (key == "moduleBytes") value = length.ToString();
                else if (key == "moduleSha256") value = sha256;
                else value = StampValue(realStampSource, key);
                if (value == null) continue;
                text += key + "=" + value + Environment.NewLine;
            }
            return text;
        }

        private static string Sandbox(string caseId)
        {
            string dir = Path.Combine(Path.Combine(WorkDirectory, "native-sandbox"), caseId);
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string SandboxCopy(string caseId, string source)
        {
            string target = Path.Combine(Sandbox(caseId), Path.GetFileName(source));
            File.Copy(source, target, true);
            return target;
        }

        private static SteamSocketsNativeFailure ExpectFailure(string bridgePath, string trustedRoot, SteamSocketsNativeFailure expected, out string error)
        {
            SteamSocketsNative value;
            SteamSocketsNativeFailure failure;
            bool loaded = SteamSocketsNative.TryLoad(bridgePath, trustedRoot, out value, out failure, out error);
            Assert.True(!loaded, "the loader accepted a bridge it must reject: " + bridgePath);
            Assert.True(value == null, "the loader returned a value while reporting failure: " + bridgePath);
            Assert.Equal(expected, failure, "failure code for " + bridgePath + " (error: " + error + ")");
            return failure;
        }

        private static SteamSocketsNative LoadBridge()
        {
            SteamSocketsNative value;
            SteamSocketsNativeFailure failure;
            string error;
            string root = Path.GetDirectoryName(BridgePath);
            Assert.True(SteamSocketsNative.TryLoad(BridgePath, root, out value, out failure, out error),
                "loading the built bridge failed: " + failure + ": " + error);
            return value;
        }

        private static int ResolvedExportCount(EgmNetExports exports)
        {
            int resolved = 0;
            FieldInfo[] fields = typeof(EgmNetExports).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            foreach (FieldInfo field in fields)
            {
                if (!typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                resolved++;
                Assert.True(field.GetValue(exports) != null, "export was not resolved: " + field.Name);
            }
            return resolved;
        }

        // N01 的期望导出集合：与 native 头文件导出表逐字一致（细则 §3.2/§3.6），
        // 含 R03/R04 新增的四个导出。比对名称集合而不只是数量。
        private static readonly string[] ExpectedExportNames = new string[] {
            "EgmNet_GetAbiLayout", "EgmNet_ProbeCapabilities", "EgmNet_GetDtoLayout",
            "EgmNet_OpenContext", "EgmNet_CloseContext", "EgmNet_DrainEvents",
            "EgmNet_GetContextStatus", "EgmNet_InitRelay", "EgmNet_CreateSocketPair",
            "EgmNet_GetConnectionState", "EgmNet_CloseConnection", "EgmNet_SendMessages",
            "EgmNet_ReceiveMessages", "EgmNet_CreatePollGroup", "EgmNet_DestroyPollGroup",
            "EgmNet_SetConnectionPollGroup", "EgmNet_GetConnectionStats", "EgmNet_GetMessageCounters",
            "EgmNet_CreateListenSocketP2P", "EgmNet_CloseListenSocket", "EgmNet_ConnectP2P",
            "EgmNet_AcceptConnection", "EgmNet_GetConnectionInfo",
            "EgmNet_AllocateConnectionToken", "EgmNet_ClaimIncomingConnection",
            "EgmNet_CloseConnectionChecked", "EgmNet_GetLocalTimestamp", "EgmNet_FlushMessagesOnConnection",
        };

        private static void AssertExportNameSet(EgmNetExports exports)
        {
            HashSet<string> resolved = new HashSet<string>(StringComparer.Ordinal);
            FieldInfo[] fields = typeof(EgmNetExports).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            foreach (FieldInfo field in fields)
            {
                if (!typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                resolved.Add(field.Name);
            }
            HashSet<string> expected = new HashSet<string>(ExpectedExportNames, StringComparer.Ordinal);
            Assert.Equal(expected.Count, resolved.Count, "resolved export name count");
            foreach (string name in ExpectedExportNames)
                Assert.True(resolved.Contains(name), "missing resolved export: " + name);
            foreach (string name in resolved)
                Assert.True(expected.Contains(name), "unexpected resolved export: " + name);
        }

        public static List<TestCase> All()
        {
            List<TestCase> tests = new List<TestCase>();

            tests.Add(new TestCase("N01", "bridge-loader", "the built bridge loads, matches its stamp and agrees with the managed layouts", delegate {
                SteamSocketsNative bridge = LoadBridge();
                try
                {
                    Assert.True(bridge.IsLoaded, "IsLoaded after a successful load");
                    Assert.True(bridge.BuildId != 0, "bridge build id is reported");
                    Assert.True(!string.IsNullOrEmpty(bridge.SdkHeaderId), "bridge sdk header id is reported");
                    Assert.Equal(Path.GetFullPath(BridgePath), bridge.ModulePath, "bound module path");
                    int resolved = ResolvedExportCount(bridge.Exports);
                    Assert.Equal(EgmNetExports.AllNames.Length, resolved, "resolved export delegate fields");
                    Assert.Equal(28, resolved, "required Sockets exports (the Legacy relay export is optional at runtime)");
                    AssertExportNameSet(bridge.Exports);
                    string detail;
                    Assert.True(bridge.VerifyDtoLayouts(out detail), "dto layout mismatch: " + detail);
                    Assert.Equal(29, EgmNetDtoCatalog.Entries.Length, "dto catalogue length");
                    Console.WriteLine("[N01] path={0} buildId={1} sdkHeaderId={2} exports={3} dtos={4} abiVersion={5}",
                        bridge.ModulePath, bridge.BuildId, bridge.SdkHeaderId, resolved, EgmNetDtoCatalog.Entries.Length,
                        EgmtConstants.EGMT_ABI_VERSION);
                }
                finally
                {
                    bridge.Dispose();
                }
            }));

            tests.Add(new TestCase("N02", "bridge-loader", "a bridge without a build stamp is rejected", delegate {
                string copy = SandboxCopy("N02", BridgePath);
                string error;
                ExpectFailure(copy, Path.GetDirectoryName(copy), SteamSocketsNativeFailure.StampMissing, out error);
                Console.WriteLine("[N02] " + error);
            }));

            tests.Add(new TestCase("N03", "bridge-loader", "a bridge outside the trusted root is rejected", delegate {
                string error;
                ExpectFailure(BridgePath, Sandbox("N03"), SteamSocketsNativeFailure.ModuleUntrusted, out error);
                Console.WriteLine("[N03] " + error);
            }));

            tests.Add(new TestCase("N04", "bridge-loader", "a bridge that does not match its stamp is rejected", delegate {
                string copy = SandboxCopy("N04", BridgePath);
                long length = new FileInfo(copy).Length;
                File.WriteAllText(StampPath(copy), StampText(BridgePath, length, new string('0', 64), null, null));
                string error;
                ExpectFailure(copy, Path.GetDirectoryName(copy), SteamSocketsNativeFailure.StampMismatch, out error);
                Console.WriteLine("[N04] " + error);
            }));

            tests.Add(new TestCase("N05", "bridge-loader", "an incomplete build stamp is rejected", delegate {
                string copy = SandboxCopy("N05", BridgePath);
                File.WriteAllText(StampPath(copy),
                    "moduleBytes=" + new FileInfo(copy).Length + Environment.NewLine +
                    "moduleSha256=" + Sha256(copy) + Environment.NewLine);
                string error;
                ExpectFailure(copy, Path.GetDirectoryName(copy), SteamSocketsNativeFailure.StampInvalid, out error);
                Console.WriteLine("[N05] " + error);
            }));

            tests.Add(new TestCase("N06", "bridge-loader", "a stamp from another ABI is rejected", delegate {
                string copy = SandboxCopy("N06", BridgePath);
                long length = new FileInfo(copy).Length;
                File.WriteAllText(StampPath(copy), StampText(BridgePath, length, Sha256(copy), "abiVersion", "2"));
                string error;
                ExpectFailure(copy, Path.GetDirectoryName(copy), SteamSocketsNativeFailure.AbiMismatch, out error);
                Console.WriteLine("[N06] " + error);
            }));

            tests.Add(new TestCase("N07", "bridge-loader", "an x64 module without the bridge exports is rejected", delegate {
                string sibling = Path.Combine(Path.GetDirectoryName(BridgePath), "etgm_bridge_probe.exe");
                if (!File.Exists(sibling)) throw new NotSupportedException("probe host not built: " + sibling);
                string copy = SandboxCopy("N07", sibling);
                long length = new FileInfo(copy).Length;
                File.WriteAllText(StampPath(copy), StampText(BridgePath, length, Sha256(copy), null, null));
                string error;
                ExpectFailure(copy, Path.GetDirectoryName(copy), SteamSocketsNativeFailure.ExportMissing, out error);
                Console.WriteLine("[N07] " + error);
            }));

            tests.Add(new TestCase("N08", "bridge-loader", "a file that is not a PE image is rejected before loading", delegate {
                string dir = Sandbox("N08");
                string copy = Path.Combine(dir, Path.GetFileName(BridgePath));
                byte[] text = System.Text.Encoding.ASCII.GetBytes("this is not a PE image" + Environment.NewLine);
                File.WriteAllBytes(copy, text);
                File.WriteAllText(StampPath(copy), StampText(BridgePath, text.Length, Sha256(copy), null, null));
                string error;
                ExpectFailure(copy, dir, SteamSocketsNativeFailure.ModuleLoadFailed, out error);
                Console.WriteLine("[N08] " + error);
            }));

            tests.Add(new TestCase("N09", "bridge-loader", "dispose unloads the module and the bridge can be bound again", delegate {
                SteamSocketsNative first = LoadBridge();
                IntPtr handle = SteamSocketsPlatform.GetModuleHandleW(Path.GetFileName(BridgePath));
                Assert.True(handle != IntPtr.Zero, "the module should be loaded while the binding is alive");
                first.Dispose();
                Assert.True(!first.IsLoaded, "IsLoaded after Dispose");
                Assert.True(SteamSocketsPlatform.GetModuleHandleW(Path.GetFileName(BridgePath)) == IntPtr.Zero,
                    "the module is still mapped after Dispose");
                SteamSocketsNative second = LoadBridge();
                try
                {
                    Assert.True(second.IsLoaded, "IsLoaded after rebinding");
                    Assert.True(second.Exports.EgmNet_GetAbiLayout != null, "exports after rebinding");
                }
                finally
                {
                    second.Dispose();
                }
                Console.WriteLine("[N09] unloaded and rebound {0} buildId={1}", BridgePath, second.BuildId);
            }));

            tests.Add(new TestCase("N10", "bridge-loader", "probing without a Steam runtime fails explicitly instead of faking success", delegate {
                SteamSocketsNative bridge = LoadBridge();
                try
                {
                    Assert.Equal((int)EgmNetResult.EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING, bridge.WarmRelayAccess(),
                        "the current bridge exports Utils-only warm-up but cannot borrow an absent runtime");
                    Assert.Equal(IntPtr.Zero, SteamSocketsPlatform.GetModuleHandleW("steam_api64.dll"),
                        "optional warm-up must not load a Steam runtime");
                    EgmNetProbeResult result;
                    int code = bridge.ProbeCapabilities(0UL, out result);
                    Assert.True(code != (int)EgmNetResult.EGMT_OK, "probe reported success although this process has no Steam runtime");
                    Assert.Equal((int)EgmNetResult.EGMT_ERR_STEAM_RUNTIME_MODULE_MISSING, result.nativeResult, "reported native result");
                    Assert.Equal((int)EgmNetFailureStage.EGMT_STAGE_RUNTIME_MODULE, result.failureStage, "reported failure stage");
                    Assert.True(!string.IsNullOrEmpty(SteamSocketsNativeText.Read(result.runtimeModuleName)), "runtime module name is still reported");
                    Assert.Equal(EgmtConstants.EGMT_ABI_VERSION, result.abiVersion, "bridge ABI version in the report");
                    Assert.Equal(bridge.BuildId, result.buildId, "bridge build id in the report");
                    Console.WriteLine("[N10] code={0} stage={1} nativeResult={2} moduleName={3} detail={4}",
                        code, result.failureStage, result.nativeResult,
                        SteamSocketsNativeText.Read(result.runtimeModuleName), SteamSocketsNativeText.Read(result.detail));
                }
                finally
                {
                    bridge.Dispose();
                }
            }));

            return tests;
        }
    }
}
