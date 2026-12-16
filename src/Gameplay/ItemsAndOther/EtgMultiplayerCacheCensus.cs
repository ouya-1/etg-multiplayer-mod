using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EtgMultiplayer
{
    // #23 诊断：模组自己到底常驻了多少东西。
    // 卡顿主体已经定位到托管堆（全量回收 140–190 ms，堆 172 MB → 1.2 GB），而当前 Boehm 构建
    // 没有任何可控参数（EtG_Data/Mono/EmbedRuntime/mono.dll 里没有 GC_FREE_SPACE_DIVISOR /
    // GC_INITIAL_HEAP_SIZE / GC_PRINT_STATS / MONO_GC_PARAMS 这些名字，getenv 路径也不存在），
    // 所以只剩一条路：把模组自己的常驻集合压下去。
    // 这里每 10 s 反射一次插件的静态集合字段，只报 Count（不枚举内容、不改任何状态），
    // 用来回答“1 GB 堆里有多少是本模组自己留着的”。ETGM_CACHE_CENSUS=1 时才输出。
    public partial class EtgMultiplayerPlugin
    {
        private static readonly bool cacheCensusEnabled =
            Environment.GetEnvironmentVariable("ETGM_CACHE_CENSUS") == "1";
        private static FieldInfo[] cacheCensusFields;
        private static FieldInfo[] cacheCensusInstanceFields;

        internal void LogCacheCensus()
        {
            if (!cacheCensusEnabled) return;
            if (cacheCensusFields == null)
            {
                FieldInfo[] all = typeof(EtgMultiplayerPlugin).GetFields(
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                var keep = new List<FieldInfo>(all.Length);
                for (int i = 0; i < all.Length; i++)
                {
                    Type t = all[i].FieldType;
                    if (t == typeof(string) || t.IsPrimitive || t.IsEnum) continue;
                    keep.Add(all[i]);
                }
                cacheCensusFields = keep.ToArray();
                // 复制弹丸的跟踪表（remoteProjectiles / removedProjectileIds / watchedProjectiles …）
                // 是实例字段，静态扫描看不到；插件是单例，直接从 Instance 上补一遍。
                FieldInfo[] own = typeof(EtgMultiplayerPlugin).GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var keepInstance = new List<FieldInfo>(own.Length);
                for (int i = 0; i < own.Length; i++)
                {
                    Type t = own[i].FieldType;
                    if (t == typeof(string) || t.IsPrimitive || t.IsEnum) continue;
                    keepInstance.Add(own[i]);
                }
                cacheCensusInstanceFields = keepInstance.ToArray();
            }
            List<KeyValuePair<string, int>> rows = new List<KeyValuePair<string, int>>(cacheCensusFields.Length);
            long total = 0L;
            for (int i = 0; i < cacheCensusFields.Length; i++)
            {
                object value;
                try { value = cacheCensusFields[i].GetValue(null); }
                catch (Exception) { continue; }
                int count = CacheCensusCount(value);
                if (count < 0) continue;
                total += count;
                rows.Add(new KeyValuePair<string, int>(
                    cacheCensusFields[i].DeclaringType.Name + "." + cacheCensusFields[i].Name, count));
            }
            EtgMultiplayerPlugin self = Instance;
            if (self != null && cacheCensusInstanceFields != null)
            {
                for (int i = 0; i < cacheCensusInstanceFields.Length; i++)
                {
                    object value;
                    try { value = cacheCensusInstanceFields[i].GetValue(self); }
                    catch (Exception) { continue; }
                    int count = CacheCensusCount(value);
                    if (count < 0) continue;
                    total += count;
                    rows.Add(new KeyValuePair<string, int>("instance." + cacheCensusInstanceFields[i].Name, count));
                }
            }
            rows.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                return b.Value.CompareTo(a.Value);
            });
            System.Text.StringBuilder sb = new System.Text.StringBuilder(320);
            sb.Append("CACHE-CENSUS role=").Append(IsClient ? "client" : "host")
              .Append(" heapMB=").Append((GC.GetTotalMemory(false) / 1048576L).ToString())
              .Append(" collections=").Append(rows.Count)
              .Append(" entries=").Append(total);
            int shown = 0;
            for (int i = 0; i < rows.Count && shown < 12; i++)
            {
                if (rows[i].Value <= 0) continue;
                sb.Append(" ").Append(rows[i].Key).Append('=').Append(rows[i].Value);
                shown++;
            }
            LogBoth(sb.ToString());
        }

        // 返回 -1 表示“这个字段不是可数集合”。HashSet<T> 只实现 ICollection<T>，
        // 所以先用非泛型 ICollection，再退回反射取 Count 属性。
        private static int CacheCensusCount(object value)
        {
            if (value == null) return -1;
            // 数组也实现 ICollection，Count 是“元素个数”，byte[] 就是字节数——混进来会把
            // “集合条目数”抬成字节数（上一轮 hostGenAuthorityBytes=46511 就是这么来的）。
            // 这些缓冲区的长度另有日志，这里只统计真正的集合。
            if (value is Array) return -1;
            ICollection plain = value as ICollection;
            if (plain != null) return plain.Count;
            Type t = value.GetType();
            if (!t.IsGenericType) return -1;
            try
            {
                PropertyInfo p = t.GetProperty("Count");
                if (p == null) return -1;
                object v = p.GetValue(value, null);
                return v is int ? (int)v : -1;
            }
            catch (Exception) { return -1; }
        }
    }
}
