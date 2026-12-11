using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Framework;
using HarmonyLib;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>
/// 枪械配件外观的"重置点"兜底：在重置之后按当前配件 / 弹鼓状态重新合成一次贴图。
///
/// 背景（实机 2026-12-11：装了配件的枪掉在地上看不出配件，手持 / 背包图标正常）：
///   - 世界枪械的外观由 GunScript.normalSprite / rackedSprite / normalSpriteNoMag /
///     rackedSpriteNoMag 四个字段决定，原版 GunScript.Update 每帧用它们写 render.sprite；
///   - 配件外观是运行时把配件像素 alpha 合成进一张新枪贴图
///     （Framework/GunVisualComposer.Rebuild / Framework/M4VisualComposer.Rebuild），
///     合成结果写进这 4 个字段 + CUCoreLib 的背包图标 override；
///   - CUCoreLib 1.2 的 ItemRegistryPatches.ApplyGunProperties 会执行
///     gun.normalSprite = CustomItemInfo.Gun.NormalSprite ?? def.Icon，
///     本 mod 从未设置 NormalSprite，于是回落到裸枪图标 —— 合成结果被当场清掉。
///     触发点：Item.Start 后置、Body.AutoPickUpItem 前置，
///     以及合成器自己写背包图标时（CUCoreUtils.SetItemSprite → SetRuntimeIconOverride
///     → ApplyCustomItemRuntime(visualonly:false)）。
///
/// 因此在自动拾取 / 掉落之后按条件重新合成一次（一次性，不是每帧）：
///   - Body.AutoPickUpItem（自动拾取）
///   - Body.DropItem(Item)（丢到地上）
/// 背包图标本身不受重置影响（走 RuntimeItemIconOverride），这里只保证世界模型一致。
/// </summary>
internal static class GunVisualResync
{
    /// <summary>
    /// 会换掉基础贴图的弹匣 id：AKM 的 X-47、M4A1 的 MAG5-60、Glock 的 G-50 与 Big Stick。
    /// 与 GunVisualComposer / M4VisualComposer 内部的判定保持一致；
    /// 这类弹匣不能只按定义恢复基础贴图，必须让合成器重建。
    /// </summary>
    private static readonly string[] BaseSpriteChangingMagIds = { "x47mag", "mag560", "g50_mag", "bigstick_mag" };

    /// <summary>
    /// 该枪是否需要重新合成外观：装了配件，或当前弹匣是弹鼓。
    /// 裸枪（无配件 / 无弹鼓）不合成，保持原路径，避免无谓的贴图合成开销。
    /// </summary>
    public static bool NeedsRebuild(Item? item)
    {
        if (item == null) return false;
        if (!WeaponItemDefs.TryGet(item.id, out var entry) || entry.Gun == null) return false;

        var holder = item.GetComponent<GunAttachmentHolder>();
        if (holder == null) return false;
        if (holder.attachmentIds != null && holder.attachmentIds.Count > 0) return true;
        return MagChangesBaseSprite(holder.currentMagId);
    }

    /// <summary>当前弹匣是否会换掉基础贴图（弹鼓 / Big Stick，等同于"外观变了"）。</summary>
    public static bool MagChangesBaseSprite(string? magId)
    {
        if (string.IsNullOrEmpty(magId)) return false;
        foreach (var id in BaseSpriteChangingMagIds)
            if (string.Equals(magId, id, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>
    /// 按当前配件 / 弹鼓状态重新合成贴图（世界模型 + 背包图标）。
    /// 合成是一次性的，只在重置点触发；失败必须留痕（不允许空 catch）。
    /// </summary>
    public static void Rebuild(Item? item, string source)
    {
        if (item == null) return;
        try
        {
            // UpdateSuppressorVisual 内部按枪型路由到 M4VisualComposer / GunVisualComposer，
            // 三个入口（消音器 / 护木 / 弹鼓）是同义入口，调用一次即可。
            SuppressorSystem.UpdateSuppressorVisual(item);
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunVisualResync] '{item.id}' rebuild failed at {source}: {ex.Message}");
        }
    }

    /// <summary>
    /// 没有配件 / 特殊弹匣的枪：CUCoreLib 在这些重置点把 GunScript 的 4 个状态贴图
    /// 全部改回注册图标（带弹匣那张），按定义恢复一次即可
    /// （实机 2026-12-11：M4 生成时显示带默认弹匣的贴图、RPD 装卸弹匣都是同一张图）。
    /// </summary>
    public static void RestoreStateSprites(Item? item, string source)
    {
        if (item == null) return;
        // 只处理本 mod 的枪械：食物 / 护具 / 原版枪没有定义可恢复，调用只会白跑并刷日志。
        if (!WeaponItemDefs.TryGet(item.id, out var entry) || entry.Gun == null) return;
        try
        {
            if (!GunVisuals.RestoreStateSprites(item))
                WeaponLog.Warn($"[GunVisualResync] '{item.id}' state sprite restore skipped at {source}.");
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunVisualResync] '{item.id}' state sprite restore failed at {source}: {ex.Message}");
        }
    }
}

/// <summary>
/// Body.AutoPickUpItem 后置：CUCoreLib 在这个方法的前置里用裸枪图标重置了枪械状态贴图，
/// 自动拾取之后必须重新合成，否则拿到的枪是世界里那个"没配件"的样子。
/// Priority.Last：确保排在 CUCoreLib 同点补丁之后执行。
/// </summary>
[HarmonyPatch(typeof(Body), nameof(Body.AutoPickUpItem))]
[HarmonyPriority(Priority.Last)]
internal static class GunAutoPickUpVisualPatch
{
    [HarmonyPostfix]
    private static void Postfix(Item item)
    {
        if (!GunVisualResync.NeedsRebuild(item))
        {
            GunVisualResync.RestoreStateSprites(item, "AutoPickUpItem");
            return;
        }
        GunVisualResync.Rebuild(item, "AutoPickUpItem");
    }
}

/// <summary>
/// Body.DropItem(Item) 后置：丢到地上的枪要按当前配件 / 弹鼓状态重新合成，
/// 保证世界模型与背包图标一致。
/// Priority.Last：确保排在 CUCoreLib 同点补丁之后执行。
/// </summary>
[HarmonyPatch(typeof(Body), nameof(Body.DropItem), typeof(Item))]
[HarmonyPriority(Priority.Last)]
internal static class GunDropVisualPatch
{
    [HarmonyPostfix]
    private static void Postfix(Item item)
    {
        if (!GunVisualResync.NeedsRebuild(item))
        {
            GunVisualResync.RestoreStateSprites(item, "DropItem");
            return;
        }
        GunVisualResync.Rebuild(item, "DropItem");
    }
}
