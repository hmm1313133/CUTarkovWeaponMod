using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 原版预制体加载 + 回退链（针对图标/模板丢失类问题）。
///
/// 背景：本模组的自定义物品都靠"克隆原版预制体"生成 —— 弹匣 ← <c>riflemagazine</c>、
/// 枪 ← <c>rifle/pistol/shotgun</c>、弹药 ← <c>556round/12gauge</c>、配件与护甲 ← <c>bruisekit</c>。
/// 而 CUCoreLib 的 <c>ChooseTemplateId</c> 只认 bandage / smallpack / flashlight / waterbottle / pistol，
/// 所以一旦 <see cref="Resources.Load{T}(string)"/> 拿不到原版预制体，弹匣就会退化成"绷带模板"
/// （没有 <c>AmmoScript</c>）→ 装不进枪、取不出子弹、外观也不对。
///
/// 在 Wine / 安卓模拟器 / 精简安装 / 非 Steam 版本等环境里，<c>Resources.Load</c> 可能返回 null
/// （资源加载时序、安装不完整、或游戏版本改名）。这里做两件事：
///   1. 原始 ID 拿不到时按回退链换用同类预制体（弹匣↔弹匣、枪↔枪、弹药↔弹药、医疗↔医疗）；
///   2. 每个 ID 只告警一次，并在注册结束时输出一行汇总，方便从玩家日志直接定位"缺哪个预制体"。
///
/// 注意：这里只是"读取"原版预制体，绝不会销毁/卸载它；
/// 模组对原版物品的封禁（<see cref="VanillaBlockPatch"/>）只销毁世界里已生成的**实例**，与预制体无关。
/// </summary>
internal static class VanillaPrefabFallback
{
    /// <summary>预制体回退链：key 缺失时按顺序尝试 value 中的同类预制体。</summary>
    private static readonly Dictionary<string, string[]> Chains = new(StringComparer.OrdinalIgnoreCase)
    {
        // 弹匣：两个原版弹匣预制体都带 AmmoScript，可互为回退（容量/口径由 ConfigureCustomItem 覆盖）
        { "riflemagazine", new[] { "smallmagazine" } },
        { "smallmagazine", new[] { "riflemagazine" } },
        // 枪械：三种原版枪都带 GunScript，可互为回退（伤害/供弹/外观全部由 ConfigureCustomItem 覆盖）
        { "rifle", new[] { "pistol", "shotgun" } },
        { "pistol", new[] { "rifle", "shotgun" } },
        { "shotgun", new[] { "rifle", "pistol" } },
        // 弹药：原版子弹预制体都带弹药属性
        { "556round", new[] { "12gauge" } },
        { "12gauge", new[] { "556round" } },
        // 医疗/杂项：自定义配件、护甲、食物都克隆 bruisekit
        { "bruisekit", new[] { "medkit" } },
        { "medkit", new[] { "bruisekit" } },
    };

    private static readonly HashSet<string> WarnedIds = new(StringComparer.OrdinalIgnoreCase);

    public static int OkCount { get; private set; }
    public static int FallbackCount { get; private set; }
    public static int MissingCount { get; private set; }

    private static readonly HashSet<string> MissingIds = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> FallbackIds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>加载原版预制体；失败时按回退链再试。<paramref name="usedId"/> 返回实际使用的 ID。</summary>
    public static GameObject? Load(string id, out string usedId)
    {
        usedId = id;
        if (string.IsNullOrEmpty(id)) return null;

        var prefab = Resources.Load<GameObject>(id);
        if (prefab != null)
        {
            OkCount++;
            return prefab;
        }

        if (Chains.TryGetValue(id, out var fallbacks))
        {
            foreach (var alt in fallbacks)
            {
                prefab = Resources.Load<GameObject>(alt);
                if (prefab == null) continue;
                usedId = alt;
                FallbackCount++;
                FallbackIds.Add(id + "→" + alt);
                if (WarnedIds.Add(id))
                    Plugin.Log.LogWarning($"[VanillaPrefab] '{id}' not found, using fallback '{alt}' instead.");
                return prefab;
            }
        }

        MissingCount++;
        MissingIds.Add(id);
        if (WarnedIds.Add(id))
            Plugin.Log.LogError(
                $"[VanillaPrefab] '{id}' not found and no fallback available. " +
                "Items cloned from it (mags/guns/ammo) will degrade to CUCoreLib's bandage template.");

        return null;
    }

    public static GameObject? Load(string id) => Load(id, out _);

    /// <summary>输出一行预制体可用性汇总（每次注册流程调用一次）。</summary>
    public static void LogSummary()
    {
        if (MissingCount == 0 && FallbackCount == 0)
        {
            Plugin.Log.LogInfo($"[VanillaPrefab] All base prefabs loaded OK ({OkCount} loads).");
            return;
        }

        var msg = $"[VanillaPrefab] Base prefab check: ok={OkCount}, fallback={FallbackCount}, missing={MissingCount}";
        if (FallbackIds.Count > 0)
            msg += $"; fallback used: {string.Join(", ", FallbackIds)}";
        if (MissingIds.Count > 0)
            msg += $"; MISSING: {string.Join(", ", MissingIds)}";
        Plugin.Log.LogWarning(msg);
    }
}
