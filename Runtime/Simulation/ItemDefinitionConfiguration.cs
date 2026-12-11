using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 已迁移物品的生成配置入口（控制台生成、世界掉落、模板预创建、读档恢复都经过这里）。
/// 世界图标走 <see cref="WeaponAssets.GetWorldIcon"/>：Def 上有显式 PPU 的用显式值
/// （v2.1.0 的逐物品图标 PPU），其余仍走归一化 PPU；
/// 背包穿戴图不在这里写（由 CUCoreLib 用 WornSprite 按穿戴状态切换）。
/// </summary>
public static class ItemDefinitionConfiguration
{
    public static bool TryConfigure(Item item, string itemId)
    {
        if (item == null || string.IsNullOrEmpty(itemId)) return false;
        if (!WeaponItemDefs.TryGet(itemId, out var entry)) return false;

        if (entry.Backpack is { } pack)
        {
            BackpackConfiguration.Apply(pack, item);
        }
        else if (entry.WearableDef is { } wearable)
        {
            WearableConfiguration.Apply(wearable, item);
        }
        else if (entry.Magazine != null || entry.AmmoRound != null || entry.AmmoBox != null)
        {
            AmmoConfiguration.Apply(entry, item);
        }
        else if (entry.Gun is { } gun)
        {
            GunConfiguration.Apply(gun, item);
        }
        else if (entry.Attachment is { } attachment)
        {
            AttachmentConfiguration.Apply(attachment, item);
        }
        else if (entry.PoweredWearable is { } powered)
        {
            AttachmentConfiguration.Apply(powered, item);
        }
        else
        {
            item.id = entry.Id;
            item.SetCondition(1f);
        }

        if (entry.Gun != null) return true; // 枪械贴图已在 GunConfiguration 里按各自 pivot/PPU 设置
        if (entry.Attachment != null || entry.PoweredWearable != null) return true;

        var icon = WeaponAssets.GetWorldIcon(entry);
        var sr = item.GetComponent<SpriteRenderer>();
        if (icon != null && sr != null) sr.sprite = icon;
        else if (icon == null)
            WeaponLog.Warn($"[ItemDefinitionConfiguration] icon missing for '{entry.Id}' ({entry.IconFile}).");

        return true;
    }
}
