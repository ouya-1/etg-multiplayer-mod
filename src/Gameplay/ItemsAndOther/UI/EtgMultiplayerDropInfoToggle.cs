using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;

// 掉落物信息卡的**文案外置 + 热更新 + 失败回落**（用户需求 2026-09-20 第③项："文案独立成 json，
// 方便后期做文本优化"；实施计划 `local/itemtips-plan.md` §4 的落地版本，功能名按落地后的
// `DROP-INFO` 口径命名，不是计划稿里的 `ItemTips`）。
//
// 分工（照计划 §4.6）：**行为**（半径/键位/开关）走 cfg；**文案**（本文件）走 JSON。
//
//   * 路径：`BepInEx/config/EtgMultiplayerDropInfo/dropinfo.json`（与既有 `EtgMultiplayerRecovery`
//     同惯例：`src/EtgMultiplayerReconnect.cs:52` 的 `Path.Combine(Paths.ConfigPath, …)`）。
//     可用 `-etgm-dropinfo-file <path>` 覆盖（照抄 `-etgm-recovery-dir` 的命令行解析惯例，
//     `src/EtgMultiplayerReconnect.cs:53-56`）⇒ 夹具用例走这条，不污染用户配置。
//   * 编码：**UTF-8 无 BOM**（仓内既有 JSON `multiplayer_mod/codegraph.json` / `build/candidates/*.json`
//     实测无 BOM）。读用 `File.ReadAllText`（.NET 默认 UTF8 探测，有/无 BOM 都能读）；写回模板统一
//     `new UTF8Encoding(false)`。**不要**用 PowerShell 重定向生成这个文件（会带 BOM）。
//   * 解析：`UnityEngine.JsonUtility`（`UnityEngine.JSONSerializeModule` 模块自带，**零新依赖**）。
//     ⚠️ **本仓 Unity 版本上实测到的硬限制**（夹具 `tests/DropInfoVisualHarness.cs` 的 `PROBE` 行，
//     2026-09-21 实跑：`arrayOfObjects=0/T firstKey=- parallel=2/2 first=A:1`）：
//     `JsonUtility` **不解析"自定义 [Serializable] 类的数组"，也不解析嵌套对象字段**
//     （两者都返回空/null），但**字符串数组 `string[]` 正常**。
//     ⇒ 所以 JSON 模型刻意做成**完全扁平**：标量字段 + 平行字符串数组（`qualityKeys`/`qualityTexts`、
//       `styleKeys`/`styleTexts`）+ 4 个归属字段。**不要**把它改回 `[{"key":…,"text":…}]` 或嵌套对象
//       ——那会在本引擎上静默变成空表（面板不报错、但 JSON 文案不生效，最难查的一类 bug）。
//       数组长度不等时按较短的一侧截断（见 `AddDropInfoTextEntries`）。
//
// 热更新（**这是本轮要写清的那条路径**）：
//   * 时机：主 tick 里每帧调一次 `TickDropInfoText()`（`src/EtgMultiplayerMod.cs:1346` 附近，
//     `TickPickupHighlight()` 之前），内部用 `DropInfoTextPollInterval = 1s` 节流，只做一次
//     `FileInfo`（`LastWriteTimeUtc.Ticks * 31 + Length` 的戳）。
//   * 触发：**戳变了才重读**（改文件 / 删文件 / 换文件都算）；没变就只是两次长整数比较。
//     ⇒ 用户改完 JSON 存盘，**最迟 1 秒 + 下一帧**生效，不需要重开游戏、不需要重开房间；
//     这是本仓范围内成本最低、又不需要新增按键/命令的一种（"监听 mtime"），故取它。
//     若哪天要更保守（只在开房时读一次），把 `TickDropInfoText()` 那一行调用删掉即可 ——
//     装载/回落/日志路径都不用动；`DropInfoTextPollInterval` 调大只会拉长响应时间，不能替代它。
//   * 失败回落（**有界**）：文件缺失 ⇒ 先把内置默认模板写出去（首次运行），写不出去也没关系，接着走
//     "内置默认"这条；文件存在但读不动 / 解析抛异常 / 超过 `DropInfoTextMaxBytes` ⇒ 记一次失败
//     （`dropInfoTextFailures++`）并**回落内置默认**，`DROP-INFO-TEXT` 日志总行数封顶
//     `DropInfoTextLogCap = 6` 条（失败计数同时进卡片窗口行的 `textFail=`）。任何情况下
//     `DropInfoTextCurrent()` 都返回非空文档 ⇒ 不白屏、不空面板、不崩。
//   * 字段级回落：JSON 里**没写 / 写成空串**的字段逐项回落内置默认（标量查空、表字段在装载时与内置
//     表**合并**、同名后写覆盖先写）⇒ "只改想改的那一行、其余照旧"。
//   * 文案优先级（`styleText` 一项）：**JSON（非空）> 游戏字符串表（`#SHOOTSTYLE_*`）> 内置中文常量**。
//     ⇒ 想把风格词换成游戏本地化的语言，把 JSON 里对应项清空即可；想统一成中文风格，保持默认模板。
//
// 覆盖范围（本文件只搬"面板自己的字"，不搬游戏内容）：标题 / `品质` / `风格` / 分隔符 / 切换键提示 /
// 省略号 / 品质词表 / 射击风格词表 / 归属小字（4 条）。物品**名字**与**描述**仍来自游戏自己的字符串表
// （`PickupObject.EncounterNameOrDisplayName` / `JournalEntry.GetNotificationPanelDescription`），
// 那是游戏内容不是我们的文案（计划 §3.2/§3.5 的既定分工）。
//
// 残余 / 未覆盖：
//   * `PickupCycleKey`（V）与共享键提示里的键名是**行为**不是文案，仍在代码/cfg（计划 §4.6）。
//   * 没有做 `items[]` 逐件覆盖（名字/描述/颜色的 per-item 覆盖是计划 §4.3 的可选扩展）：卡片只画
//     "选中那一件"、名字取自游戏表，per-item 覆盖没有消费方 ⇒ 不做，避免死代码。
//   * 不做文件系统监听（`FileSystemWatcher`）：网络盘/编辑器原子替换下的通知语义不稳定，1Hz 轮询
//     已经够用且行为可预测。
namespace EtgMultiplayer
{
    internal enum DropInfoLabel
    {
        TypeLabel, TypeGun, TypeActive, TypePassive, TypePickup, Summary, Description,
        Estimated, Damage, Explosion, PerSecond, Magazine, ReserveAmmo, Reload, FireInterval,
        Burst, BurstInterval, Charge, ProjectileSpeed, Range, Knockback, Spread, Modules,
        Infinite, Price, Sale, Unsellable, Uses, RoomCooldown, TimeCooldown, DamageCooldown, Scroll,
        GunSummary, Synergy, SynergyAny, SynergyMore, SynergyActive,
    }

