using System;
using System.Collections.Generic;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using CUTarkovWeaponMod.Framework;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>
/// 枪械贴图与音效的统一入口（取代 15 份 TryLoadIcon / TryLoadNoMagIcon / TryLoadDrumIcon /
/// TryLoadSound）。每把枪的 pivot 与 PPU 来自 <see cref="GunDef"/>，不能用归一化 PPU。
/// 视觉合成器（GunVisualComposer / M4VisualComposer）通过这里取基础贴图。
/// </summary>
public static class GunVisuals
{
    private static readonly Dictionary<string, GunDef> Defs = new(StringComparer.OrdinalIgnoreCase);

    static GunVisuals()
    {
        foreach (var def in GunDefs.All) Defs[def.Id] = def;
    }

    public static GunDef? Get(string gunId) => Defs.TryGetValue(gunId ?? "", out var def) ? def : null;

    private static Sprite? Load(string file, GunDef def, string variant) =>
        string.IsNullOrEmpty(file)
            ? null
            : WeaponAssets.GetIconAtPpuAndPivot(file, variant, def.Ppu, new Vector2(def.PivotX, def.PivotY));

    /// <summary>带匣基础贴图。</summary>
    public static Sprite? BaseIcon(string gunId) => Get(gunId) is { } def ? Load(def.IconFile, def, "gun") : null;

    /// <summary>无匣贴图；霰弹枪与 SKS 无独立贴图时回退到基础贴图。</summary>
    public static Sprite? NoMagIcon(string gunId)
    {
        if (Get(gunId) is not { } def) return null;
        return def.NoMagIconIsBaseIcon ? BaseIcon(gunId) : Load(def.NoMagIconFile, def, "gun-nomag");
    }

    /// <summary>弹鼓贴图（AKM / M4A1）。</summary>
    public static Sprite? DrumIcon(string gunId) => Get(gunId) is { } def ? Load(def.DrumIconFile, def, "gun-drum") : null;

    public static AudioClip? FireSound(string gunId) => Get(gunId) is { } def && def.FireSound.Length > 0
        ? WeaponAssets.GetAudio($"guns/{def.SoundDir}/{def.FireSound}.wav")
        : null;

    public static AudioClip? RackSound(string gunId) => Get(gunId) is { } def && def.RackSound.Length > 0
        ? WeaponAssets.GetAudio($"guns/{def.SoundDir}/{def.RackSound}.wav")
        : null;

    public static AudioClip? UnrackSound(string gunId) => Get(gunId) is { } def && def.UnrackSound.Length > 0
        ? WeaponAssets.GetAudio($"guns/{def.SoundDir}/{def.UnrackSound}.wav")
        : null;

    /// <summary>
    /// SKS 当前基础贴图：按 SKS-A5 弹匣 / 自带弹仓改件 / 无弹仓三态选择。
    /// 逻辑与旧 SKSItemSystem.GetCurrentBaseSprite 一致。
    /// </summary>
    public static Sprite? SksCurrentBaseIcon(Item gunItem)
    {
        if (gunItem == null) return BaseIcon("sks");
        var gun = gunItem.GetComponent<GunScript>();
        if (gun == null) return BaseIcon("sks");

        bool hasSksA5 = Framework.SuppressorSystem.IsAttachmentInstalled(gunItem, "sks_a5_mag");
        if (!hasSksA5)
        {
            var holder = gunItem.GetComponent<GunAttachmentHolder>();
            hasSksA5 = holder != null &&
                string.Equals(holder.currentMagId, "sks_a5_mag", StringComparison.OrdinalIgnoreCase);
        }

        if (hasSksA5) return Load("guns/sks/sks_sksa5.png", Defs["sks"], "gun-a5");
        if (Framework.SuppressorSystem.IsAttachmentInstalled(gunItem, "sks_integral_mag"))
            return BaseIcon("sks");
        return Load("guns/sks/sks_magout.png", Defs["sks"], "gun-nomag");
    }
}
