using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>配件贴图的统一读取；定义层不引用 Unity。</summary>
public static class AttachmentVisuals
{
    public static AudioClip? Sound(string relativePath)
    {
        var dir = Path.GetDirectoryName(typeof(AttachmentVisuals).Assembly.Location) ?? Paths.PluginPath;
        return Framework.AudioClipCache.Get(Path.Combine(dir, "Framework", "Assets",
            relativePath.Replace('/', Path.DirectorySeparatorChar)));
    }

    public static Sprite? DvlSilencedGun(bool noMagazine) =>
        Core.WeaponAssets.GetIconAtPpuAndPivot(noMagazine ? "guns/dvl10/dvl10silenced_magout.png" : "guns/dvl10/dvl10silenced.png",
            "gun", 13.2f, new Vector2(0.30f, 0.5f));

    /// <summary>
    /// 配件图层贴图。按 itemId 缓存：合成器每次重建都会调用，旧实现每次都重新读 PNG 并新建
    /// Texture2D 且从不销毁（每次装卸泄漏 N 张贴图）。配件总数有限（89），缓存后不再增长。
    /// </summary>
    private static readonly Dictionary<string, Texture2D> TextureCache = new();

    public static Texture2D? Texture(string itemId)
    {
        if (TextureCache.TryGetValue(itemId, out var cached)) return cached;
        if (!Core.Defs.AttachmentDefs.TryGet(itemId, out var def)) return null;
        try
        {
            var dir = Path.GetDirectoryName(typeof(AttachmentVisuals).Assembly.Location) ?? Paths.PluginPath;
            var path = Path.Combine(dir, "Framework", "Assets", def.IconFile.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2);
            if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path), false))
            {
                Object.Destroy(tex);
                return null;
            }
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = itemId + "-attachment-texture";
            TextureCache[itemId] = tex;
            return tex;
        }
        catch (System.Exception ex)
        {
            Core.WeaponLog.Warn($"[AttachmentVisuals] '{itemId}' texture: {ex.Message}");
            return null;
        }
    }
}
