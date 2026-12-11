using System;
using CUTarkovWeaponMod.Core;
using HarmonyLib;

namespace CUTarkovWeaponMod.Runtime.Compat;

/// <summary>
/// 在 GunScript.Start 之后校正 Together 的 shotsPerFire 接管。
/// 见 <see cref="TogetherGunTracker"/> 的说明。
///
/// Priority(Low) 让本补丁排在 Together 自己的 GunScript_Start_MultiplayerPatch
/// （默认优先级）之后执行，确保 TrackerGunScript 已经创建。
/// </summary>
[HarmonyPatch(typeof(GunScript), "Start")]
[HarmonyPriority(Priority.Low)]
public static class GunTrackerSyncPatch
{
    [HarmonyPostfix]
    public static void Postfix(GunScript __instance)
    {
        try
        {
            TogetherGunTracker.SyncAfterStart(__instance);
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunTrackerSync] failed: {ex.Message}");
        }
    }
}