    internal sealed class DropInfoToggleBinding
    {
        private readonly EtgMultiplayerPlugin owner;
        internal DropInfoToggleBinding(EtgMultiplayerPlugin owner) { this.owner = owner; }
        internal struct OwnerText
        {
            internal readonly string ownerMine;
            internal OwnerText(string value) { ownerMine = value; }
        }
        internal OwnerText CurrentOwnerText() { return new OwnerText(DropInfoTextCurrent().ownerMine); }
        internal static OwnerText BuiltinOwnerText() { return new OwnerText(DropInfoTextBuiltin().ownerMine); }

        private const string DropInfoTextDirectoryName = "EtgMultiplayerDropInfo";
        private const string DropInfoTextFileName = "dropinfo.json";
        private const int DropInfoTextMaxBytes = 64 * 1024;
        private const float DropInfoTextPollInterval = 1f;
        private const int DropInfoTextLogCap = 6;

        // ---- JSON 模型：**刻意全扁平**（见文件头"硬限制"：JsonUtility 不解自定义类数组与嵌套对象）----
        [Serializable]
        private sealed class DropInfoTextDocument
        {
            public int version;
            public string title = "";
            public string qualityLabel = "";
            public string styleLabel = "";
            public string styleSeparator = "";
            public string cycleHint = "";
            public string ellipsis = "";
            public string[] qualityKeys = new string[0];
            public string[] qualityTexts = new string[0];
            public string[] styleKeys = new string[0];
            public string[] styleTexts = new string[0];
            public string ownerPendingShare = "";
            public string ownerMineShared = "";
            public string ownerSharedAnyone = "";
            public string ownerTeammate = "";
            public string ownerMine = "";
            public string[] labels = new string[0];
            public string[] classKeys = new string[0];
            public string[] classTexts = new string[0];
            public string[] currencyKeys = new string[0];
            public string[] currencyTexts = new string[0];
            public string[] noteKeys = new string[0];
            public string[] noteTexts = new string[0];
        }

        // 装载状态（全部只在主线程读写）。
        private DropInfoTextDocument dropInfoTextActive;
        private sealed class DropInfoTextLocalState
        {
            public Dictionary<string, string> dropInfoTextQualityText;
            public Dictionary<string, string> dropInfoTextStyleText;
            public string dropInfoTextPath;
            public string dropInfoTextCycleHintText;
            public KeyCode dropInfoTextCycleHintKey;
            public bool dropInfoTextStampKnown;
            public float dropInfoTextPollAt;
            public long dropInfoTextLogs;
            public Dictionary<string, string> dropInfoTextClassText;
            public Dictionary<string, string> dropInfoTextCurrencyText;
            public Dictionary<string, string> dropInfoTextItemNote;
            public int dropInfoTextGeneration;
            public bool dropInfoTextLanguageKnown;
            public bool dropInfoTextLastEnglish;
        }
        private readonly DropInfoTextLocalState dropInfoTextLocalState = new DropInfoTextLocalState();
        private long dropInfoTextStamp = -1;
        private long dropInfoTextLoads, dropInfoTextFailures, dropInfoTextReloads;
        private static DropInfoTextDocument dropInfoTextBuiltin;
        private static DropInfoTextDocument dropInfoTextBuiltinEn;

