using HarmonyLib;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 让 TEP-300 / ProFlex 参与正式版的听力保护判定。
///
/// 正式版 `Body.HasHearingProtection()` 只认原版 `earmuffs`：
///   `return HasWearable("earmuffs");`
/// 我们的耳机使用自定义 `ear` 槽，不会被识别。这里用 Postfix 补充：
/// 佩戴 TEP-300 或 ProFlex，且电量（condition）> 0 时视为有听力保护。
/// 电量耗尽后与原版普通耳罩行为一致（不再保护）。
/// </summary>
[HarmonyPatch(typeof(Body), nameof(Body.HasHearingProtection))]
public static class HearingProtectionPatch
{
    [HarmonyPostfix]
    public static void Postfix(Body __instance, ref bool __result)
    {
        if (__result || __instance == null) return;

        try
        {
            var ear = __instance.GetWearableBySlotID("ear");
            if (ear == null || ear.condition <= 0f) return;

            if (ear.id == Tep300ItemSystem.ItemKey ||
                ear.id == ProFlexItemSystem.ItemKey)
            {
                __result = true;
            }
        }
        catch (System.Exception ex)
        {
            // 判定失败按"没有保护"处理，不影响开火流程。
            // 禁止空 catch，失败必须留痕。
            Plugin.Log?.LogDebug($"[HearingProtectionPatch] Postfix ignored: {ex.Message}");
        }
    }
}
