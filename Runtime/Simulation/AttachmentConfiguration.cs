using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>W3：普通配件与带电可穿戴物的统一生成配置。</summary>
public static class AttachmentConfiguration
{
    public static void Apply(AttachmentDef def, Item item)
    {
        item.id = def.Id;
        item.SetCondition(1f);
        var stats = item.Stats;
        stats.usable = false;
        stats.usableOnLimb = false;
        stats.usableWithLMB = false;
        stats.autoAttack = false;
        stats.wearable = false;
        stats.category = "utility";
        stats.tags = def.SpawnTags;
        stats.SetTags();
        stats.weight = def.Weight;
        stats.value = def.Value;
        stats.destroyAtZeroCondition = def.DestroyAtZeroCondition;

        if (def.FlashlightTemplate)
        {
            var lightItem = item.GetComponent<LightItem>();
            if (lightItem != null) Object.Destroy(lightItem);
            var light = item.GetComponentInChildren<UnityEngine.Rendering.Universal.Light2D>();
            if (light != null) light.enabled = false;
        }
        if (def.SmallBattery) Framework.TacticalLightHelper.EnsureSmallBattery(item);

        var icon = WeaponAssets.GetIconAtPpuAndPivot(def.IconFile, "spawn", def.SpawnIconPpu,
            new Vector2(def.SpawnPivotX, def.SpawnPivotY));
        var renderer = item.GetComponent<SpriteRenderer>();
        if (icon != null && renderer != null) renderer.sprite = icon;
        ResizeCollider(item);
    }

    public static void Apply(PoweredWearableDef def, Item item)
    {
        item.id = def.Id;
        // 与旧 NVG 一致：bruisekit 也可能存在继承的灯组件，不能带入可穿戴物。
        var lightItem = item.GetComponent<LightItem>();
        if (lightItem != null) Object.Destroy(lightItem);
        var light = item.GetComponentInChildren<UnityEngine.Rendering.Universal.Light2D>();
        if (light != null) Object.Destroy(light.gameObject);

        var battery = item.GetComponent<BatteryItem>();
        if (battery == null) battery = item.gameObject.AddComponent<BatteryItem>();
        item.battery = battery;
        battery.preset = def.MediumBattery ? BatteryItem.BatteryPreset.Medium : BatteryItem.BatteryPreset.Small;
        float charge = def.MediumBattery ? 100f : 50f;
        battery.maxAllowedCharge = charge;
        battery.maxCharge = charge;
        battery.batteryType = def.MediumBattery ? "mediumbattery" : "smallbattery";
        item.SetCondition(1f);

        var icon = WeaponAssets.GetIconAtPpu(def.IconFile, "spawn", 8.5f);
        var renderer = item.GetComponent<SpriteRenderer>();
        if (icon != null && renderer != null) renderer.sprite = icon;
        ResizeCollider(item);
    }

    private static void ResizeCollider(Item item)
    {
        var renderer = item.GetComponent<SpriteRenderer>();
        if (renderer == null || renderer.sprite == null) return;
        var collider = item.GetComponent<BoxCollider2D>();
        if (collider == null) collider = item.gameObject.AddComponent<BoxCollider2D>();
        collider.size = renderer.sprite.bounds.size;
        collider.offset = Vector2.zero;
    }
}
