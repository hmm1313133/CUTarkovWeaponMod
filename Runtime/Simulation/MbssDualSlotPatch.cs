using System;
using HarmonyLib;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// MBSS 的双槽位投射（与其它 10 件弹挂甲不同，单独保留）：
/// Prefix + 逐肢体检查真实弹挂优先 + 同时覆盖 GetWearableBySlotID 的两个重载。
/// 原实现位于已删除的 Framework/MBSSItemSystem.cs，逻辑逐字保留，只把 ItemKey 换成常量。
/// </summary>
public static class MbssDualSlotPatch
{
    private const string ItemKey = "mbss";
    private static bool _inPatch;

    [HarmonyPatch(typeof(Body), nameof(Body.GetWearableBySlotID), new[] { typeof(string) })]
    public static class ById
    {
        [HarmonyPrefix]
        public static bool Prefix(Body __instance, string id, ref Item __result)
        {
            if (_inPatch || id != "bandolier") return true;

            _inPatch = true;
            try
            {
                // 真实弹挂优先：逐个肢体用 2 参重载检查（此时 _inPatch=true，重载自身的前缀会放行）
                var limbs = __instance.limbs;
                for (int i = 0; i < limbs.Length; i++)
                {
                    if (__instance.GetWearableBySlotID("bandolier", limbs[i]) != null)
                        return true;
                }

                var upTorsoItem = __instance.GetWearableBySlotID("outertorso");
                if (upTorsoItem != null &&
                    upTorsoItem.id.Equals(ItemKey, StringComparison.OrdinalIgnoreCase))
                {
                    __result = upTorsoItem;
                    return false;
                }

                return true;
            }
            finally
            {
                _inPatch = false;
            }
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.GetWearableBySlotID), new[] { typeof(string), typeof(Limb) })]
    public static class ByIdAndLimb
    {
        [HarmonyPrefix]
        public static bool Prefix(Body __instance, string id, Limb limb, ref Item __result)
        {
            if (_inPatch || id != "bandolier" || limb == null) return true;

            _inPatch = true;
            try
            {
                if (__instance.GetWearableBySlotID("bandolier", limb) != null)
                    return true;

                var upTorsoItem = __instance.GetWearableBySlotID("outertorso", limb);
                if (upTorsoItem != null &&
                    upTorsoItem.id.Equals(ItemKey, StringComparison.OrdinalIgnoreCase))
                {
                    __result = upTorsoItem;
                    return false;
                }

                return true;
            }
            finally
            {
                _inPatch = false;
            }
        }
    }
}
