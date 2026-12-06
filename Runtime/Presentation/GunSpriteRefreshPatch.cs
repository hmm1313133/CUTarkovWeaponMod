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
/// </summary>
[HarmonyPatch(typeof(Item), "Start")]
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

            // normalSprite 由 GunConfiguration / GunVisualComposer 维护，是当前状态的正确贴图。
            var sprite = gun.normalSprite;
            if (sprite != null && sr.sprite != sprite) sr.sprite = sprite;
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunSpriteRefresh] '{item.id}' failed: {ex.Message}");
        }
    }
}
