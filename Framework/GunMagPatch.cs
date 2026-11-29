using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

using CUTarkovMedicalMod.Framework;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 自定义弹匣系统 — 为 AXMC (.338 LM) 和 DVL-10 (7.62x51) 提供专用弹匣。
/// 
/// 核心问题：
/// - 原版 GunScript.UnloadMag 硬编码 AmmoTypeToMagazine(Rifle) → "riflemagazine" (30发)
/// - 原版 GunScript.LoadMag 只检查 ammoType == gun.ammoType，任何 Rifle 弹匣都能装进自定义枪
/// 
/// 修复方案：
/// - Harmony Prefix GunScript.LoadMag → 限制自定义枪只接受对应弹匣ID
/// - Harmony Prefix GunScript.UnloadMag → 为自定义枪生成对应弹匣 + 播放自定义音效
/// - 自定义弹匣物品基于 "riflemagazine" prefab 克隆，修改 AmmoScript 字段 + 自定义图标
/// </summary>
public static class AXMCMagItemSystem
{
    public const string ItemKey = "axmc_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 10;

    public static string DisplayName => WeaponLocalization.Tr("axmc_mag.name");
    public static string Description => WeaponLocalization.Tr("axmc_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsAXMCMagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 配置生成的 AXMC 弹匣物品实例。
    /// </summary>
    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsAXMCMagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Rifle;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[AXMC_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        // 设置自定义图标
        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        // 添加标记组件
        var marker = item.gameObject.GetComponent<AXMCMagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<AXMCMagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[AXMC_MAG] Configured spawned item '{ItemKey}'.");
    }

    /// <summary>
    /// 在 Item.GlobalItems 注册 AXMC 弹匣的 ItemInfo。
    /// 克隆 riflemagazine 的 ItemInfo，修改名称、描述、重量、价值。
    /// </summary>
    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[AXMC_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[AXMC_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[AXMC_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.55f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 20,
            tags = "belttool",
            rec = new Recognition(7),
        };

        // 设置 useAction 为 UnloadRound
        var useMethod = typeof(AXMCMagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.55f,
            scaleWeightWithCondition = false,
            value = 20,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(AXMCMagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    /// <summary>
    /// 弹匣使用动作 — 退出一发子弹。
    /// </summary>
    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    // ===== Icon =====

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            // Unity 不支持 WebP 格式，优先使用 PNG
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "ax", "axmc_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "ax", "axmc_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 26.7f);
            _cachedIcon.name = "axmc-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[AXMC_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class AXMCMagItemMarker : MonoBehaviour
{
    public string displayName = AXMCMagItemSystem.DisplayName;
    public string description = AXMCMagItemSystem.Description;
}

// ===== DVL-10 弹匣 =====

public static class DVL10MagItemSystem
{
    public const string ItemKey = "dvl10_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 10;

    public static string DisplayName => WeaponLocalization.Tr("dvl10_mag.name");
    public static string Description => WeaponLocalization.Tr("dvl10_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsDVL10MagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsDVL10MagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Rifle;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[DVL10_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<DVL10MagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<DVL10MagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[DVL10_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[DVL10_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[DVL10_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[DVL10_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.35f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 17,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(DVL10MagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.35f,
            scaleWeightWithCondition = false,
            value = 17,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(DVL10MagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    // ===== Icon =====

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            // Unity 不支持 WebP 格式，优先使用 PNG
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "dvl10", "dvl10_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "dvl10", "dvl10_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 26.7f);
            _cachedIcon.name = "dvl10-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[DVL10_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class DVL10MagItemMarker : MonoBehaviour
{
    public string displayName = DVL10MagItemSystem.DisplayName;
    public string description = DVL10MagItemSystem.Description;
}

// ===== AKM 弹匣 =====

public static class AKMMagItemSystem
{
    public const string ItemKey = "akm_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 30;

    public static string DisplayName => WeaponLocalization.Tr("akm_mag.name");
    public static string Description => WeaponLocalization.Tr("akm_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsAKMMagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsAKMMagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Rifle;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[AKM_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<AKMMagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<AKMMagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[AKM_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[AKM_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[AKM_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[AKM_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.4f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 32,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(AKMMagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.4f,
            scaleWeightWithCondition = false,
            value = 32,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(AKMMagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    // ===== Icon =====

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "akm", "akm_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "akm", "akm_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 20f);
            _cachedIcon.name = "akm-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[AKM_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class AKMMagItemMarker : MonoBehaviour
{
    public string displayName = AKMMagItemSystem.DisplayName;
    public string description = AKMMagItemSystem.Description;
}

// ===== Deagle Magazine (.50 AE, 7 rounds) =====

public static class DeagleMagItemSystem
{
    public const string ItemKey = "deagle_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 7;

    public static string DisplayName => WeaponLocalization.Tr("deagle_mag.name");
    public static string Description => WeaponLocalization.Tr("deagle_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsDeagleMagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsDeagleMagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Pistol;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[Deagle_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<DeagleMagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<DeagleMagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[Deagle_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[Deagle_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[Deagle_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[Deagle_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 14,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(DeagleMagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            value = 14,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(DeagleMagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    // ===== Icon =====

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "deagle", "deagle_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "deagle", "deagle_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 26.7f);
            _cachedIcon.name = "deagle-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Deagle_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class DeagleMagItemMarker : MonoBehaviour
{
    public string displayName = DeagleMagItemSystem.DisplayName;
    public string description = DeagleMagItemSystem.Description;
}

// ===== Glock 17 Magazine (9x19, 17 rounds) =====

public static class Glock17MagItemSystem
{
    public const string ItemKey = "glock17_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 17;

    public static string DisplayName => WeaponLocalization.Tr("glock17_mag.name");
    public static string Description => WeaponLocalization.Tr("glock17_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsGlock17MagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsGlock17MagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Pistol;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[Glock17_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<Glock17MagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<Glock17MagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[Glock17_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[Glock17_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[Glock17_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[Glock17_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 17,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(Glock17MagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            value = 17,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(Glock17MagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "glock", "glock_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "glock", "glock_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 26.7f);
            _cachedIcon.name = "glock17-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Glock17_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class Glock17MagItemMarker : MonoBehaviour
{
    public string displayName = Glock17MagItemSystem.DisplayName;
    public string description = Glock17MagItemSystem.Description;
}

// ===== M4A1 Magazine (5.56x45, 30 rounds) =====

public static class M4A1MagItemSystem
{
    public const string ItemKey = "m4a1_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 30;

    public static string DisplayName => WeaponLocalization.Tr("m4a1_mag.name");
    public static string Description => WeaponLocalization.Tr("m4a1_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsM4A1MagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsM4A1MagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Rifle;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[M4A1_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<M4A1MagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<M4A1MagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[M4A1_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[M4A1_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[M4A1_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[M4A1_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.4f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 32,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(M4A1MagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.4f,
            scaleWeightWithCondition = false,
            value = 32,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(M4A1MagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "m4", "m4a1_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "m4", "m4a1_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 20f);
            _cachedIcon.name = "m4a1-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[M4A1_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class M4A1MagItemMarker : MonoBehaviour
{
    public string displayName = M4A1MagItemSystem.DisplayName;
    public string description = M4A1MagItemSystem.Description;
}

// ===== P90 Magazine (5.7x28, 50 rounds) =====

public static class P90MagItemSystem
{
    public const string ItemKey = "p90_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 50;

    public static string DisplayName => WeaponLocalization.Tr("p90_mag.name");
    public static string Description => WeaponLocalization.Tr("p90_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsP90MagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsP90MagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Rifle;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[P90_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<P90MagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<P90MagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[P90_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[P90_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[P90_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[P90_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.5f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 55,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(P90MagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.5f,
            scaleWeightWithCondition = false,
            value = 55,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(P90MagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "p90", "p90_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "p90", "p90_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.3f, 0.5f), 19f);
            _cachedIcon.name = "p90-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[P90_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class P90MagItemMarker : MonoBehaviour
{
    public string displayName = P90MagItemSystem.DisplayName;
    public string description = P90MagItemSystem.Description;
}

// ===== UMP 45 Magazine (.45 ACP, 25 rounds) =====

public static class UMP45MagItemSystem
{
    public const string ItemKey = "ump45_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 25;

    public static string DisplayName => WeaponLocalization.Tr("ump45_mag.name");
    public static string Description => WeaponLocalization.Tr("ump45_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsUMP45MagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsUMP45MagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Pistol;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[UMP45_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<UMP45MagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<UMP45MagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[UMP45_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[UMP45_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[UMP45_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[UMP45_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 26,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(UMP45MagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            value = 26,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(UMP45MagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "ump45", "ump45_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "ump45", "ump45_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            // 在弹匣图标底部添加半透明灰黑色圆圈背景，增加世界掉落辨识度
            AddGroundCircle(texture);

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 19f);
            _cachedIcon.name = "ump45-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[UMP45_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }

    /// <summary>
    /// 在弹匣图标纹理底部绘制半透明灰黑色圆圈背景，增加世界掉落辨识度。
    /// alpha=51 (约20%)，颜色为深灰 (40,40,40)。
    /// </summary>
    private static void AddGroundCircle(Texture2D texture)
    {
        try
        {
            int w = texture.width;
            int h = texture.height;
            var pixels = texture.GetPixels();

            float cx = w * 0.5f;
            float cy = h * 0.2f;
            float radius = w * 0.55f;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - cx;
                    float dy = y + 0.5f - cy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);

                    if (dist <= radius)
                    {
                        int idx = y * w + x;
                        if (pixels[idx].a < 0.1f)
                        {
                            float edge = Mathf.Clamp01((radius - dist) / 2f);
                            pixels[idx] = new Color(0.157f, 0.157f, 0.157f, 0.2f * edge);
                        }
                    }
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[UMP45_MAG] Failed to add ground circle: {ex.Message}");
        }
    }
}

public sealed class UMP45MagItemMarker : MonoBehaviour
{
    public string displayName = UMP45MagItemSystem.DisplayName;
    public string description = UMP45MagItemSystem.Description;
}

// ===== RPD Magazine (7.62x39, 100 rounds) =====

public static class RPDMagItemSystem
{
    public const string ItemKey = "rpd_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 100;

    public static string DisplayName => WeaponLocalization.Tr("rpd_mag.name");
    public static string Description => WeaponLocalization.Tr("rpd_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsRPDMagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsRPDMagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Rifle;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[RPD_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<RPDMagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<RPDMagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[RPD_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[RPD_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[RPD_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[RPD_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 1f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 110,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(RPDMagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 1f,
            scaleWeightWithCondition = false,
            value = 110,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(RPDMagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "rpd", "rpd_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "rpd", "rpd_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 35f);
            _cachedIcon.name = "rpd-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[RPD_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class RPDMagItemMarker : MonoBehaviour
{
    public string displayName = RPDMagItemSystem.DisplayName;
    public string description = RPDMagItemSystem.Description;
}

// ===== USP Magazine (.45 ACP, 12 rounds) =====

public static class USPMagItemSystem
{
    public const string ItemKey = "usp_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 12;

    public static string DisplayName => WeaponLocalization.Tr("usp_mag.name");
    public static string Description => WeaponLocalization.Tr("usp_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsUSPMagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsUSPMagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Pistol;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<USPMagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<USPMagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[USP_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[USP_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[USP_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[USP_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 12,
            tags = "belttool",
            rec = new Recognition(7),
        };
        clone.SetTags();
        var useMethod = typeof(USPMagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(typeof(ItemInfo.Use), useMethod);
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.15f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 12,
            tags = "belttool",
            rec = new Recognition(7),
        };
        info.SetTags();
        var useMethod = typeof(USPMagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(typeof(ItemInfo.Use), useMethod);
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null) ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "usp", "usp_magazine.png");

            if (File.Exists(iconPath))
            {
                var bytes = File.ReadAllBytes(iconPath);
                var texture = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;

                _cachedIcon = Sprite.Create(texture,
                    new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), 26.7f);
                _cachedIcon.name = "usp-mag-icon";
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[USP_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class USPMagItemMarker : MonoBehaviour
{
    public string displayName = USPMagItemSystem.DisplayName;
    public string description = USPMagItemSystem.Description;
}

// ===== VSS Magazine (9x39, 30 rounds) =====

public static class VSSMagItemSystem
{
    public const string ItemKey = "vss_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 30;

    public static string DisplayName => WeaponLocalization.Tr("vss_mag.name");
    public static string Description => WeaponLocalization.Tr("vss_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsVSSMagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsVSSMagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Rifle;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0; // 空弹匣（世界生成时由 SpawnCustomItemAt 随机装弹）

            Plugin.Log.LogInfo($"[VSS_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<VSSMagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<VSSMagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[VSS_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[VSS_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[VSS_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[VSS_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            weight = 0.4f,
            scaleWeightWithCondition = false,
            combineable = true,
            value = 33,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(VSSMagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 0.4f,
            scaleWeightWithCondition = false,
            value = 33,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(VSSMagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "vss", "vss_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "vss", "vss_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 20f);
            _cachedIcon.name = "vss-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[VSS_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

public sealed class VSSMagItemMarker : MonoBehaviour
{
    public string displayName = VSSMagItemSystem.DisplayName;
    public string description = VSSMagItemSystem.Description;
}

// ===== AA-12 弹匣 =====

/// <summary>
/// AA-12 全自动霰弹枪弹鼓（20 发容量，发射 12 铅径霰弹）。
/// 基于 "riflemagazine" prefab 克隆。
/// </summary>
public static class AA12MagItemSystem
{
    public const string ItemKey = "aa12_mag";
    public const string BaseGameItemId = "riflemagazine";
    public const int MaxRounds = 20;

    public static string DisplayName => WeaponLocalization.Tr("aa12_mag.name");
    public static string Description => WeaponLocalization.Tr("aa12_mag.desc");

    private static Sprite? _cachedIcon;

    public static bool IsAA12MagRequest(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsAA12MagRequest(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
        {
            ammo.itemType = AmmoScript.AmmoItemType.Magazine;
            ammo.ammoType = GunScript.AmmoType.Shotgun;
            ammo.maxRounds = MaxRounds;
            ammo.rounds = 0;

            Plugin.Log.LogInfo($"[AA12_MAG] Configured AmmoScript: maxRounds={MaxRounds}, rounds={ammo.rounds}");
        }

        var icon = TryLoadIcon();
        if (icon != null)
        {
            var sr = item.GetComponent<SpriteRenderer>();
            if (sr != null)
                sr.sprite = icon;
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<AA12MagItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<AA12MagItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[AA12_MAG] Configured spawned item '{ItemKey}'.");
    }

    public static bool EnsureRegisteredInItemTable()
    {
        if (Item.GlobalItems.ContainsKey(ItemKey))
            return false;

        try
        {
            if (Item.GlobalItems.TryGetValue(BaseGameItemId, out var source))
            {
                Item.GlobalItems[ItemKey] = CloneItemInfo(source);
                Plugin.Log.LogInfo($"[AA12_MAG] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[AA12_MAG] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[AA12_MAG] Failed to register '{ItemKey}': {ex}");
            return false;
        }
    }

    private static ItemInfo CloneItemInfo(ItemInfo source)
    {
        var clone = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = source.category,
            slotRotation = source.slotRotation,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 1.2f,
            scaleWeightWithCondition = false,
            value = 25,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(AA12MagItemSystem).GetMethod(
            nameof(MagUseAction),
            BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            clone.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "custom",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            destroyAtZeroCondition = true,
            combineable = true,
            weight = 1.2f,
            scaleWeightWithCondition = false,
            value = 25,
            tags = "belttool",
            rec = new Recognition(7),
        };

        var useMethod = typeof(AA12MagItemSystem).GetMethod(
            nameof(MagUseAction), BindingFlags.Static | BindingFlags.NonPublic);
        if (useMethod != null)
        {
            info.useAction = (ItemInfo.Use)Delegate.CreateDelegate(
                typeof(ItemInfo.Use), useMethod);
        }

        info.SetTags();
        return info;
    }

    private static void MagUseAction(Body body, Item item)
    {
        var ammo = item.GetComponent<AmmoScript>();
        if (ammo != null)
            ammo.UnloadRound();
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "aa12", "aa12_magazine.png");

            if (!File.Exists(iconPath))
            {
                iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "aa12", "aa12_magazine.webp");
                if (!File.Exists(iconPath)) return null;
            }

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 26.7f);
            _cachedIcon.name = "aa12-mag-icon";
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[AA12_MAG] Failed to load icon: {ex.Message}");
        }

        return _cachedIcon;
    }

    private static void ResizeColliderToSprite(Item item)
    {
        var sr = item.GetComponent<SpriteRenderer>();
        if (sr == null || sr.sprite == null) return;
        var col = item.GetComponent<BoxCollider2D>();
        if (col == null) col = item.gameObject.AddComponent<BoxCollider2D>();
        var bounds = sr.sprite.bounds;
        col.size = new Vector2(bounds.size.x, bounds.size.y);
        col.offset = Vector2.zero;
    }
}

/// <summary>
/// AA-12 弹匣标记组件。
/// </summary>
public sealed class AA12MagItemMarker : MonoBehaviour
{
    public string displayName = AA12MagItemSystem.DisplayName;
    public string description = AA12MagItemSystem.Description;
}


// ===== Harmony Patches =====

/// <summary>
/// 拦截 GunScript.LoadMag — 限制自定义枪只接受对应弹匣ID。
/// 原版逻辑只检查 ammoType == gun.ammoType，导致 riflemagazine (30发) 可以装进 AXMC/DVL10。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.LoadMag))]
public static class GunLoadMagPatch
{
    /// <summary>枪ID → 允许的弹匣ID 列表（支持一把枪多个弹匣）；卸载补丁复用同一份，避免两处各自维护</summary>
    internal static readonly Dictionary<string, string[]> GunToMagMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCItemSystem.ItemKey, new[] { AXMCMagItemSystem.ItemKey } },
        { DVL10ItemSystem.ItemKey, new[] { DVL10MagItemSystem.ItemKey } },
        { AKMItemSystem.ItemKey, new[] { AKMMagItemSystem.ItemKey, X47MagItemSystem.ItemKey } },
        { DeagleItemSystem.ItemKey, new[] { DeagleMagItemSystem.ItemKey } },
        { Glock17ItemSystem.ItemKey, new[] { Glock17MagItemSystem.ItemKey, GlockBigStickMagItemSystem.ItemKey, GlockG50MagItemSystem.ItemKey } },
        { M4A1ItemSystem.ItemKey, new[] { M4A1MagItemSystem.ItemKey, M4A1Mag560ItemSystem.ItemKey } },
        { P90ItemSystem.ItemKey, new[] { P90MagItemSystem.ItemKey } },
        { UMP45ItemSystem.ItemKey, new[] { UMP45MagItemSystem.ItemKey } },
        { RPDItemSystem.ItemKey, new[] { RPDMagItemSystem.ItemKey } },
        { USPItemSystem.ItemKey, new[] { USPMagItemSystem.ItemKey } },
        { VSSItemSystem.ItemKey, new[] { VSSMagItemSystem.ItemKey } },
        { AA12ItemSystem.ItemKey, new[] { AA12MagItemSystem.ItemKey } },
        { SKSItemSystem.ItemKey, new[] { SksA5MagItemSystem.ItemKey } },
    };

    /// <summary>
    /// 取该枪的默认弹匣 ID（GunToMagMap 列表第一项）；未登记返回 null。
    /// 世界生成的枪只设 hasMag 时用它补 currentMagId，
    /// 否则 GunMagPatch.GetMagCapacity 返回 0 → HHS-1 查弹匣显示"空"、弹匣瞄准惩罚不生效。
    /// </summary>
    public static string? GetDefaultMagId(string gunId)
        => !string.IsNullOrEmpty(gunId)
           && GunToMagMap.TryGetValue(gunId, out var mags)
           && mags.Length > 0
            ? mags[0]
            : null;

    /// <summary>自定义枪ID → magin音效文件名的映射</summary>
    private static readonly Dictionary<string, (string fileName, string gunDir)> MagInSoundMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCItemSystem.ItemKey, ("axmc_magin", "ax") },
        { DVL10ItemSystem.ItemKey, ("dvl10_magin", "dvl10") },
        { AKMItemSystem.ItemKey, ("akm_magin", "akm") },
        { DeagleItemSystem.ItemKey, ("deagle_magin", "deagle") },
        { Glock17ItemSystem.ItemKey, ("glock_magin", "glock") },
        { M4A1ItemSystem.ItemKey, ("m4_magin", "m4") },
        { P90ItemSystem.ItemKey, ("p90_magin", "p90") },
        { UMP45ItemSystem.ItemKey, ("ump_magin", "ump45") },
        { RPDItemSystem.ItemKey, ("rpd_magin", "rpd") },
        { USPItemSystem.ItemKey, ("usp_magin", "usp") },
        { VSSItemSystem.ItemKey, ("vss_magin", "vss") },
        { AA12ItemSystem.ItemKey, ("aa12_magin", "aa12") },
        { SKSItemSystem.ItemKey, ("akm_magin", "akm") },   // SKS 装卸弹匣音效复用 AKM
    };

    [HarmonyPrefix]
    public static bool Prefix(GunScript __instance, AmmoScript ammo)
    {
        var item = __instance.GetComponent<Item>();
        if (item == null) return true; // 让原方法处理

        var gunId = item.id;

        // === 口径检查：单发子弹 (Round) ===
        // 阻止错误口径的子弹装入枪膛或直供弹仓
        // 例如：556round 不能装入 AXMC (.338 LM) 或 SKS (7.62x39)
        if (ammo.itemType == AmmoScript.AmmoItemType.Round)
        {
            var roundItem = ammo.GetComponent<Item>();
            var roundId = roundItem?.id ?? "";

            if (!CaliberRegistry.IsCaliberAllowed(gunId, roundId))
            {
                Plugin.Log.LogInfo($"[GunMagPatch] Blocked round '{roundId}' for gun '{gunId}' (caliber mismatch).");
                return false;
            }
        }

        // === 弹匣处理 (AXMC/DVL-10) ===
        if (GunToMagMap.ContainsKey(gunId))
        {

        // 如果弹匣物品是 Magazine 类型，检查是否匹配允许的弹匣ID列表
        if (ammo.itemType == AmmoScript.AmmoItemType.Magazine)
        {
            var ammoItem = ammo.GetComponent<Item>();
            var allowedMags = GunToMagMap[gunId];

            // 只允许列表内的弹匣装入
            if (ammoItem == null || Array.IndexOf(allowedMags, ammoItem.id) < 0)
            {
                Plugin.Log.LogInfo($"[GunMagPatch] Blocked wrong magazine '{ammoItem?.id ?? "null"}' for gun '{gunId}', allowed [{string.Join(",", allowedMags)}].");
                return false;
            }

            // SKS 特定守卫：SKS 仍装有 10 发弹仓改件时，禁止装入 SKS-A5 弹匣
            // （必须先卸下弹仓改件，枪才会变 Mag 模式，才能装弹匣）
            if (gunId == SKSItemSystem.ItemKey
                && SuppressorSystem.IsAttachmentInstalled(item, SksIntegralMagItemSystem.ItemKey))
            {
                Plugin.Log.LogInfo($"[GunMagPatch] Blocked loading mag into SKS: 10-round integral mag still installed.");
                return false;
            }

            // 对应弹匣可以装 — 执行自定义装弹匣逻辑（替代原方法）
            // GunToMagMap 中的枪必然是弹匣供弹，不额外检查 feedType
            // （AA-12 基于 shotgun prefab，原生 feedType=Direct，需跳过此检查）
            if (!__instance.hasMag)
            {
                if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost && !WeaponExecution.IsServer)
                {
                    WeaponMpSync.RequestLoadMagazine(item, ammoItem);
                    return false;
                }
                __instance.hasMag = true;
                __instance.magCapacity = ammo.maxRounds;
                __instance.roundsInMag = Mathf.Clamp(ammo.rounds, 0, ammo.maxRounds);

                // 记录当前弹匣ID（多弹匣：卸载时生成正确弹匣）
                var holder = __instance.GetComponent<GunAttachmentHolder>();
                if (holder == null)
                    holder = __instance.gameObject.AddComponent<GunAttachmentHolder>();
                holder.currentMagId = ammoItem.id;
                AimSystem.InvalidateAimTimeCache(__instance.GetComponent<Item>());
                SuppressorSystem.UpdateMagVisual(__instance.GetComponent<Item>());

                // SKS 装上弹匣：切换为 SKS-A5 弹匣贴图
                if (gunId == SKSItemSystem.ItemKey)
                    SKSItemSystem.UpdateSksVisual(item);

                // 播放自定义 magin 音效
                if (MagInSoundMap.TryGetValue(gunId, out var soundInfo))
                {
                    var clip = GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
                    if (clip != null)
                        Sound.Play(clip, __instance.transform.position, false);
                    else
                        Sound.Play("gunloadmag", __instance.transform.position);
                }
                else
                {
                    Sound.Play("gunloadmag", __instance.transform.position);
                }
                // 多人客户端：销毁弹匣前先清掉 KrokMP 的本地槽位快照。
                // 否则"弹匣从槽位移出/被销毁"会被 KrokMP 误判为"丢到地上"，
                // 服务器会把镜像弹匣丢在地上 → 枪里一梭子 + 地上多一个同样的弹匣。
                // （该函数内部自带 MP 判断：单机 / 主机调用是空操作）

                UnityEngine.Object.Destroy(ammo.gameObject);

                Plugin.Log.LogInfo($"[GunMagPatch] Loaded magazine '{ammoItem.id}' into gun '{gunId}', rounds={ammo.rounds}.");

                // 多人同步：currentMagId 是自定义字段，KrokMP 不会同步，必须显式上报/广播。
                if (WeaponExecution.IsMultiplayer)
                    WeaponMpSync.SyncMagState(item);
            }

            return false; // 跳过原方法
        }
        }

        // Round（口径已检查）或原版枪：放行原版逻辑
        return true;
    }

    /// <summary>
    /// 获取枪械的自定义装弹匣音效（供 HHS-1 检查弹匣等复用）。
    /// 无自定义音效返回 null（调用方回退原版 gunloadmag）。
    /// </summary>
    public static AudioClip? GetMagInSound(Item gunItem)
    {
        if (gunItem == null) return null;
        if (MagInSoundMap.TryGetValue(gunItem.id, out var soundInfo))
            return GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
        return null;
    }
}

/// <summary>
/// 拦截 GunScript.UnloadMag — 为自定义枪生成对应弹匣 + 播放自定义音效。
/// 原版逻辑硬编码 AmmoTypeToMagazine(Rifle) → "riflemagazine" (30发)。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.UnloadMag))]
public static class GunUnloadMagPatch
{
    /// <summary>
    /// 枪ID → 允许的弹匣ID 列表：直接复用 GunLoadMagPatch 的那一份，
    /// 避免两份完全相同的表各自维护（新增弹匣时曾漏改其中一份 → 格洛克加长弹匣口径映射缺失）。
    /// </summary>
    private static Dictionary<string, string[]> GunToMagMap => GunLoadMagPatch.GunToMagMap;

    /// <summary>自定义枪ID → magout音效文件名的映射</summary>
    private static readonly Dictionary<string, (string fileName, string gunDir)> MagOutSoundMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AXMCItemSystem.ItemKey, ("axmc_magout", "ax") },
        { DVL10ItemSystem.ItemKey, ("dvl10_magout", "dvl10") },
        { AKMItemSystem.ItemKey, ("akm_magout", "akm") },
        { DeagleItemSystem.ItemKey, ("deagle_magout", "deagle") },
        { Glock17ItemSystem.ItemKey, ("glock_magout", "glock") },
        { M4A1ItemSystem.ItemKey, ("m4_magout", "m4") },
        { P90ItemSystem.ItemKey, ("p90_magout", "p90") },
        { UMP45ItemSystem.ItemKey, ("ump_magout", "ump45") },
        { RPDItemSystem.ItemKey, ("rpd_magout", "rpd") },
        { USPItemSystem.ItemKey, ("usp_magout", "usp") },
        { VSSItemSystem.ItemKey, ("vss_magout", "vss") },
        { AA12ItemSystem.ItemKey, ("aa12_magout", "aa12") },
        { SKSItemSystem.ItemKey, ("akm_magout", "akm") },   // SKS 装卸弹匣音效复用 AKM
    };

    [HarmonyPrefix]
    public static bool Prefix(GunScript __instance)
    {
        if (!__instance.hasMag || __instance.feedType == GunScript.FeedType.Direct)
            return true; // 让原方法处理

        var item = __instance.GetComponent<Item>();
        if (item == null) return true;

        // 如果不是自定义枪，让原方法处理
        if (!GunToMagMap.ContainsKey(item.id))
            return true;

        if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost && !WeaponExecution.IsServer)
        {
            if (!WeaponMpSync.RequestEjectMagazine(item))
                Plugin.Log.LogWarning($"[GunMagPatch] Failed to request magazine eject for '{item.id}'.");
            return false;
        }

        // 播放自定义 magout 音效
        if (MagOutSoundMap.TryGetValue(item.id, out var soundInfo))
        {
            var clip = GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
            if (clip != null)
                Sound.Play(clip, __instance.transform.position, true);
            else
                Sound.Play("gununloadmag", __instance.transform.position);
        }
        else
        {
            Sound.Play("gununloadmag", __instance.transform.position);
        }

        __instance.hasMag = false;

        // 生成当前装的弹匣（多弹匣：读 holder.currentMagId，无则用默认）
        var holder = __instance.GetComponent<GunAttachmentHolder>();
        var magId = (holder != null && !string.IsNullOrEmpty(holder.currentMagId))
            ? holder.currentMagId
            : GunToMagMap[item.id][0];
        if (holder != null)
        {
            holder.currentMagId = "";
        }

        AimSystem.InvalidateAimTimeCache(__instance.GetComponent<Item>());
        // 客机本地生成弹匣没有 SyncInfo，会掉地变成错误物品；交给主机权威生成。
        if (WeaponExecution.IsMultiplayer && !WeaponExecution.IsHost && !WeaponExecution.IsServer)
        {
            Plugin.Log.LogInfo($"[GunMagPatch] Client skipped local magazine spawn for '{magId}' (server-authoritative).");
        }
        else
        {
            SpawnCustomMagazine(__instance, magId, __instance.roundsInMag);
        }
        SuppressorSystem.UpdateMagVisual(__instance.GetComponent<Item>());

        // SKS 卸下弹匣：切换为无弹匣贴图（sks_magout.png）
        if (item.id == SKSItemSystem.ItemKey)
            SKSItemSystem.UpdateSksVisual(item);

        var ejectedRounds = __instance.roundsInMag;
        __instance.roundsInMag = 0;

        Plugin.Log.LogInfo($"[GunMagPatch] Unloaded custom magazine '{magId}' from gun '{item.id}', rounds={ejectedRounds}.");

        // 多人同步：清空 currentMagId / hasMag / roundsInMag。
        if (WeaponExecution.IsMultiplayer)
            WeaponMpSync.SyncMagState(item);

        return false; // 跳过原方法
    }

    /// <summary>
    /// 生成自定义弹匣物品到枪附近，自动拾取。
    /// </summary>
    internal static void SpawnCustomMagazine(GunScript gun, string magId, int rounds)
    {
        try
        {
            var body = gun.body;
            if (body == null && !WeaponExecution.IsMultiplayer)
            {
                Plugin.Log.LogWarning($"[GunMagPatch] No body found for magazine spawn.");
                return;
            }

            if (WeaponExecution.IsMultiplayer)
            {
                if (!WeaponExecution.IsHost && !WeaponExecution.IsServer) return;
                var networkGo = Utils.Create(magId, gun.transform.position, 0f);
                var networkAmmo = networkGo != null ? networkGo.GetComponent<AmmoScript>() : null;
                if (networkAmmo != null) networkAmmo.rounds = Mathf.Clamp(rounds, 0, networkAmmo.maxRounds);
                if (networkGo != null) networkGo.AddComponent<FreshItemDrop>();
                return;
            }

            // 基于原版 riflemagazine prefab 创建弹匣实例
            // （缺失时按回退链换用 smallmagazine；两者都缺才放弃，避免弹匣静默消失）
            var prefab = VanillaPrefabFallback.Load("riflemagazine", out var usedMagPrefabId);
            if (prefab == null)
            {
                Plugin.Log.LogWarning($"[GunMagPatch] riflemagazine prefab not found, cannot spawn '{magId}'.");
                return;
            }

            var go = UnityEngine.Object.Instantiate(prefab);
            var newItem = go.GetComponent<Item>();
            if (newItem == null)
            {
                UnityEngine.Object.Destroy(go);
                return;
            }

            // 配置自定义弹匣
            var request = new MedicalGrantRequest(magId, magId, 1, "MagUnload", usedMagPrefabId);
            if (magId == AXMCMagItemSystem.ItemKey)
                AXMCMagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == DVL10MagItemSystem.ItemKey)
                DVL10MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == AKMMagItemSystem.ItemKey)
                AKMMagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == X47MagItemSystem.ItemKey)
                X47MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == DeagleMagItemSystem.ItemKey)
                DeagleMagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == Glock17MagItemSystem.ItemKey)
                Glock17MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == GlockBigStickMagItemSystem.ItemKey)
                GlockBigStickMagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == GlockG50MagItemSystem.ItemKey)
                GlockG50MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == M4A1MagItemSystem.ItemKey)
                M4A1MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == M4A1Mag560ItemSystem.ItemKey)
                M4A1Mag560ItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == P90MagItemSystem.ItemKey)
                P90MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == UMP45MagItemSystem.ItemKey)
                UMP45MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == RPDMagItemSystem.ItemKey)
                RPDMagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == USPMagItemSystem.ItemKey)
                USPMagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == VSSMagItemSystem.ItemKey)
                VSSMagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == AA12MagItemSystem.ItemKey)
                AA12MagItemSystem.ConfigureSpawnedItem(newItem, request);
            else if (magId == SksA5MagItemSystem.ItemKey)
                SksA5MagItemSystem.ConfigureSpawnedItem(newItem, request);

            // 修正弹匣中的子弹数量为退弹时的数量
            var ammo = newItem.GetComponent<AmmoScript>();
            if (ammo != null)
                ammo.rounds = rounds;

            // 放到枪附近
            go.transform.position = gun.transform.position;

            // KrokMP 主机权威架构下 AutoPickUpItem 会将弹匣送入主机背包。
            // 改为世界掉落，让 KrokMP 正常同步，玩家手动拾取。
            if (WeaponExecution.IsMultiplayer)
            {
                go.AddComponent<FreshItemDrop>();
                Plugin.Log.LogInfo($"[GunMagPatch] Spawned custom mag '{magId}' as world drop (KrokMP, rounds={rounds}).");
            }
            else
            {
                go.AddComponent<FreshItemDrop>();
                body.AutoPickUpItem(newItem);
                Plugin.Log.LogInfo($"[GunMagPatch] Spawned custom mag '{magId}' via AutoPickUpItem (rounds={rounds}).");
            }

            Plugin.Log.LogInfo($"[GunMagPatch] Spawned custom magazine '{magId}' with {rounds} rounds.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[GunMagPatch] Failed to spawn custom magazine '{magId}': {ex}");
        }
    }

    /// <summary>
    /// 获取枪械的自定义卸弹匣音效（供 HHS-1 检查弹匣等复用）。
    /// 无自定义音效返回 null（调用方回退原版 gununloadmag）。
    /// </summary>
    public static AudioClip? GetMagOutSound(Item gunItem)
    {
        if (gunItem == null) return null;
        if (MagOutSoundMap.TryGetValue(gunItem.id, out var soundInfo))
            return GunMagSoundHelper.TryLoadSound(soundInfo.fileName, soundInfo.gunDir);
        return null;
    }

    /// <summary>
    /// 获取枪械当前弹匣的容量。
    /// 通过 holder.currentMagId 对应的弹匣物品系统 MaxRounds 读取。
    /// 无弹匣返回 0。
    /// </summary>
    public static int GetMagCapacity(Item gunItem)
    {
        if (gunItem == null) return 0;

        // Direct 模式（弹仓供弹，如 SKS 10发弹仓）：返回枪械弹仓容量
        var gunScript = gunItem.GetComponent<GunScript>();
        if (gunScript != null && gunScript.feedType == GunScript.FeedType.Direct)
            return Mathf.Max(0, gunScript.magCapacity);

        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        if (holder == null || string.IsNullOrEmpty(holder.currentMagId)) return 0;

        var magId = holder.currentMagId;
        if (magId == AXMCMagItemSystem.ItemKey) return AXMCMagItemSystem.MaxRounds;
        if (magId == DVL10MagItemSystem.ItemKey) return DVL10MagItemSystem.MaxRounds;
        if (magId == AKMMagItemSystem.ItemKey) return AKMMagItemSystem.MaxRounds;
        if (magId == X47MagItemSystem.ItemKey) return X47MagItemSystem.MaxRounds;
        if (magId == DeagleMagItemSystem.ItemKey) return DeagleMagItemSystem.MaxRounds;
        if (magId == Glock17MagItemSystem.ItemKey) return Glock17MagItemSystem.MaxRounds;
        if (magId == GlockBigStickMagItemSystem.ItemKey) return GlockBigStickMagItemSystem.MaxRounds;
        if (magId == GlockG50MagItemSystem.ItemKey) return GlockG50MagItemSystem.MaxRounds;
        if (magId == M4A1MagItemSystem.ItemKey) return M4A1MagItemSystem.MaxRounds;
        if (magId == M4A1Mag560ItemSystem.ItemKey) return M4A1Mag560ItemSystem.MaxRounds;
        if (magId == P90MagItemSystem.ItemKey) return P90MagItemSystem.MaxRounds;
        if (magId == UMP45MagItemSystem.ItemKey) return UMP45MagItemSystem.MaxRounds;
        if (magId == RPDMagItemSystem.ItemKey) return RPDMagItemSystem.MaxRounds;
        if (magId == USPMagItemSystem.ItemKey) return USPMagItemSystem.MaxRounds;
        if (magId == VSSMagItemSystem.ItemKey) return VSSMagItemSystem.MaxRounds;
        if (magId == AA12MagItemSystem.ItemKey) return AA12MagItemSystem.MaxRounds;
        if (magId == SksA5MagItemSystem.ItemKey) return SksA5MagItemSystem.MaxRounds;
        return 0;
    }

}

/// <summary>
/// 弹匣悬停描述补丁。
/// </summary>











/// <summary>
/// 弹匣音效加载辅助类。
/// </summary>
public static class GunMagSoundHelper
{
    private static readonly Dictionary<string, AudioClip> _cachedSounds = new();

    public static AudioClip? TryLoadSound(string fileName, string gunDir)
    {
        var key = $"{gunDir}/{fileName}";
        if (_cachedSounds.TryGetValue(key, out var cached))
            return cached;

        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", gunDir, $"{fileName}.wav");
            if (File.Exists(soundPath))
            {
                var clip = LoadWavSync(soundPath);
                if (clip != null)
                {
                    _cachedSounds[key] = clip;
                    return clip;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[GunMagSound] Failed to load sound '{fileName}': {ex.Message}");
        }

        return null;
    }

    private static AudioClip? LoadWavSync(string path)
    {
        return AudioClipCache.Get(path);
    }
}
