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
/// 柯尔特 M4A1 5.56x45 卡宾枪。
/// 基于原版 rifle 预制体克隆，修改 GunScript 字段实现自定义数值。
/// 全自动射击模式，30发弹匣供弹。
/// </summary>
public static class M4A1ItemSystem
{
    public const string ItemKey = "m4a1";
    public const string BaseGameItemId = "rifle";

    public static string DisplayName => I18n.Tr("m4a1.name");
    public static string Description => I18n.Tr("m4a1.desc");

    // === GunScript 数值 ===
    private const int MagCapacity = 30;
    private const float KnockBack = 3.7f;
    private const float AnimalDamage = 90f;
    private const float StructureDamage = 70f;
    private const float Loudness = 2.7f;
    private const int ShotsPerFire = 1;
    private const float VerticalSpread = 0.08f;
    private const float ConditionLossPerShot = 0.32f;
    private const float DesiredGasTime = 0.09f;
    // FiringMode: Auto = 2
    private const int FiringModeOverride = 2;

    private static Sprite? _cachedIcon;
    private static Sprite? _cachedNoMagIcon;
    private static AudioClip? _cachedFireSound;
    // 开/闭栓音效缓存：原先每次生成枪械都重新下载+解码 WAV（阻塞式 WebRequest），既卡顿又泄漏 AudioClip
    private static AudioClip? _cachedRackOpenSound;
    private static AudioClip? _cachedRackCloseSound;

    public static bool IsM4A1Request(MedicalGrantRequest request)
        => request.ItemKey.Equals(ItemKey, StringComparison.OrdinalIgnoreCase);

    public static void ConfigureSpawnedItem(Item item, MedicalGrantRequest request)
    {
        if (!IsM4A1Request(request)) return;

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
            gun.firingMode = (GunScript.FiringMode)FiringModeOverride;

            var fireSound = TryLoadFireSound();
            if (fireSound != null)
                gun.fireSound = fireSound;

            var rackSound = _cachedRackOpenSound ??= TryLoadSound("m4_open", "m4");
            if (rackSound != null)
                gun.customRack = rackSound;
            var unrackSound = _cachedRackCloseSound ??= TryLoadSound("m4_close", "m4");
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

            // 调整枪管和火光位置：向外偏移2.5单位
            if (gun.barrel != null)
                gun.barrel.localPosition += new Vector3(1.5f, 0f, 0f);
            if (gun.muzzleParticle != null)
                gun.muzzleParticle.transform.localPosition += new Vector3(2f, 0f, 0f);

            Plugin.Log.LogInfo($"[M4A1] Configured GunScript: mag={MagCapacity}, dmg={AnimalDamage}, spread={VerticalSpread}, mode=Auto");
        }

        ResizeColliderToSprite(item);

        var marker = item.gameObject.GetComponent<M4A1ItemMarker>();
        if (marker == null)
            marker = item.gameObject.AddComponent<M4A1ItemMarker>();
        marker.displayName = DisplayName;
        marker.description = Description;