        internal static bool DropInfoIsEnglish()
        {
            return AppDomain.CurrentDomain.GetData("ETGM_UI_EN") != null;
        }

        // 内置默认文案 —— 代码侧兜底与首次运行写出的默认模板来源（中/英随游戏语言）。
        private static DropInfoTextDocument DropInfoTextBuiltin()
        {
            return DropInfoIsEnglish() ? DropInfoTextBuiltinEnglish() : DropInfoTextBuiltinChinese();
        }

        private static DropInfoTextDocument DropInfoTextBuiltinChinese()
        {
            if (dropInfoTextBuiltin == null) dropInfoTextBuiltin = CreateDropInfoTextBuiltin(false);
            return dropInfoTextBuiltin;
        }

        private static DropInfoTextDocument DropInfoTextBuiltinEnglish()
        {
            if (dropInfoTextBuiltinEn == null) dropInfoTextBuiltinEn = CreateDropInfoTextBuiltin(true);
            return dropInfoTextBuiltinEn;
        }

        private static DropInfoTextDocument CreateDropInfoTextBuiltin(bool english)
        {
            DropInfoTextDocument doc = new DropInfoTextDocument();
            doc.version = 1;
            doc.title = DropInfoText.Title(english);
            doc.qualityLabel = DropInfoText.QualityLabel(english);
            doc.styleLabel = DropInfoText.StyleLabel(english);
            doc.styleSeparator = DropInfoText.StyleSeparator();
            doc.cycleHint = DropInfoText.CycleHint(english);
            doc.ellipsis = DropInfoText.Ellipsis();
            doc.qualityKeys = DropInfoText.QualityKeys();
            doc.qualityTexts = DropInfoText.QualityTexts(english);
            doc.styleKeys = DropInfoText.StyleKeys();
            doc.styleTexts = DropInfoText.StyleTexts(english);
            doc.ownerPendingShare = DropInfoText.OwnerPendingShare(english);
            doc.ownerMineShared = DropInfoText.OwnerMineShared(english);
            doc.ownerSharedAnyone = DropInfoText.OwnerSharedAnyone(english);
            doc.ownerTeammate = DropInfoText.OwnerTeammate(english);
            doc.ownerMine = DropInfoText.OwnerMine(english);
            doc.labels = DropInfoText.Labels(english);
            doc.classKeys = DropInfoText.ClassKeys();
            doc.classTexts = DropInfoText.ClassTexts(english);
            doc.currencyKeys = DropInfoText.CurrencyKeys();
            doc.currencyTexts = DropInfoText.CurrencyTexts(english);
            return doc;
        }

        private static bool MatchesUnmodifiedDropInfoTemplate(DropInfoTextDocument doc, bool english)
        {
            if (doc == null || doc.version != 1) return false;
            if ((doc.noteKeys != null && doc.noteKeys.Length > 0) || (doc.noteTexts != null && doc.noteTexts.Length > 0))
                return false;
            DropInfoTextDocument builtin = english ? DropInfoTextBuiltinEnglish() : DropInfoTextBuiltinChinese();
            // 切换语言会重写整个文件，只有所有可编辑字段都与默认模板相同才允许替换。
            return doc.title == builtin.title && doc.qualityLabel == builtin.qualityLabel
                && doc.styleLabel == builtin.styleLabel && doc.styleSeparator == builtin.styleSeparator
                && doc.cycleHint == builtin.cycleHint && doc.ellipsis == builtin.ellipsis
                && doc.ownerPendingShare == builtin.ownerPendingShare
                && doc.ownerMineShared == builtin.ownerMineShared
                && doc.ownerSharedAnyone == builtin.ownerSharedAnyone
                && doc.ownerTeammate == builtin.ownerTeammate && doc.ownerMine == builtin.ownerMine
                && MatchesTemplateEntries(doc.labels, builtin.labels)
                && MatchesTemplateEntries(doc.qualityKeys, builtin.qualityKeys)
                && MatchesTemplateEntries(doc.qualityTexts, builtin.qualityTexts)
                && MatchesTemplateEntries(doc.styleKeys, builtin.styleKeys)
                && MatchesTemplateEntries(doc.styleTexts, builtin.styleTexts)
                && MatchesTemplateEntries(doc.classKeys, builtin.classKeys)
                && MatchesTemplateEntries(doc.classTexts, builtin.classTexts)
                && MatchesTemplateEntries(doc.currencyKeys, builtin.currencyKeys)
                && MatchesTemplateEntries(doc.currencyTexts, builtin.currencyTexts);
        }

