// ============================================================================
// WeaponCatalogConsistency.cs —— 注册链路数据层一致性自检（供下一阶段接入
// WeaponDiagnostics.Validate()）。本阶段只建立该类，不改动 Plugin.cs / WeaponDiagnostics.cs。
//
// 过渡期依赖说明（P2 移除）：
//   第 5 项检查需要读取医疗程序集里 ConsoleSpawnPatch 的 CustomItemPrefabs 字典。
//   该字段为 internal，且 Core/*.cs 的静态规则禁止出现医疗程序集命名空间字面量，
//   因此这里用「按简单类型名反射」定位，刻意不写该命名空间字面量，也不需要编译期可见性。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Framework;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// 单一物品表（WeaponItems）与注册链路派生数据之间的一致性自检。
/// 只校验权威数据（Id 集合 / Prefab 映射），不触碰 Tags/Weight/Value 等推断玩法数值。
/// </summary>
public static class WeaponCatalogConsistency
{
    /// <summary>返回 issue 列表；无问题返回空数组。</summary>
    public static IReadOnlyList<string> Validate()
    {
        var issues = new List<string>();

        // 1) All 非空
        if (WeaponItems.All.Count == 0)
        {
            issues.Add("[1] WeaponItems.All.Count == 0（单一物品表为空）。");
            return issues; // 后续检查都依赖 All，直接返回
        }

        // 2) 无重复 id（大小写不敏感）—— WeaponItems 静态构造已 fail-fast，此处二次确认
        var dupIds = WeaponItems.All
            .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToArray();
        if (dupIds.Length > 0)
            issues.Add("[2] WeaponItems.All 存在重复 id（大小写不敏感）: " + string.Join(", ", dupIds));

        // 3) 每个 spec 的 Id / Prefab 非空
        foreach (var spec in WeaponItems.All)
        {
            if (string.IsNullOrEmpty(spec.Id))
                issues.Add("[3] 存在 Id 为空的 WeaponItemSpec。");
            if (string.IsNullOrEmpty(spec.Prefab))
                issues.Add($"[3] spec '{spec.Id}' 的 Prefab 为空。");
        }

        // 4) WeaponItemRegistration.WeaponItemIds 与单一物品表：数量一致 + 双向差集为空
        var regSet = WeaponItemRegistration.WeaponItemIds; // HashSet<string>(OrdinalIgnoreCase)
        if (regSet.Count != WeaponItems.All.Count)
            issues.Add($"[4] WeaponItemIds.Count = {regSet.Count}，WeaponItems.All.Count = {WeaponItems.All.Count}，不一致。");
        var specIds = new HashSet<string>(WeaponItems.Ids, StringComparer.OrdinalIgnoreCase);
        var missingInReg = specIds.Except(regSet, StringComparer.OrdinalIgnoreCase).ToArray();
        var extraInReg = regSet.Except(specIds, StringComparer.OrdinalIgnoreCase).ToArray();
        if (missingInReg.Length > 0)
            issues.Add("[4] 存在于 WeaponItems 但缺失于 WeaponItemIds 的 id: " + string.Join(", ", missingInReg));
        if (extraInReg.Length > 0)
            issues.Add("[4] 存在于 WeaponItemIds 但不属于 WeaponItems 的 id: " + string.Join(", ", extraInReg));

        // 5) ConsoleSpawnPatch.CustomItemPrefabs：只校验「武器 id 子集」是否齐全且值一致。
        //    该字典是医疗 mod 的共享容器，医疗侧会用 MedicalItems.All（42 条医疗 id）预填充，
        //    Register() 再追加 219 条武器 id，因此运行时 key 集合是 WeaponItems.Ids 的**超集**。
        //    额外的医疗 id 属合法，不能按双向差集判为 issue（否则每次启动都会误报约 42 条）。
        var prefabs = TryLocatePrefabDictionary();
        if (prefabs == null)
        {
            issues.Add("[5] 无法访问 ConsoleSpawnPatch.CustomItemPrefabs（反射未定位到该字段），跳过第 5 项校验。");
        }
        else
        {
            var keySet = new HashSet<string>(prefabs.Keys, StringComparer.OrdinalIgnoreCase);
            var missingKeys = specIds.Except(keySet, StringComparer.OrdinalIgnoreCase).ToArray();
            if (missingKeys.Length > 0)
                issues.Add("[5] 存在于 WeaponItems 但缺失于 CustomItemPrefabs 的 id: " + string.Join(", ", missingKeys));

            // 用大小写不敏感包装，避免字典默认比较器与 spec.Id 大小写不一致
            var ci = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in prefabs) ci[kv.Key] = kv.Value;
            foreach (var spec in WeaponItems.All)
            {
                if (string.IsNullOrEmpty(spec.Id)) continue;
                if (!ci.TryGetValue(spec.Id, out var prefab))
                    issues.Add($"[5] prefabs 缺少 id '{spec.Id}' 的条目。");
                else if (!string.Equals(prefab, spec.Prefab, StringComparison.Ordinal))
                    issues.Add($"[5] prefabs['{spec.Id}'] = '{prefab}'，与 spec.Prefab = '{spec.Prefab}' 不一致。");
            }
        }

        if (issues.Count == 0) return Array.Empty<string>();
        return issues;
    }

    /// <summary>
    /// 过渡期：按简单类型名反射定位医疗程序集里 ConsoleSpawnPatch 的 CustomItemPrefabs 字典。
    /// 刻意不写医疗程序集命名空间字面量（Core/*.cs 自包含规则），也不依赖该字段的编译期可见性。
    /// 找不到 / 类型不匹配时返回 null，由调用方记「无法访问，跳过」issue。
    /// </summary>
    private static IDictionary<string, string>? TryLocatePrefabDictionary()
    {
        const string typeName = "ConsoleSpawnPatch";
        const string fieldName = "CustomItemPrefabs";
        var flags = System.Reflection.BindingFlags.Static
                  | System.Reflection.BindingFlags.Public
                  | System.Reflection.BindingFlags.NonPublic;

        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (Exception) { continue; }

            foreach (var t in types)
            {
                if (!string.Equals(t.Name, typeName, StringComparison.Ordinal)) continue;
                var field = t.GetField(fieldName, flags);
                if (field == null) continue;

                object? raw;
                try { raw = field.GetValue(null); }
                catch (Exception) { continue; }

                if (raw is IDictionary<string, string> dict)
                    return dict;
            }
        }
        return null;
    }
}
