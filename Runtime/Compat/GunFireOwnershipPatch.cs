using System;
using CUTarkovWeaponMod.Core;
using HarmonyLib;

namespace CUTarkovWeaponMod.Runtime.Compat;

/// <summary>
/// W4 实机修复：开火前把发射源收敛成一个，避免原版 GunScript.Fire 与 Together 的 Fire Postfix
/// 各打一发（双弹道、双倍伤害）。原因与对策见
/// <see cref="TogetherGunTracker.EnsureSingleFireSource"/>。
///
/// Priority.High：本 Prefix 必须先于原版 Fire 的方法体执行；与 Together 的 Fire Prefix
/// （默认优先级）先后不影响结果，两者都在原方法之前运行。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.Fire))]
[HarmonyPriority(Priority.High)]
public static class GunFireOwnershipPatch
{
    [HarmonyPrefix]
    public static void Prefix(GunScript __instance)
    {
        try
        {
            TogetherGunTracker.EnsureSingleFireSource(__instance);
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunFireOwnership] ignored: {ex.Message}");
        }
    }
}
