using CUTarkovWeaponMod.Core;
using System;
using System.IO;
using System.Reflection;
using BepInEx;
using CUCoreLib.Data;
using CUTarkovMedicalMod.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// T7 双目热成像目镜：复用夜视仪的眼睛槽、电池与开关流程。
/// 使用短 ID t7，满电续航 17 分钟，并参与夜视仪随机池。
/// </summary>
public static class T7ThermalItemSystem
{
    public const string ItemKey = "t7";
    public const string BaseGameItemId = "bruisekit";
    public const string WearSlotId = "eyes";

    public static string DisplayName => WeaponLocalization.Tr("t7.name");
    public static string Description => WeaponLocalization.Tr("t7.desc");

    public static float Weight = 0.3f;
    public static int Value = 39;
    public static int RecognitionMin = 7;
    public static int WearableVisualOffset = 6;

    private static Sprite? _cachedIcon;

    public static bool IsT7Request(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsT7Request(request)) return;
        item.id = ItemKey;

        var lightItem = item.GetComponent<LightItem>();
        if (lightItem != null) UnityEngine.Object.Destroy(lightItem);
        var light2d = item.GetComponent<Light2D>();
        if (light2d != null) UnityEngine.Object.Destroy(light2d);
        var childLight2d = item.GetComponentInChildren<Light2D>();
        if (childLight2d != null) UnityEngine.Object.Destroy(childLight2d.gameObject);

        EnsureBatteryItem(item);

        var icon = TryLoadIcon();
        var renderer = item.GetComponent<SpriteRenderer>();
        if (icon != null && renderer != null) renderer.sprite = icon;
        ResizeColliderToSprite(item);
    }

    public static void EnsureBatteryItem(Item item)
    {
        var battery = item.GetComponent<BatteryItem>();
        if (battery == null) battery = item.gameObject.AddComponent<BatteryItem>();
        item.battery = battery;
        battery.preset = BatteryItem.BatteryPreset.Medium;
        battery.maxAllowedCharge = 100f;
        battery.batteryType = "mediumbattery";
        battery.maxCharge = 100f;
        item.SetCondition(1f);
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey)) return false;
        try
        {
            var info = new ItemInfo
            {
                fullName = DisplayName,
                description = Description,
                category = "custom",
                slotRotation = 0f,
                usable = false,
                usableOnLimb = false,
                destroyAtZeroCondition = false,
                wearable = true,
                desiredWearLimb = "Head",
                wearSlotId = WearSlotId,
                wearableVisualOffset = WearableVisualOffset,
                weight = Weight,
                value = Value,
                rec = new Recognition(RecognitionMin),
                wearableArmor = 0f,
                wearableHitDurabilityLossMultiplier = 0f,
                wearableIsolation = 0f,
            };
            info.SetTags();
            Item.GlobalItems[ItemKey] = info;
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[T7Thermal] Registration failed: {ex}");
            return false;
        }
    }

    public static void RegisterWithCUCoreLib(CustomItemInfo customInfo)
    {
        var icon = TryLoadIcon();
        if (icon != null)
        {
            customInfo.Icon = icon;
            customInfo.WornSprite = icon;
            customInfo.WornSpriteOffset = Vector2.zero;
        }
        customInfo.Battery = new BatteryProperties
        {
            Preset = BatteryItem.BatteryPreset.Medium,
            SpawnWithBattery = true,
        };
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "equipment", "t7thermal.png");
            if (!File.Exists(iconPath))
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "equipment", "pvs31a.png");
            if (!File.Exists(iconPath)) return null;

            var texture = new Texture2D(2, 2);
            if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(iconPath), false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            _cachedIcon = Sprite.Create(texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 8.5f);
            _cachedIcon.name = "t7thermal-placeholder-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[T7Thermal] Placeholder icon: {ex.Message}");
        }
        return _cachedIcon;
    }

    public static Sprite? TryLoadIconPublic() => TryLoadIcon();

    public static void ResizeColliderToSprite(Item item)
    {
        var renderer = item.GetComponent<SpriteRenderer>();
        if (renderer == null || renderer.sprite == null) return;
        var collider = item.GetComponent<BoxCollider2D>();
        if (collider == null) collider = item.gameObject.AddComponent<BoxCollider2D>();
        collider.size = renderer.sprite.bounds.size;
        collider.offset = Vector2.zero;
    }
}