        Plugin.Log.LogInfo($"[M4A1] Configured spawned item '{ItemKey}' (condition={item.condition}).");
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
                Plugin.Log.LogInfo($"[M4A1] Registered '{ItemKey}' (cloned from '{BaseGameItemId}').");
                return true;
            }

            Item.GlobalItems[ItemKey] = CreateFallbackItemInfo();
            Plugin.Log.LogInfo($"[M4A1] Registered '{ItemKey}' (fallback).");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[M4A1] Failed to register '{ItemKey}': {ex}");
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
            weight = 2.04f,
            scaleWeightWithCondition = false,
            combineable = source.combineable,
            value = 44,
            tags = "cangetwet,gun",
            rec = new Recognition(9),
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
            weight = 2.04f,
            scaleWeightWithCondition = false,
            value = 44,
            tags = "cangetwet,gun",
            rec = new Recognition(9),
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
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "m4", "m4a1.png");
            if (File.Exists(iconPath))
            {
                var bytes = File.ReadAllBytes(iconPath);
                var texture = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                _cachedIcon = Sprite.Create(texture,
                    new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.30f, 0.5f), 15.5f);
                _cachedIcon.name = "m4a1-icon";
            }
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[M4A1] Failed to load icon: {ex.Message}"); }
        return _cachedIcon;
    }

    private static Sprite? TryLoadNoMagIcon()
    {
        if (_cachedNoMagIcon != null) return _cachedNoMagIcon;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "m4", "m4a1_magout.png");
            if (File.Exists(iconPath))
            {
                var bytes = File.ReadAllBytes(iconPath);
                var texture = new Texture2D(2, 2);
                if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                _cachedNoMagIcon = Sprite.Create(texture,
                    new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.30f, 0.5f), 15.5f);
                _cachedNoMagIcon.name = "m4a1-nomag-icon";
            }
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[M4A1] Failed to load no-mag icon: {ex.Message}"); }
        return _cachedNoMagIcon;
    }

    // ===== 弹鼓 Icon（带 MAG5-60 弹鼓的完整枪械贴图）=====

    private static Sprite? _cachedDrumIcon;

    /// <summary>公开：M4A1 标准含弹匣贴图。</summary>
    public static Sprite? TryLoadIconPublic() => TryLoadIcon();

    /// <summary>公开：M4A1 无弹匣贴图。</summary>
    public static Sprite? TryLoadNoMagIconPublic() => TryLoadNoMagIcon();

    /// <summary>公开：带 MAG5-60 弹鼓的 M4A1 完整贴图。</summary>
    public static Sprite? TryLoadDrumIconPublic() => TryLoadDrumIcon();

    private static Sprite? TryLoadDrumIcon()
    {
        if (_cachedDrumIcon != null) return _cachedDrumIcon;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "m4", "m4a1_mag560.png");
            if (!File.Exists(iconPath)) return null;

            var bytes = File.ReadAllBytes(iconPath);
            var texture = new Texture2D(2, 2);
            if (!ImageConversion.LoadImage(texture, bytes, false)) return null;
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;

            _cachedDrumIcon = Sprite.Create(texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.30f, 0.5f), 15.5f);
            _cachedDrumIcon.name = "m4a1-mag560-icon";
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[M4A1] Failed to load drum icon: {ex.Message}"); }
        return _cachedDrumIcon;
    }

    /// <summary>
    /// 根据当前弹匣更新 M4A1 枪身贴图：装 MAG5-60 弹鼓时使用带弹鼓的完整贴图，
    /// 否则使用标准含弹匣贴图。无弹匣态贴图保持不变。
    /// </summary>
    public static void UpdateDrumVisual(Item gunItem)
    {
        if (gunItem == null) return;
        var gun = gunItem.GetComponent<GunScript>();
        if (gun == null) return;

        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        bool isDrum = holder != null
            && holder.currentMagId.Equals(M4A1Mag560ItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase);

        Sprite? withMag = isDrum
            ? (TryLoadDrumIconPublic() ?? TryLoadIcon())
            : TryLoadIcon();
        if (withMag == null) return;

        gun.normalSprite = withMag;
        gun.rackedSprite = withMag;

        var sr = gunItem.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            sr.sprite = !gun.racked
                ? (gun.hasMag ? gun.normalSprite : gun.normalSpriteNoMag)
                : (gun.hasMag ? gun.rackedSprite : gun.rackedSpriteNoMag);
        }
    }

    private static AudioClip? TryLoadFireSound()
    {
        if (_cachedFireSound != null) return _cachedFireSound;
        _cachedFireSound = TryLoadSound("m4_fire", "m4");
        if (_cachedFireSound != null)
            Plugin.Log.LogInfo("[M4A1] Loaded fire sound 'm4_fire.wav'");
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
        catch (Exception ex) { Plugin.Log.LogWarning($"[M4A1] Failed to load sound '{fileName}': {ex.Message}"); }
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

public sealed class M4A1ItemMarker : MonoBehaviour
{
    public string displayName = M4A1ItemSystem.DisplayName;
    public string description = M4A1ItemSystem.Description;
}

