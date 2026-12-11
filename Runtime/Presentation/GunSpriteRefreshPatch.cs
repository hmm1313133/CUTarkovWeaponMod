using System;
using CUTarkovWeaponMod.Core;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>
/// 枪械持枪贴图刷新：CUCoreLib 的 ItemRegistryPatches 在 Item.Start /
/// Body.PickUpItem / DropItem 时会用背包图标（CustomItemInfo.Icon）覆盖
/// SpriteRenderer，把 GunScript 上的持枪贴图（pivot/PPU 与背包图标不同）冲掉。
/// 旧路径里这些图标是同一张图所以看不出来；v3 把两者分开后需要在这里补回。
///
/// 只处理**本机可见的持枪渲染**，不碰数值；配件合成过的枪以 GunVisualComposer 的
/// 结果为准（normalSprite 已是合成图），这里直接采用它，不重新加载基础贴图。
///
/// Item.Start 之后必须再合成一次（实机 2026-12-11：装了配件的枪掉在地上看不出配件）：
/// CUCoreLib 的 Item.Start 后置走 ApplyCustomItemRuntime(visualonly:false) →
/// ApplyGunProperties，把 GunScript 的 4 个状态贴图重置成裸枪图标
/// （CustomItemInfo.Gun.NormalSprite ?? def.Icon，本 mod 从未设置 NormalSprite）；
/// 而原版 GunScript.Update 每帧用这 4 个字段写 render.sprite，
/// 于是世界里的枪又变回没配件的样子（背包图标走 RuntimeItemIconOverride，不受影响）。
/// </summary>
[HarmonyPatch(typeof(Item), "Start")]
[HarmonyPriority(Priority.Last)]
public static class GunSpriteRefreshPatch
{
    [HarmonyPostfix]
    public static void Postfix(Item __instance)
    {
        var item = __instance;
        if (item == null) return;
        if (!WeaponItemDefs.TryGet(item.id, out var entry) || entry.Gun == null) return;

        try
        {
            var gun = item.GetComponent<GunScript>();
            var sr = item.GetComponent<SpriteRenderer>();
            if (gun == null || sr == null) return;

            // 带配件 / 弹鼓的枪：CUCoreLib 刚把状态贴图重置成裸枪图标，这里重新合成一次，
            // 让世界模型与背包图标保持同一张"带配件"的图。
            if (GunVisualResync.NeedsRebuild(item))
            {
                // 合成器已按当前弹匣 / 拉栓状态写好 sr.sprite，这里不要再用 normalSprite 覆盖
                // （否则空枪会被画成有弹匣的样子）。
                GunVisualResync.Rebuild(item, "Item.Start");
            }
            else
            {
                // CUCoreLib 刚把 4 个状态贴图重置成注册图标（带弹匣那张）：
                // 空枪会显示成"装了默认弹匣"，没有合成器的枪装卸弹匣也只有一张图
                // （实机 2026-12-11：M4 生成时就是带默认弹匣的贴图）。按定义恢复一次。
                if (!GunVisuals.RestoreStateSprites(item))
                {
                    var sprite = gun.normalSprite;
                    if (sprite != null && sr.sprite != sprite) sr.sprite = sprite;
                }
            }

            // 手枪：清掉从原版 pistol prefab 继承的装饰子物体（红色激光）。
            if (string.Equals(entry.Gun.TemplateId, "pistol", StringComparison.OrdinalIgnoreCase))
                InheritedLaserCleanup.Remove(item);
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunSpriteRefresh] '{item.id}' failed: {ex.Message}");
        }
    }
}
