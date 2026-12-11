using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Rules;
using CUTarkovWeaponMod.Framework;
using CUTarkovWeaponMod.Runtime.Invocation;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Compat;

/// <summary>
/// W4：Together 接管 Body.CombineItems 之后的装匣补齐。
///
/// 已实机确认的事实（Together 5.5.6）：
///   Body_CombineItems_MultiplayerPatch.Prefix 在联机且世界已生成时 return false，
///   原版 Body.CombineItems 永不执行；它自己的私有 LoadMag 只写 hasMag / roundsInMag，
///   不写 magCapacity、不写 currentMagId、没有匣型白名单 / 口径校验，播放通用 gunloadmag。
/// 于是联机下本 mod 挂在 GunScript.LoadMag 上的校验与自定义状态全部失效。
///
/// 这里补两层：
///   - Prefix（高优先级，先于 Together）：非法装匣直接拦掉整个合并（return false）；
///   - Postfix：Together 装上之后补 magCapacity / currentMagId、夹取弹量、刷新贴图，
///     自定义音效只在本机操作者机器上播放。
/// 单机不介入（GunScript.LoadMag 补丁仍然完整生效）。
/// </summary>
[HarmonyPatch(typeof(Body), nameof(Body.CombineItems))]
public static class MagazineCombinePatch
{
    /// <summary>Prefix 捕获的装匣上下文，供 Postfix 补齐状态。</summary>
    public sealed class State
    {
        public GunScript? Gun;
        public Item? GunItem;
        public string MagId = "";
        public int MaxRounds;
        public bool HadMag;
        public bool OperatorIsLocal;
    }

    [HarmonyPriority(Priority.High)]
    [HarmonyPrefix]
    public static bool Prefix(Body __instance, Item it1, Item it2, out State __state)
    {
        __state = new State();
        try
        {
            // 单机：原版 CombineItems → GunScript.LoadMag → GunLoadMagPatch 全链路生效。
            if (!WeaponExecution.IsMultiplayer) return true;

            var gunItem = it1 != null && it1.GetComponent<GunScript>() != null ? it1
                        : it2 != null && it2.GetComponent<GunScript>() != null ? it2 : null;
            var other = gunItem == it1 ? it2 : it1;
            if (gunItem == null || other == null) return true;

            var ammo = other.GetComponent<AmmoScript>();
            if (ammo == null || ammo.itemType != AmmoScript.AmmoItemType.Magazine) return true;

            var gun = gunItem.GetComponent<GunScript>();
            __state.Gun = gun;
            __state.GunItem = gunItem;
            __state.MagId = other.id;
            __state.MaxRounds = ammo.maxRounds;
            __state.HadMag = gun.hasMag;
            __state.OperatorIsLocal = __instance != null && PlayerCamera.main != null
                                      && PlayerCamera.main.body == __instance;

            var decision = MagazineRules.ValidateLoad(gunItem.id, other.id,
                SuppressorSystem.IsAttachmentInstalled(gunItem, "sks_integral_mag"), gun.hasMag);
            if (!decision.Allowed)
            {
                Plugin.Log.LogInfo($"[MagazineCombine] Blocked loading '{other.id}' into '{gunItem.id}': {decision.Reason}.");
                return false; // 拦掉整个合并：Together 的 Prefix 也不会再执行
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[MagazineCombine] Prefix ignored: {ex.Message}");
        }
        return true;
    }

    [HarmonyPostfix]
    public static void Postfix(State __state)
    {
        try
        {
            var gun = __state?.Gun;
            var gunItem = __state?.GunItem;
            if (gun == null || gunItem == null || string.IsNullOrEmpty(__state!.MagId)) return;
            if (__state.HadMag || !gun.hasMag) return; // 没有发生"从无到有"的装匣

            // Together 的私有 LoadMag 只写 hasMag / roundsInMag：补齐容量与当前弹匣 id。
            gun.magCapacity = __state.MaxRounds;
            gun.roundsInMag = Mathf.Clamp(gun.roundsInMag, 0, __state.MaxRounds);

            var holder = gunItem.GetComponent<GunAttachmentHolder>();
            if (holder == null) holder = gunItem.gameObject.AddComponent<GunAttachmentHolder>();
            if (!string.Equals(holder.currentMagId, __state.MagId, StringComparison.OrdinalIgnoreCase))
                holder.currentMagId = __state.MagId;

            AimSystem.InvalidateAimTimeCache(gunItem);
            SuppressorSystem.UpdateMagVisual(gunItem);
            if (string.Equals(gunItem.id, "sks", StringComparison.OrdinalIgnoreCase))
                GunVisualComposer.Rebuild(gunItem);

            // 表现只在本机操作者机器上播放（Together 自己已经播过通用 gunloadmag）。
            if (__state.OperatorIsLocal)
            {
                var clip = GunLoadMagPatch.GetMagInSound(gunItem);
                if (clip != null) Sound.Play(clip, gun.transform.position, false);
            }

            // currentMagId 是自定义字段，Together 不同步，必须显式广播。
            WeaponMpSync.SyncMagState(gunItem);
            Plugin.Log.LogInfo($"[MagazineCombine] Completed load '{__state.MagId}' into '{gunItem.id}' " +
                               $"(capacity={gun.magCapacity}, rounds={gun.roundsInMag}, local={__state.OperatorIsLocal}).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[MagazineCombine] Postfix ignored: {ex.Message}");
        }
    }
}