        private static bool MatchesTemplateEntries(string[] entries, string[] defaults)
        {
            if (entries == null || entries.Length != defaults.Length) return false;
            for (int i = 0; i < defaults.Length; i++)
                if (entries[i] != defaults[i]) return false;
            return true;
        }

        // ============================ 装载 ============================

        private static string ResolveDropInfoTextPath()
        {
            string path = Path.Combine(Path.Combine(Paths.ConfigPath, DropInfoTextDirectoryName),
                DropInfoTextFileName);
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "-etgm-dropinfo-file") path = args[i + 1];
            try { return Path.GetFullPath(path); }
            catch (Exception) { return path; }
        }

        // 主 tick 每帧一次，内部 1Hz 节流；**只有戳变了才付 IO**。
        internal void TickDropInfoText()
        {
            float now = Time.unscaledTime;
            bool english = DropInfoIsEnglish();
            bool languageChanged = dropInfoTextLocalState.dropInfoTextLanguageKnown && english != dropInfoTextLocalState.dropInfoTextLastEnglish;
            if (dropInfoTextLocalState.dropInfoTextPollAt > 0f && now < dropInfoTextLocalState.dropInfoTextPollAt && !languageChanged) return;
            dropInfoTextLocalState.dropInfoTextPollAt = now + DropInfoTextPollInterval;
            dropInfoTextLocalState.dropInfoTextLanguageKnown = true;
            dropInfoTextLocalState.dropInfoTextLastEnglish = english;
            if (dropInfoTextLocalState.dropInfoTextPath == null) dropInfoTextLocalState.dropInfoTextPath = ResolveDropInfoTextPath();
            string path = dropInfoTextLocalState.dropInfoTextPath;
            if (languageChanged && dropInfoTextActive == null) BindDropInfoText(null);
            long stamp = DropInfoTextStampOf(path);
            if (dropInfoTextLocalState.dropInfoTextStampKnown && stamp == dropInfoTextStamp && !languageChanged) return;
            dropInfoTextLocalState.dropInfoTextStampKnown = true;
            if (stamp < 0)
            {
                // 文件不在（首次运行 / 被删）：把内置默认写成模板；写不出去就静静用内置默认。
                WriteDropInfoTextTemplate(path);
                stamp = DropInfoTextStampOf(path);
                if (stamp < 0)
                {
                    dropInfoTextStamp = -1;
                    BindDropInfoText(null);
                    return;
                }
            }
            else if (dropInfoTextStamp >= 0 && !languageChanged)
            {
                dropInfoTextReloads++;   // 戳变了才走到这里 ⇒ 这是一次"用户改文件"的重载
            }
            dropInfoTextStamp = stamp;
            DropInfoTextDocument document;
            string error;
            if (TryReadDropInfoText(path, out document, out error))
            {
                if (MatchesUnmodifiedDropInfoTemplate(document, !english))
                {
                    WriteDropInfoTextTemplate(path);
                    long updatedStamp = DropInfoTextStampOf(path);
                    if (updatedStamp >= 0) dropInfoTextStamp = updatedStamp;
                    DropInfoTextDocument updatedDoc;
                    string updatedErr;
                    if (TryReadDropInfoText(path, out updatedDoc, out updatedErr))
                        document = updatedDoc;
                    else
                        document = null;
                }
                BindDropInfoText(document);
                dropInfoTextLoads++;
                NoteDropInfoText("loaded path=" + path + " title=" + (document != null ? document.title : "builtin")
                    + (document != null
                        ? " quality=" + DropInfoTextPairCount(document.qualityKeys, document.qualityTexts)
                            + " style=" + DropInfoTextPairCount(document.styleKeys, document.styleTexts)
                            + " version=" + document.version
                        : "")
                    + " loads=" + dropInfoTextLoads
                    + " reloads=" + dropInfoTextReloads);
            }
            else
            {
                dropInfoTextFailures++;
                BindDropInfoText(null);
                NoteDropInfoText("fail path=" + path + " reason=" + error + " using=builtin failures="
                    + dropInfoTextFailures);
            }
        }

