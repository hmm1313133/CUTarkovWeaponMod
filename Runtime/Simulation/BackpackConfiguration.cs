using System;
using System.Collections.Generic;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 背包生成配置：取代 11 份完全相同的 ConfigureSpawnedItem。
/// 容器参数直接写组件；rippable 的 CraftingQuality、衰减字段与旧代码一致。
/// </summary>
public static class BackpackConfiguration
{
    public static void Apply(BackpackDef def, Item item)
    {
        if (item == null) return;
        item.id = def.Id;
        item.SetCondition(1f);

        var stats = item.Stats;
        stats.tags = "rippable";
        stats.SetTags();
        stats.qualities ??= new List<CraftingQuality>();
        stats.qualities.RemoveAll(q => q.id == "rippable");
        stats.qualities.Add(new CraftingQuality("rippable", def.RippableAmount));

        // 全部 11 个背包在生成阶段都写衰减（含注册阶段不写的 6lbt2670）。
        stats.rotSpeed = def.RotSpeed;
        stats.decayMinutes = def.DecayMinutes;
        stats.decayInfo = BackpackDef.DecayFlags;

        var container = item.GetComponent<Container>();
        if (container == null) container = item.gameObject.AddComponent<Container>();
        item.cont = container;
        container.maxWeight = def.Capacity;
        container.maxWeightPerItem = def.MaxWeightPerItem > 0f ? def.MaxWeightPerItem : 3f;
        container.encumberanceMult = def.EncumbranceMultiplier;

        if (def.CopyMedkitTagRestriction) CopyMedkitTagRestriction(item, container);
    }

    /// <summary>
    /// 6lbt2670 专属：从原版 medkit 预制体复制 tagRestriction，使 SFMP 与原版医疗箱
    /// 使用同一套物品过滤。标签内容在游戏数据里，静态提取不到，必须运行时复制。
    /// </summary>
    internal static void CopyMedkitTagRestriction(Item item, Container container)
    {
        try
        {
            var prefab = Resources.Load<GameObject>("medkit");
            var prefabContainer = prefab != null ? prefab.GetComponent<Container>() : null;
            if (prefabContainer != null && prefabContainer.tagRestriction is { Length: > 0 })
                container.tagRestriction = (string[])prefabContainer.tagRestriction.Clone();
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[Backpack] medkit tagRestriction copy failed for '{item.id}': {ex.Message}");
        }
    }
}

/// <summary>
/// 6lbt2670 的医疗过滤必须在 CUCoreLib 应用容器属性**之后**再补一次：
/// ItemRegistryPatches.ApplyContainerProperties 会写
/// `tagRestriction = def.Container.TagRestriction ?? new string[0]`，
/// 而注册期无法给出这份标签（在游戏数据里），于是 Item.Start /
/// Body.AutoPickUpItem 会把 ConfigureSpawnedItem 复制好的过滤清空。
/// 旧路径同样不设 TagRestriction，也存在被覆盖的窗口；本补丁把这个窗口关掉，
/// 保证直接实例化与 CUCoreLib 模板两条路径都保留过滤（见附录 A 的 6lbt2670 条目）。
/// </summary>
[HarmonyPatch(typeof(Item), "Start")]
public static class BackpackTagRestrictionPatch
{
    [HarmonyPostfix]
    public static void Postfix(Item __instance)
    {
        var item = __instance;
        if (item == null || item.cont == null) return;
        if (!WeaponItemDefs.TryGet(item.id, out var entry) || entry.Backpack is not { } pack) return;
        if (!pack.CopyMedkitTagRestriction) return;
        if (item.cont.tagRestriction is { Length: > 0 }) return;
        BackpackConfiguration.CopyMedkitTagRestriction(item, item.cont);
    }
}

