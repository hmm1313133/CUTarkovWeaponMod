// ============================================================================
// 物品本地化 key 的解析规则（纯数据 + 纯逻辑，不引用 Unity / CUCoreLib / BepInEx，
// 测试工程通过 <Compile Link> 直接编译同一份实现）。
//
// Lang/{lang}.json 里部分配件用带前缀的 key：前握把 foregrip_*、护木 handguard_*。
// 注册链路以前只查 "<id>.name"，这些物品于是把原始 key 当名字显示
// （实机 2026-12-11：rk2 等 10 个配件没有名称和介绍）。
// 生产注册、语言切换与 weapondiag 必须共用这一份候选顺序，避免再次分叉。
// ============================================================================

using System.Collections.Generic;

namespace CUTarkovWeaponMod.Core;

/// <summary>物品本地化 key 的候选顺序。</summary>
public static class LocalizationKeys
{
    /// <summary>别名 key 前缀，按顺序回退。</summary>
    public static readonly string[] ItemKeyPrefixes = { "foregrip_", "handguard_" };

    /// <summary>按 id + 后缀依次给出候选 key：先直接 key，再各别名前缀。</summary>
    public static IEnumerable<string> Candidates(string id, string suffix)
    {
        if (string.IsNullOrEmpty(id)) yield break;
        yield return id + suffix;
        foreach (var prefix in ItemKeyPrefixes)
            yield return prefix + id + suffix;
    }
}
