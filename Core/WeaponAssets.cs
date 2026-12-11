// 移植自 CUTarkovMedicalMod/Core/MedicalAssets.cs（医疗 mod v0.5.0）。
// 改写：类名 WeaponAssets；Initialize(BaseUnityPlugin) 内部保存插件实例，不引用 Plugin.cs；
// 图标 PPU 调 WeaponIconSizing.ResolvePpu；AssetLoader cache id 前缀改 WeaponIds.AssetCacheKeyPrefix；
// 日志改用 WeaponLog；保留 GetIcon/GetAudio。
using System;
using System.IO;
using BepInEx;
using CUCoreLib.Helpers;
using CUTarkovWeaponMod.Core.Defs;
using UnityEngine;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// 图标/音频统一走 CUCoreLib AssetLoader（带缓存、插件目录相对路径、PPU 参数），
/// 取代各 ItemSystem 各自的 File.ReadAllBytes → Texture2D → Sprite.Create 与自研预加载。
/// </summary>
public static class WeaponAssets
{
    private static BaseUnityPlugin _plugin = null!;

    public static void Initialize(BaseUnityPlugin plugin) => _plugin = plugin;

    public static Sprite? GetIcon(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var id = WeaponIds.AssetCacheKeyPrefix + "icon." + fileName;
        var cached = AssetLoader.GetCachedSprite(id);
        if (cached != null) return cached;
        try
        {
            // 图标 PNG 像素尺寸并不统一。统一用 8 PPU 会让大图图标变 4~8 倍大，
            // 这里按像素尺寸反算 PPU，把所有图标统一到约 2 个世界单位（16px / 8 PPU）。
            var ppu = ResolveIconPpu(fileName);
            var sprite = AssetLoader.LoadSpriteFromPluginFolder(
                _plugin, "Framework/Assets/" + fileName, ppu);
            if (sprite != null) AssetLoader.CacheSprite(id, sprite);
            else WeaponLog.Warn($"[WeaponAssets] failed to load icon '{fileName}'.");
            return sprite;
        }
        catch (System.Exception ex)
        {
            WeaponLog.Warn($"[WeaponAssets] icon '{fileName}' threw: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 已迁移物品的【世界图标】PPU：优先各 Def 上的显式值（v2.1.0 逐物品手写的
    /// Sprite.Create PPU），缺省返回 null 表示沿用归一化 PPU（<see cref="GetIcon"/>）。
    /// 只决定掉在世界里 / 生成时贴到 SpriteRenderer 上的那张贴图；
    /// 穿戴图由 WornSprite 与 MultiWornSprites 各自的 PPU 决定，不受本函数影响。
    /// </summary>
    public static float? ResolveWorldPpu(WeaponItemDefs.Entry entry)
    {
        if (entry == null) return null;
        if (entry.WearableDef is { } wearable) return wearable.IconPpu;
        if (entry.ArmorPlate != null) return ArmorPlateDef.IconPpu;
        if (entry.Backpack is { } pack) return pack.IconPpu;
        if (entry.Keycard is { } card) return card.IconPpu;
        if (entry.Food is { } food) return food.IconPpu;
        if (entry.AmmoBox is { } box) return box.IconPpu;
        return null;
    }

    /// <summary>
    /// 已迁移物品的世界图标：显式 PPU 优先，缺省走归一化。
    /// 缓存变体用 "world"，与穿戴图（"worn"）、近战与配件（"icon"）分开，
    /// 同一张 PNG 的不同 PPU 不会互相覆盖（背包世界图 6 / 穿戴图 7 就是靠这个分开）。
    /// </summary>
    public static Sprite? GetWorldIcon(WeaponItemDefs.Entry entry)
    {
        if (entry == null) return null;
        var ppu = ResolveWorldPpu(entry);
        return ppu is { } p ? GetIconAtPpu(entry.IconFile, "world", p) : GetIcon(entry.IconFile);
    }

    /// <summary>
    /// 按显式 PPU 加载图标（背包穿戴图沿用旧 RegisterWithCUCoreLib 的 7 PPU，
    /// 与归一化的背包/世界图标分开缓存，避免身上背包被放大近 2 倍）。
    /// </summary>
    public static Sprite? GetIconAtPpu(string fileName, string variant, float ppu)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var id = WeaponIds.AssetCacheKeyPrefix + "icon." + variant + "." + fileName;
        var cached = AssetLoader.GetCachedSprite(id);
        if (cached != null) return cached;
        try
        {
            var sprite = AssetLoader.LoadSpriteFromPluginFolder(
                _plugin, "Framework/Assets/" + fileName, ppu);
            if (sprite != null) AssetLoader.CacheSprite(id, sprite);
            else WeaponLog.Warn($"[WeaponAssets] failed to load icon '{fileName}' ({variant}).");
            return sprite;
        }
        catch (System.Exception ex)
        {
            WeaponLog.Warn($"[WeaponAssets] icon '{fileName}' ({variant}) threw: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 按显式 PPU 与 pivot 加载（格洛克弹鼓的枪身贴图：pivot 0.75、PPU 27，
    /// 与归一化世界图标不同，必须保留旧参数）。
    /// </summary>
    public static Sprite? GetIconAtPpuAndPivot(string fileName, string variant, float ppu, Vector2 pivot)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var id = WeaponIds.AssetCacheKeyPrefix + "icon." + variant + "." + fileName;
        var cached = AssetLoader.GetCachedSprite(id);
        if (cached != null) return cached;
        try
        {
            // AssetLoader 只有 LoadSpriteFromBytes 支持自定义 pivot，插件目录路径需自行解析。
            var dir = System.IO.Path.GetDirectoryName(typeof(WeaponAssets).Assembly.Location) ?? "";
            var path = System.IO.Path.Combine(dir, "Framework", "Assets", fileName);
            if (!System.IO.File.Exists(path))
            {
                WeaponLog.Warn($"[WeaponAssets] icon '{fileName}' ({variant}) not found.");
                return null;
            }

            var sprite = AssetLoader.LoadSpriteFromBytes(System.IO.File.ReadAllBytes(path), ppu, pivot);
            if (sprite != null) AssetLoader.CacheSprite(id, sprite);
            return sprite;
        }
        catch (System.Exception ex)
        {
            WeaponLog.Warn($"[WeaponAssets] icon '{fileName}' ({variant}) threw: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 多部位防护的 1x1 全透明占位图：让 CUCoreLib 的 MultiWornSprites 覆盖到该肢体
    /// （减伤生效）但不显示贴图。旧实现里 7 个护甲各自 new 一张，内容完全相同，合并为一个。
    /// </summary>
    public static Sprite TransparentLimbPlaceholder
    {
        get
        {
            if (_transparentLimb != null) return _transparentLimb;
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, new Color(0, 0, 0, 0));
            tex.Apply();
            tex.filterMode = FilterMode.Point;
            _transparentLimb = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            _transparentLimb.name = "wearable-limb-empty";
            return _transparentLimb;
        }
    }

    private static Sprite? _transparentLimb;

    /// <summary>按 PNG 宽高反算 PPU，使不同像素尺寸的图标在世界里大小一致。</summary>
    private static float ResolveIconPpu(string fileName)
    {
        try
        {
            var dir = Path.GetDirectoryName(typeof(WeaponAssets).Assembly.Location) ?? "";
            var path = Path.Combine(dir, "Framework", "Assets", fileName);
            if (!File.Exists(path)) return WeaponIconSizing.WorldPpu;

            var header = new byte[24];
            using (var fs = File.OpenRead(path))
                if (fs.Read(header, 0, header.Length) < header.Length)
                    return WeaponIconSizing.WorldPpu;

            return WeaponIconSizing.ResolvePpu(header);
        }
        catch (System.Exception ex)
        {
            WeaponLog.Warn($"[WeaponAssets] PPU probe for '{fileName}' failed: {ex.Message}");
            return WeaponIconSizing.WorldPpu;
        }
    }

    public static AudioClip? GetAudio(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        var id = WeaponIds.AssetCacheKeyPrefix + "audio." + fileName;
        var cached = AssetLoader.GetCachedAudioClip(id);
        if (cached != null) return cached;
        try
        {
            // 与旧 TryLoadSound 一致：文件不存在是设计好的回退（如 UMP45 的 ump_fire.wav
            // 从来就不存在，回退到 prefab 的原版开火音效），静默返回 null，不刷警告。
            var dir = Path.GetDirectoryName(typeof(WeaponAssets).Assembly.Location) ?? "";
            if (!File.Exists(Path.Combine(dir, "Framework", "Assets", fileName))) return null;

            var clip = AssetLoader.LoadAudioFromPluginFolder(
                _plugin, "Framework/Assets/" + fileName);
            if (clip != null) AssetLoader.CacheAudioClip(id, clip);
            else WeaponLog.Warn($"[WeaponAssets] failed to load audio '{fileName}'.");
            return clip;
        }
        catch (System.Exception ex)
        {
            WeaponLog.Warn($"[WeaponAssets] audio '{fileName}' threw: {ex.Message}");
            return null;
        }
    }
}
