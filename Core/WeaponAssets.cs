// 移植自 CUTarkovMedicalMod/Core/MedicalAssets.cs（医疗 mod v0.5.0）。
// 改写：类名 WeaponAssets；Initialize(BaseUnityPlugin) 内部保存插件实例，不引用 Plugin.cs；
// 图标 PPU 调 WeaponIconSizing.ResolvePpu；AssetLoader cache id 前缀改 WeaponIds.AssetCacheKeyPrefix；
// 日志改用 WeaponLog；保留 GetIcon/GetAudio。
using System;
using System.IO;
using BepInEx;
using CUCoreLib.Helpers;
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
