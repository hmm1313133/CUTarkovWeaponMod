using System;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;

using CUTarkovMedicalMod.Framework;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// GLOCK 17 9x19 手枪。
/// 基于原版 pistol 预制体克隆，修改 GunScript 字段实现自定义数值。
/// 半自动射击模式，17发弹匣供弹。
/// </summary>
public static class Glock17ItemSystem
{
    public const string ItemKey = "glock17";
    public const string BaseGameItemId = "pistol";

    public static string DisplayName => I18n.Tr("glock17.name");
    public static string Description => I18n.Tr("glock17.desc");

    // === GunScript 数值 ===
    private const int MagCapacity = 17;
    private const float KnockBack = 5f;
    private const float AnimalDamage = 32f;
    private const float StructureDamage = 20f;
    private const float Loudness = 2f;
    private const int ShotsPerFire = 1;
    private const float VerticalSpread = 0.15f;
    private const float ConditionLossPerShot = 0.7f;
    private const float DesiredGasTime = 0.1f;
    // FiringMode: pistol base is already SemiAuto(1), inherit from base

    private static Sprite? _cachedIcon;
    private static Sprite? _cachedNoMagIcon;
    private static AudioClip? _cachedFireSound;
    // 开/闭栓音效缓存：原先每次生成枪械都重新下载+解码 WAV（阻塞式 WebRequest），既卡顿又泄漏 AudioClip
    private static AudioClip? _cachedRackOpenSound;
    private static AudioClip? _cachedRackCloseSound;

    public static bool IsGlock17Request(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsGlock17Request(request)) return;

        EnsureRegisteredInItemTable();

        item.id = ItemKey;
        item.SetCondition(1f);

        var gun = item.GetComponent<GunScript>();
        if (gun != null)
        {
            gun.magCapacity = MagCapacity;
            gun.roundsInMag = 0;
            gun.knockBack = KnockBack;
            gun.animalDamage = AnimalDamage;
            gun.structureDamage = StructureDamage;
            gun.loudness = Loudness;
            gun.shotsPerFire = ShotsPerFire;
            gun.verticalSpread = VerticalSpread;
            gun.conditionLossPerShot = ConditionLossPerShot;
            gun.desiredGasTime = DesiredGasTime;

            var fireSound = TryLoadFireSound();
            if (fireSound != null)
                gun.fireSound = fireSound;

            var rackSound = _cachedRackOpenSound ??= TryLoadSound("glock_open", "glock");
            if (rackSound != null)
                gun.customRack = rackSound;
            var unrackSound = _cachedRackCloseSound ??= TryLoadSound("glock_close", "glock");
            if (unrackSound != null)
                gun.customUnrack = unrackSound;

            var icon = TryLoadIcon();
            var noMagIcon = TryLoadNoMagIcon();
            if (icon != null)
            {
                gun.normalSprite = icon;
                gun.rackedSprite = icon;
                gun.normalSpriteNoMag = noMagIcon ?? icon;
                gun.rackedSpriteNoMag = noMagIcon ?? icon;

                var sr = item.GetComponent<SpriteRenderer>();
                if (sr != null)
                    sr.sprite = icon;
            }

            Plugin.Log.LogInfo($"[Glock17] Configured GunScript: mag={MagCapacity}, dmg={AnimalDamage}, spread={VerticalSpread}, mode=SemiAuto");
        }

        ResizeColliderToSprite(item);

        // 移除 pistol prefab 继承的激光子物体（游戏原生手枪自带红色激光）
        GunPrefabCleanup.RemoveInheritedLaser(item);

        var marker = item.gameObject.GetComponent<Glock17ItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<Glock17ItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[Glock17] Configured spawned item '{ItemKey}' (condition={item.condition}).");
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
                Plugin.Log.LogInfo($"[Glock17] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[Glock17] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[Glock17] Failed to register '{ItemKey}': {ex}");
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
            usableWithLMB = true,
            autoAttack = true,
            rotSpeed = source.rotSpeed,
            useAction = source.useAction,
            useLimbAction = null,
            destroyAtZeroCondition = false,
            weight = 0.78f,
            scaleWeightWithCondition = false,
            combineable = source.combineable,
            value = 13,
            tags = "cangetwet,gun",
            rec = new Recognition(7),
        };
        clone.SetTags();
        return clone;
    }

    private static ItemInfo CreateFallbackItemInfo()
    {
        var info = new ItemInfo
        {
            fullName = DisplayName,
            description = Description,
            category = "utility",
            slotRotation = -90f,
            usable = true,
            usableOnLimb = false,
            usableWithLMB = true,
            autoAttack = true,
            destroyAtZeroCondition = false,
            combineable = true,
            weight = 0.78f,
            scaleWeightWithCondition = false,
            value = 13,
            tags = "cangetwet,gun",
            rec = new Recognition(7),
        };
        info.SetTags();
        return info;
    }

    private static Sprite? TryLoadIcon()
    {
        if (_cachedIcon != null) return _cachedIcon;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "glock", "glock.png");
            if (File.Exists(iconPath))
            {
                var bytes = File.ReadAllBytes(iconPath);
                var texture = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                _cachedIcon = Sprite.Create(texture,
                    new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.75f, 0.75f), 27f);
                _cachedIcon.name = "glock17-icon";
            }
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Glock17] Failed to load icon: {ex.Message}"); }
        return _cachedIcon;
    }

    private static Sprite? TryLoadNoMagIcon()
    {
        if (_cachedNoMagIcon != null) return _cachedNoMagIcon;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "glock", "glock_magout.png");
            if (File.Exists(iconPath))
            {
                var bytes = File.ReadAllBytes(iconPath);
                var texture = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                _cachedNoMagIcon = Sprite.Create(texture,
                    new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.75f, 0.75f), 27f);
                _cachedNoMagIcon.name = "glock17-nomag-icon";
            }
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Glock17] Failed to load no-mag icon: {ex.Message}"); }
        return _cachedNoMagIcon;
    }

    /// <summary>公开：加载格洛克基础贴图（有弹匣态）。</summary>
    public static Sprite? TryLoadIconPublic() => TryLoadIcon();

    /// <summary>公开：加载格洛克无弹匣贴图。</summary>
    public static Sprite? TryLoadNoMagIconPublic() => TryLoadNoMagIcon();

    private static AudioClip? TryLoadFireSound()
    {
        if (_cachedFireSound != null) return _cachedFireSound;
        _cachedFireSound = TryLoadSound("glock_fire", "glock");
        if (_cachedFireSound != null)
            Plugin.Log.LogInfo("[Glock17] Loaded fire sound 'glock_fire.wav'");
        return _cachedFireSound;
    }

    private static AudioClip? TryLoadSound(string fileName, string gunDir)
    {
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", gunDir, $"{fileName}.wav");
            if (File.Exists(soundPath))
                return LoadWavSync(soundPath);
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Glock17] Failed to load sound '{fileName}': {ex.Message}"); }
        return null;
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

    private static AudioClip? LoadWavSync(string path)
    {
        try
        {
            using var uwr = UnityWebRequestMultimedia.GetAudioClip("file:///" + path, AudioType.WAV);
            uwr.SendWebRequest();
            while (!uwr.isDone) { }
            if (uwr.result == UnityWebRequest.Result.Success)
                return DownloadHandlerAudioClip.GetContent(uwr);
        }
        catch { }
        return null;
    }
}

public sealed class Glock17ItemMarker : MonoBehaviour
{
    public string displayName = Glock17ItemSystem.DisplayName;
    public string description = Glock17ItemSystem.Description;
}

