// ============================================================================
// WeaponCatalogConsistency.cs —— 注册链路数据层一致性自检（供下一阶段接入
// WeaponDiagnostics.Validate()）。本阶段只建立该类，不改动 Plugin.cs / WeaponDiagnostics.cs。
//
// 过渡期依赖说明（P2 移除）：
//   （v3 W1：第 5 项已删除，不再读取医疗程序集。）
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

        // 5)（v3 W1 删除）原来反射读医疗 mod 的 ConsoleSpawnPatch.CustomItemPrefabs 核对映射；
        //    武器 mod 的预制体映射现在直接读物品表（WeaponPrefabs），没有第二份可以核对。

        if (issues.Count == 0) return Array.Empty<string>();
        return issues;
    }

}
