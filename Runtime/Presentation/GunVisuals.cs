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

    /// <summary>
    /// 按定义恢复 GunScript 的 4 个状态贴图字段，并立即把当前状态写回 SpriteRenderer。
    ///
    /// CUCoreLib 的 ApplyGunProperties（Item.Start / 拾取 / 掉落等重置点）会把 4 个字段
    /// 全部重置成注册图标（带弹匣那张），原版 GunScript.Update 每帧再用它们写 render.sprite：
    /// 空枪于是显示成"装了默认弹匣"的样子；没有合成器的枪（RPD / USP / VSS / AA12 / MP133 / MP153）
    /// 装卸弹匣也永远只有一张图（实机 2026-12-11）。
    ///
    /// 只恢复定义里的基础态；有配件 / 弹鼓 / Big Stick 的枪必须走合成器，不要调用本方法。
    /// </summary>
    public static bool RestoreStateSprites(Item gunItem)
    {
        if (gunItem == null) return false;
        var gun = gunItem.GetComponent<GunScript>();
        if (gun == null) return false;
        if (Get(gunItem.id) is not { } def) return false;

        Sprite? withMag;
        Sprite? noMag;
        if (string.Equals(def.Id, "sks", StringComparison.OrdinalIgnoreCase))
        {
            // SKS 的基础贴图本身随供弹方式变化（弹仓改件 / SKS-A5 / 无弹仓）。
            withMag = SksCurrentBaseIcon(gunItem);
            noMag = withMag;
        }
        else
        {
            withMag = BaseIcon(def.Id);
            noMag = NoMagIcon(def.Id) ?? withMag;
        }
        if (withMag == null) return false;

        gun.normalSprite = withMag;
        gun.rackedSprite = withMag;
        gun.normalSpriteNoMag = noMag;
        gun.rackedSpriteNoMag = noMag;

        var sr = gunItem.GetComponent<SpriteRenderer>();
        if (sr != null)
            sr.sprite = !gun.racked
                ? (gun.hasMag ? gun.normalSprite : gun.normalSpriteNoMag)
                : (gun.hasMag ? gun.rackedSprite : gun.rackedSpriteNoMag);
        return true;
    }
}
