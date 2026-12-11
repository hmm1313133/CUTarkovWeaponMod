using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using CUTarkovWeaponMod.Core;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;
// 数据层单一事实来源：id 清单与 id→prefab 映射已收敛到 CUTarkovWeaponMod.Core.WeaponItems，
// 禁止再在本文件（或任何其它文件）手写第二份 id 清单 / prefab 赋值。
// 仅使用权威数据 Id / Prefab；玩法数值与注册时机（Item.SetupItems Postfix、
// ConfigureWeaponItem 分发、EnsureRegisteredInItemTable）本阶段保持不动。

/// <summary>
/// 枪械物品注册系统。
/// 在启动时注册枪械/弹匣/弹药的配置器与配件安装条件（v3 起不再依赖医疗 mod）。
/// </summary>
public static class WeaponItemRegistration
{
    /// <summary>
    /// 所有武器物品 ID 集合。已从 CUTarkovWeaponMod.Core.WeaponItems.Ids 派生（单一事实来源），
    /// 不再手写第二份 id 清单；保留 public static readonly 可见性供其它文件消费。
    /// </summary>
    public static readonly HashSet<string> WeaponItemIds =
        new(WeaponItems.Ids, StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为武器模组自定义物品 ID</summary>
    public static bool IsWeaponItem(string id) => WeaponItems.IsWeaponItem(id);

    /// <summary>
    /// 一致性断言（fail-fast）：单一物品表必须为 219 条且每条 Prefab 非空，否则拒绝注册，
    /// 与 WeaponItems 静态构造对重复 id 的 fail-fast 策略一致。
    /// 仅校验权威数据（Id 数量 / Prefab），不触碰任何推断玩法数值。
    /// </summary>
    private static void ValidateWeaponCatalog()
    {
        if (WeaponItems.All.Count != 219)
            throw new InvalidOperationException(
                $"[WeaponCatalog] WeaponItems.All.Count = {WeaponItems.All.Count}, expected 219; " +
                "single source of truth is inconsistent, registration aborted (fail-fast).");
        foreach (var spec in WeaponItems.All)
            if (string.IsNullOrEmpty(spec.Prefab))
                throw new InvalidOperationException(
                    $"[WeaponCatalog] spec {spec.Id} has empty Prefab; registration aborted (fail-fast).");
    }

    /// <summary>
    /// 注册所有枪械物品到控制台生成系统和物品配置系统。
    /// </summary>
    public static void Register()
    {
        // 一致性断言：单一物品表条目数与 Prefab 完整性（fail-fast）
        ValidateWeaponCatalog();

        // v3 W1：预制体映射直接读 WeaponItems（WeaponPrefabs），生成回退与控制台补全由
        // WeaponSpawnFallbackPatch / WeaponConsoleAutofillPatch 自己提供，不再写进医疗 mod 的字典。

        // W3：工具与前提从定义派生。TSM 只由 AXMC 运行时规则检查，
        // 不注册全局 AND 前提，保持旧 ToolSystem 行为。
        foreach (var def in Core.Defs.AttachmentDefs.All)
        {
            if (def.RequiresLeatherman) ToolSystem.RegisterAttachmentRequiringLeatherman(def.Id);
            if (def.PdcPrerequisite) ToolSystem.RegisterPrerequisite(def.Id, "pdc");
            if (def.Prerequisite == "awlw") ToolSystem.RegisterPrerequisite(def.Id, "awlw");
            if (def.RailPrerequisite)
                ToolSystem.RegisterOrPrerequisite(def.Id, "moeakm", "hexagonak_hg", "akml");
        }

        Plugin.Log.LogInfo("[WeaponRegistration] Registered weapon items in console spawn system.");
        Plugin.Log?.LogInfo($"[WeaponCatalog] registered {WeaponItems.All.Count} specs from single source of truth.");
    }

    /// <summary>网络生成的自定义物品：按 item.id 重新应用枪械配置。</summary>
    public static bool ConfigureNetworkItem(Item item)
    {
        if (item == null || string.IsNullOrEmpty(item.id)) return false;
        if (!IsWeaponItem(item.id)) return false;

        // 客机 CustomInstantiate 得到的自定义枪模板可能没有 GunScript；
        // 原版配置只写已有组件，这里先补组件，配置才有意义。
        if (item.GetComponent<GunScript>() == null && item.Stats != null && item.Stats.tags != null
            && item.Stats.tags.Contains("gun"))
        {
            Plugin.Log.LogError($"[WeaponRegistration] Rejected incomplete gun resource '{item.id}'.");
            return false;
        }
        if (item.GetComponent<GunScript>() != null && item.GetComponent<GunAttachmentHolder>() == null)
            item.gameObject.AddComponent<GunAttachmentHolder>();

        // 自定义枪的 ItemInfo.useAction 可能为空，导致左键永远不会设置 triggerPressed。
        var stats = item.Stats;
        if (item.GetComponent<GunScript>() != null && stats != null && stats.useAction == null
            && Item.GlobalItems.TryGetValue("rifle", out var rifleStats))
        {
            stats.useAction = rifleStats.useAction;
            stats.autoAttack = true;
            stats.usableWithLMB = true;
            Plugin.Log.LogWarning($"[WeaponRegistration] Copied gun useAction to network item '{item.id}'.");
        }

        var request = new WeaponGrantRequest(item.id, item.id, 1, "network", item.id);
        return ConfigureWeaponItem(item, request);
    }

    /// <summary>
    /// 配置枪械/弹匣/弹药物品实例。
    /// 返回 true 表示已处理，false 表示不是枪械物品（交给其他处理器）。
    /// </summary>
    internal static bool ConfigureWeaponItem(Item item, WeaponGrantRequest request)
    {
        if (Runtime.Simulation.ItemDefinitionConfiguration.TryConfigure(item, request.ItemKey))
            return true;

        // 枪械：按当前弹匣状态设置背包图标（空枪显示无弹匣贴图）。
        // 这里覆盖控制台/终端生成、世界掉落、模板预创建等所有走 ConfigureCustomItem 的路径；
        // 装/卸弹匣时由合成器（GunVisualComposer.Rebuild）再次刷新。
        GunVisualComposer.ApplyStateInventoryIcon(item);

        return true;
    }
}

/// <summary>
/// Item.SetupItems postfix：补齐依赖原版运行时模板的字段，然后初始化物品模板。
/// 所有 219 个完整 CustomItemInfo 已在 Awake 注册；这里不再删除或重建 GlobalItems。
/// </summary>
[HarmonyPatch(typeof(Item), nameof(Item.SetupItems))]
public static class WeaponItemRegistryPatch
{
    [HarmonyPostfix]
    public static void Postfix()
    {
        // W3：字段补齐只在 OnItemsSetup 中执行一次；SetupItems 可能因内容重载重复进入，
        // 不能在这里先写一遍再写一遍。

        // 初始化 CUCoreLib 模板与地堡；严格热重载期间的注册异常保持隔离。
        try
        {
            Plugin.IntegrationMode?.OnItemsSetup();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[WeaponRegistration] OnItemsSetup() failed: {ex}");
        }
    }
}
