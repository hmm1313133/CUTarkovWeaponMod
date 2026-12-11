using System;
using System.Collections.Generic;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 可穿戴护具的生成配置，取代 42 份逐字复制的 ConfigureSpawnedItem。
/// 容器、衰减、Stats 覆写的有无由 <see cref="WearableDef"/> 的标记逐条决定，
/// 与旧代码一一对应（见 tests 的 WearableValueTests）。
/// </summary>
public static class WearableConfiguration
{
    public static void Apply(WearableDef def, Item item)
    {
        if (item == null) return;
        item.id = def.Id;
        item.SetCondition(1f);

        if (def.StripPrefabLights) StripLights(item);

        if (def.ContainerCapacity > 0f)
        {
            var container = item.GetComponent<Container>();
            if (container == null) container = item.gameObject.AddComponent<Container>();
            container.maxWeight = def.ContainerCapacity;
            container.maxWeightPerItem = def.ContainerMaxWeightPerItem > 0f ? def.ContainerMaxWeightPerItem : 3f;
            container.encumberanceMult = def.ContainerEncumbrance;
            item.cont = container;
        }

        // Item.Stats 是共享表对象（GetItem(id)），这些写入与旧实现一样是全局表写入。
        var stats = item.Stats;
        if (def.SpawnSyncsWearableStats) SyncWearableStats(def, stats);
        if (def.SpawnWritesHitMultiplier && def.HitDurabilityLossMultiplier is { } hit)
            stats.wearableHitDurabilityLossMultiplier = hit;
        if (def.SpawnWritesDecay)
        {
            stats.rotSpeed = def.RotSpeed;
            stats.decayMinutes = def.DecayMinutes;
            stats.decayInfo = WearableDef.DecayFlags;
        }
    }

    /// <summary>TK Fast MT / 面罩：旧 ConfigureSpawnedItem 把全部 wearable 字段同步到 Stats。</summary>
    private static void SyncWearableStats(WearableDef def, ItemInfo stats)
    {
        stats.wearable = true;
        stats.wearSlotId = def.WearSlotId;
        stats.desiredWearLimb = def.DesiredWearLimb;
        stats.wearableArmor = def.Armor;
        stats.wearableIsolation = def.Isolation;
        stats.wearableVisualOffset = def.VisualOffset;
        stats.weight = def.Weight;
        stats.value = def.Value;
        if (def.HitDurabilityLossMultiplier is { } hit)
            stats.wearableHitDurabilityLossMultiplier = hit;
    }

    /// <summary>
    /// TK Fast MT：bruisekit 预制体上的 LightItem / Light2D 会导致库存拖拽冻结，
    /// 旧实现逐个 Destroy，这里保留同样的移除顺序与范围。
    /// </summary>
    private static void StripLights(Item item)
    {
        var lightItem = item.GetComponent<LightItem>();
        if (lightItem != null) UnityEngine.Object.Destroy(lightItem);
        var light2d = item.GetComponent<Light2D>();
        if (light2d != null) UnityEngine.Object.Destroy(light2d);
        var childLight2d = item.GetComponentInChildren<Light2D>();
        if (childLight2d != null) UnityEngine.Object.Destroy(childLight2d.gameObject);
    }
}