        // `LastWriteTimeUtc.Ticks * 31 + Length`：一次 `FileInfo` 就够，不用开流；<0 表示文件不在。
        private static long DropInfoTextStampOf(string path)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists) return -1;
                return info.LastWriteTimeUtc.Ticks * 31 + info.Length;
            }
            catch (Exception)
            {
                return -1;
            }
        }

        private static bool TryReadDropInfoText(string path, out DropInfoTextDocument document, out string error)
        {
            document = null;
            error = "";
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists) { error = "missing"; return false; }
                if (info.Length <= 0) { error = "empty"; return false; }
                if (info.Length > DropInfoTextMaxBytes) { error = "too-large:" + info.Length; return false; }
                string json = File.ReadAllText(path);
                DropInfoTextDocument parsed = JsonUtility.FromJson<DropInfoTextDocument>(json);
                if (parsed == null) { error = "parse-null"; return false; }
                document = parsed;
                return true;
            }
            catch (Exception exception)
            {
                error = exception.GetType().Name + ":" + exception.Message;
                return false;
            }
        }

        private void WriteDropInfoTextTemplate(string path)
        {
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                string json = JsonUtility.ToJson(DropInfoTextBuiltin(), true);
                File.WriteAllText(path, json + Environment.NewLine, new UTF8Encoding(false));
                NoteDropInfoText("wrote default template path=" + path + " bytes=" + json.Length);
            }
            catch (Exception exception)
            {
                dropInfoTextFailures++;
                NoteDropInfoText("template failed path=" + path + " err=" + exception.Message);
            }
        }

        // 装载结果绑定：置空 = 回落内置默认。表字段在这里一次性合并（内置打底 + JSON 覆盖）。
        private void BindDropInfoText(DropInfoTextDocument document)
        {
            dropInfoTextActive = document;
            DropInfoTextDocument builtin = DropInfoTextBuiltin();
            string[] qualityKeys = document != null ? document.qualityKeys : null;
            string[] qualityTexts = document != null ? document.qualityTexts : null;
            string[] styleKeys = document != null ? document.styleKeys : null;
            string[] styleTexts = document != null ? document.styleTexts : null;
            dropInfoTextLocalState.dropInfoTextQualityText = MergeDropInfoTextEntries(builtin.qualityKeys, builtin.qualityTexts,
                qualityKeys, qualityTexts);
            // 风格表**不合并内置**：它是"用户指定了吗"的覆盖层，后面的游戏字符串表还要问一次。
            dropInfoTextLocalState.dropInfoTextStyleText = MergeDropInfoTextEntries(null, null, styleKeys, styleTexts);
            dropInfoTextLocalState.dropInfoTextClassText = MergeDropInfoTextEntries(builtin.classKeys, builtin.classTexts,
                document != null ? document.classKeys : null, document != null ? document.classTexts : null);
            dropInfoTextLocalState.dropInfoTextCurrencyText = MergeDropInfoTextEntries(builtin.currencyKeys, builtin.currencyTexts,
                document != null ? document.currencyKeys : null, document != null ? document.currencyTexts : null);
            // 逐件备注没有内置表：键 = 物品 ID，值 = 面板末段的补充文字；空表就不画这一段。
            dropInfoTextLocalState.dropInfoTextItemNote = MergeDropInfoTextEntries(null, null,
                document != null ? document.noteKeys : null, document != null ? document.noteTexts : null);
            // 重新绑定文案时，已按旧模板展开的提示也失效。
            dropInfoTextLocalState.dropInfoTextCycleHintText = null;
            dropInfoTextLocalState.dropInfoTextGeneration++;
        }

        private static Dictionary<string, string> MergeDropInfoTextEntries(string[] baselineKeys,
            string[] baselineTexts, string[] overlayKeys, string[] overlayTexts)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
            AddDropInfoTextEntries(map, baselineKeys, baselineTexts);
            AddDropInfoTextEntries(map, overlayKeys, overlayTexts);
            return map;
        }

        // 长度不等时按**较短**的一侧截断（多余的一侧忽略）：坏 JSON 不该把装载整条打掉。
        private static void AddDropInfoTextEntries(Dictionary<string, string> map, string[] keys, string[] texts)
        {
            if (keys == null || texts == null) return;
            int count = Math.Min(keys.Length, texts.Length);
            for (int i = 0; i < count; i++)
            {
                string key = keys[i];
                string text = texts[i];
                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(text)) continue;
                map[key] = text;   // 后写的覆盖先写的（overlay 在 baseline 之后）
            }
        }

        private static int DropInfoTextPairCount(string[] keys, string[] texts)
        {
            if (keys == null || texts == null) return 0;
            return Math.Min(keys.Length, texts.Length);
        }

        // 有界日志（常驻规则 R2）：装载/失败/模板一共最多 DropInfoTextLogCap 行，计数器进窗口行。
        private void NoteDropInfoText(string message)
        {
            if (dropInfoTextLocalState.dropInfoTextLogs >= DropInfoTextLogCap) return;
            dropInfoTextLocalState.dropInfoTextLogs++;
            owner.DropInfoLog("DROP-INFO-TEXT " + message);
        }

        // ============================ 取值 ============================

        private DropInfoTextDocument DropInfoTextCurrent()
        {
            return dropInfoTextActive != null ? dropInfoTextActive : DropInfoTextBuiltin();
        }

        internal static string DropInfoTextOr(string custom, string fallback)
        {
            return DropInfoText.TextOr(custom, fallback);
        }

        private string DropInfoTextTableValue(Dictionary<string, string> map, string key, string fallback)
        {
            string text;
            if (map != null && map.TryGetValue(key, out text) && !string.IsNullOrEmpty(text)) return text;
            return fallback;
        }

        internal string DropInfoTextTitle()
        {
            return DropInfoTextOr(DropInfoTextCurrent().title, DropInfoTextBuiltin().title);
        }

        internal string DropInfoTextQualityLabel()
        {
            return DropInfoTextOr(DropInfoTextCurrent().qualityLabel, DropInfoTextBuiltin().qualityLabel);
        }

        internal string DropInfoTextEllipsis()
        {
            return DropInfoTextOr(DropInfoTextCurrent().ellipsis, DropInfoTextBuiltin().ellipsis);
        }

        internal string DropInfoTextCycleHint()
        {
            KeyCode key = owner.DropInfoCycleKey;
            if (dropInfoTextLocalState.dropInfoTextCycleHintText == null || key != dropInfoTextLocalState.dropInfoTextCycleHintKey)
            {
                string hint = DropInfoTextOr(DropInfoTextCurrent().cycleHint, DropInfoTextBuiltin().cycleHint);
                dropInfoTextLocalState.dropInfoTextCycleHintText = hint.Replace("{0}", key.ToString());
                dropInfoTextLocalState.dropInfoTextCycleHintKey = key;
            }
            return dropInfoTextLocalState.dropInfoTextCycleHintText;
        }

        // 品质词：JSON 表（按枚举名）> 内置表 > 枚举名本身（任何情况下都有内容可画）。
        internal string DropInfoTextQuality(PickupObject.ItemQuality quality)
        {
            string key = quality.ToString();
            return DropInfoTextTableValue(dropInfoTextLocalState.dropInfoTextQualityText, key, BuiltinDropInfoQualityText(quality));
        }

        private static string BuiltinDropInfoQualityText(PickupObject.ItemQuality quality)
        {
            string text;
            if (BuiltinDropInfoTextTable(DropInfoTextBuiltin().qualityKeys, DropInfoTextBuiltin().qualityTexts,
                quality.ToString(), out text))
                return text;
            return quality.ToString();
        }

        // 射击风格词：**JSON-only 覆盖层**（键 = `ShootStyle` 枚举名）。刻意不与内置表合并 ——
        // 这一层要能回答"用户到底有没有指定"，因为后面还有一层游戏字符串表要问（见文件头优先级）。
        internal string DropInfoTextStyleOverride(ProjectileModule.ShootStyle style)
        {
            string text;
            if (DropInfoTextTextMap(dropInfoTextLocalState.dropInfoTextStyleText, style.ToString(), out text)) return text;
            return "";
        }

        // 风格词的**内置中文兜底**（JSON 没指定、游戏字符串表也没译文时用）。
        internal string DropInfoTextStyleFallback(ProjectileModule.ShootStyle style)
        {
            string text;
            if (BuiltinDropInfoTextTable(DropInfoTextBuiltin().styleKeys, DropInfoTextBuiltin().styleTexts,
                style.ToString(), out text)) return text;
            return "";
        }

        private static bool DropInfoTextTextMap(Dictionary<string, string> map, string key, out string text)
        {
            text = "";
            return map != null && map.TryGetValue(key, out text) && !string.IsNullOrEmpty(text);
        }

        private static bool BuiltinDropInfoTextTable(string[] keys, string[] texts, string key, out string text)
        {
            text = "";
            if (keys == null || texts == null) return false;
            int count = Math.Min(keys.Length, texts.Length);
            for (int i = 0; i < count; i++)
            {
                if (keys[i] != key || string.IsNullOrEmpty(texts[i])) continue;
                text = texts[i];
                return true;
            }
            return false;
        }

        internal string DropInfoTextOwnerNote(int bucket, string shareKey)
        {
            DropInfoTextDocument document = DropInfoTextCurrent();
            DropInfoTextDocument fallback = DropInfoTextBuiltin();
            switch (bucket)
            {
                case 1:
                    return DropInfoTextOwnerRow(DropInfoTextOr(document.ownerPendingShare,
                        fallback.ownerPendingShare), shareKey);
                case 2:
                    return DropInfoTextOwnerRow(DropInfoTextOr(document.ownerMineShared,
                        fallback.ownerMineShared), shareKey);
                case 3:
                    return DropInfoTextOwnerRow(DropInfoTextOr(document.ownerSharedAnyone,
                        fallback.ownerSharedAnyone), shareKey);
                case 4:
                    return DropInfoTextOwnerRow(DropInfoTextOr(document.ownerTeammate,
                        fallback.ownerTeammate), shareKey);
                default: return "";
            }
        }

        private static string DropInfoTextOwnerRow(string template, string shareKey)
        {
            if (string.IsNullOrEmpty(template) || template.IndexOf("{0}") < 0) return template;
            return template.Replace("{0}", shareKey);
        }

        // 窗口行读数：`text=json|builtin` 一眼看出当前用的是哪一层，`textFail=` 是失败计数（有界）。
        internal string DropInfoTextSource()
        {
            return dropInfoTextActive != null ? "json" : "builtin";
        }

        internal long DropInfoTextFailures { get { return dropInfoTextFailures; } }
        internal int DropInfoTextGeneration { get { return dropInfoTextLocalState.dropInfoTextGeneration; } }



        internal string DropInfoTextLabel(DropInfoLabel label)
        {
            return DropInfoText.Label(DropInfoTextCurrent().labels, (int)label, DropInfoTextBuiltin().labels);
        }

        internal string DropInfoTextTypeLabel() { return DropInfoTextLabel(DropInfoLabel.TypeLabel); }
        internal string DropInfoTextTypeGun() { return DropInfoTextLabel(DropInfoLabel.TypeGun); }
        internal string DropInfoTextTypeActive() { return DropInfoTextLabel(DropInfoLabel.TypeActive); }
        internal string DropInfoTextTypePassive() { return DropInfoTextLabel(DropInfoLabel.TypePassive); }
        internal string DropInfoTextTypePickup() { return DropInfoTextLabel(DropInfoLabel.TypePickup); }
        internal string DropInfoTextEstimated() { return DropInfoTextLabel(DropInfoLabel.Estimated); }
        internal string DropInfoTextDamage() { return DropInfoTextLabel(DropInfoLabel.Damage); }
        internal string DropInfoTextExplosion() { return DropInfoTextLabel(DropInfoLabel.Explosion); }
        internal string DropInfoTextPerSecond() { return DropInfoTextLabel(DropInfoLabel.PerSecond); }
        internal string DropInfoTextMagazine() { return DropInfoTextLabel(DropInfoLabel.Magazine); }
        internal string DropInfoTextReserveAmmo() { return DropInfoTextLabel(DropInfoLabel.ReserveAmmo); }
        internal string DropInfoTextReload() { return DropInfoTextLabel(DropInfoLabel.Reload); }
        internal string DropInfoTextFireInterval() { return DropInfoTextLabel(DropInfoLabel.FireInterval); }
        internal string DropInfoTextBurst() { return DropInfoTextLabel(DropInfoLabel.Burst); }
        internal string DropInfoTextBurstInterval() { return DropInfoTextLabel(DropInfoLabel.BurstInterval); }
        internal string DropInfoTextCharge() { return DropInfoTextLabel(DropInfoLabel.Charge); }
        internal string DropInfoTextProjectileSpeed() { return DropInfoTextLabel(DropInfoLabel.ProjectileSpeed); }
        internal string DropInfoTextRange() { return DropInfoTextLabel(DropInfoLabel.Range); }
        internal string DropInfoTextKnockback() { return DropInfoTextLabel(DropInfoLabel.Knockback); }
        internal string DropInfoTextSpread() { return DropInfoTextLabel(DropInfoLabel.Spread); }
        internal string DropInfoTextModules() { return DropInfoTextLabel(DropInfoLabel.Modules); }
        internal string DropInfoTextInfinite() { return DropInfoTextLabel(DropInfoLabel.Infinite); }
        internal string DropInfoTextPrice() { return DropInfoTextLabel(DropInfoLabel.Price); }
        internal string DropInfoTextSale() { return DropInfoTextLabel(DropInfoLabel.Sale); }
        internal string DropInfoTextUnsellable() { return DropInfoTextLabel(DropInfoLabel.Unsellable); }
        internal string DropInfoTextUses() { return DropInfoTextLabel(DropInfoLabel.Uses); }
        internal string DropInfoTextRoomCooldown() { return DropInfoTextLabel(DropInfoLabel.RoomCooldown); }
        internal string DropInfoTextTimeCooldown() { return DropInfoTextLabel(DropInfoLabel.TimeCooldown); }
        internal string DropInfoTextDamageCooldown() { return DropInfoTextLabel(DropInfoLabel.DamageCooldown); }
        internal string DropInfoTextGunSummary() { return DropInfoTextLabel(DropInfoLabel.GunSummary); }
        internal string DropInfoTextSynergy() { return DropInfoTextLabel(DropInfoLabel.Synergy); }
        internal string DropInfoTextSynergyAny() { return DropInfoTextLabel(DropInfoLabel.SynergyAny); }
        internal string DropInfoTextSynergyMore() { return DropInfoTextLabel(DropInfoLabel.SynergyMore); }
        internal string DropInfoTextSynergyActive() { return DropInfoTextLabel(DropInfoLabel.SynergyActive); }

        // 逐件备注：键是物品 ID（`PickupObject.PickupObjectId`），值直接画在正文末尾。
        // 用户可在 JSON 里补 Wiki 独有的交互/典故；这里读不到就返回空，不伪造。
        internal string DropInfoTextItemNote(int pickupId)
        {
            string text;
            string key = pickupId.ToString(CultureInfo.InvariantCulture);
            if (!DropInfoTextTextMap(dropInfoTextLocalState.dropInfoTextItemNote, key, out text)) return "";
            return text;
        }

        internal string DropInfoTextGunClass(GunClass gunClass)
        {
            string fallback;
            BuiltinDropInfoTextTable(DropInfoTextBuiltin().classKeys, DropInfoTextBuiltin().classTexts,
                gunClass.ToString(), out fallback);
            return DropInfoTextTableValue(dropInfoTextLocalState.dropInfoTextClassText, gunClass.ToString(), fallback);
        }

        internal string DropInfoTextCurrency(ShopItemController.ShopCurrencyType currency)
        {
            return DropInfoTextTableValue(dropInfoTextLocalState.dropInfoTextCurrencyText, currency.ToString(), currency.ToString());
        }

        // Toggle state and drawing belong to this instance.
        private sealed class DropInfoToggleState
        {
            internal float dropInfoToggleNoticeUntil;
            internal string dropInfoToggleNoticeText;
            internal GUIStyle dropInfoToggleNoticeStyle;
        }

        private readonly DropInfoToggleState dropInfoToggleState = new DropInfoToggleState();

        internal bool DropInfoEnabled
        {
            get { return owner.DropInfoConfigEnabled; }
        }

        internal KeyCode DropInfoToggleKey
        {
            get { return owner.DropInfoConfigKey; }
        }

        internal string DropInfoHideHintText()
        {
            KeyCode key = DropInfoToggleKey;
            if (key == KeyCode.None) return "";
            return DropInfoText.HideHint(DropInfoIsEnglish(), key.ToString());
        }

        internal void ToggleDropInfoPanelEnabled()
        {
            SetDropInfoPanelEnabled(!DropInfoEnabled);
        }

        internal void SetDropInfoPanelEnabled(bool enabled)
        {
            owner.DropInfoSetConfig(enabled);
            try { owner.DropInfoSave(); }
            catch (Exception e) { owner.DropInfoLog("保存左侧图鉴开关失败: " + e.Message); }
            KeyCode key = DropInfoToggleKey;
            dropInfoToggleState.dropInfoToggleNoticeText = DropInfoText.ToggleNotice(DropInfoIsEnglish(), enabled, key.ToString());
            dropInfoToggleState.dropInfoToggleNoticeUntil = Time.unscaledTime + 1.8f;
            owner.DropInfoLog("DROP-INFO toggle enabled=" + enabled);
        }

        internal void DrawDropInfoToggleNotice()
        {
            if (string.IsNullOrEmpty(dropInfoToggleState.dropInfoToggleNoticeText) || Time.unscaledTime >= dropInfoToggleState.dropInfoToggleNoticeUntil) return;
            if (dropInfoToggleState.dropInfoToggleNoticeStyle == null)
            {
                dropInfoToggleState.dropInfoToggleNoticeStyle = new GUIStyle(GUI.skin.box);
                dropInfoToggleState.dropInfoToggleNoticeStyle.alignment = TextAnchor.MiddleCenter;
                dropInfoToggleState.dropInfoToggleNoticeStyle.wordWrap = true;
                dropInfoToggleState.dropInfoToggleNoticeStyle.normal.textColor = UiTheme.BrassBright;
            }
            float scale = owner.DropInfoScale();
            dropInfoToggleState.dropInfoToggleNoticeStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(14f * scale));
            float width = Mathf.Min(420f * scale, Screen.width - 24f);
            float height = Mathf.Max(34f * scale, dropInfoToggleState.dropInfoToggleNoticeStyle.CalcHeight(new GUIContent(dropInfoToggleState.dropInfoToggleNoticeText), width) + 12f);
            GUI.Box(new Rect((Screen.width - width) * 0.5f, 18f * scale, width, height),
                dropInfoToggleState.dropInfoToggleNoticeText, dropInfoToggleState.dropInfoToggleNoticeStyle);
        }
    }
}
