using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 替换原版 GunScript.JamChance() 的卡壳概率公式。
///
/// 三段式分段线性映射（用户指定）：
///
///   条件 100% → 80%：0%   → 0.5%   (高耐久区，几乎不卡壳)
///   条件  80% → 60%：0.5% → 2%     (较高耐久区，缓升)
///   条件  60% → 50%：2%   → 10%    (中耐久区，陡升)
///   条件  50% → 20%：10%  → 30%    (低耐久区)
///   条件  20% →  0%：30%  → 60%    (极低耐久区，假设值，可按需调整)
///
/// 湿身不影响卡壳率。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.JamChance))]
public static class JamChancePatch
{
    /// <summary>缓存 it 字段访问器</summary>
    private static System.Reflection.FieldInfo? _itField;
    private static int _logCounter;

    [HarmonyPrefix]
    public static bool Prefix(GunScript __instance, ref float __result)
    {
        try
        {
            // 关键：只在 Fire() 开火时机判定卡壳。
            // 原版 JamChance() 被 3 个时机调用（Fire 开火 / Update 抛壳 / Update 上膛），
            // 每发子弹触发 3 次独立判定，导致实际卡壳率 ≈ 1-(1-p)^3，远高于单次概率。
            // 抛壳/上膛时机（InFire=false）返回 0，使每发子弹恰好判定一次。
            if (!SuppressorSystem.FireEffectsPatch.InFire)
            {
                __result = 0f;
                return false;
            }

            _itField ??= AccessTools.Field(typeof(GunScript), "it");
            var item = _itField?.GetValue(__instance) as Item;
            if (item == null)
            {
                // 诊断：反射失败或 it 未初始化（每 60 次打印一次）
                if (++_logCounter % 60 == 0)
                    Plugin.Log.LogWarning($"[JamChancePatch] it field FAILED (_itField={_itField != null}), returning 0 (no jam).");
                __result = 0f;
                return false;
            }

            float condition = item.condition;
            // 审查结论 #2：Item.condition 真实量纲为 0~1（Item.cs:21 默认 1f、:202 Mathf.Clamp01、
            // :80 用 condition*100f 显示百分比），并非 0~100，无需归一化。旧注释「怀疑实为 0~100」是误判；
            // 「60 耐久几乎全卡」的真因是 JamChanceFinalPatch.Postfix 在非 Fire 时机覆写（见结论 #1）。
            // 诊断日志：确认补丁生效及 condition 范围（每 120 次打印一次，避免刷屏）
            if (++_logCounter % 120 == 0)
                Plugin.Log.LogInfo($"[JamChancePatch] it field OK, condition={condition}, firingMode={__instance.firingMode}");
            float jamChance;

            // 分段线性映射
            // 注意：Body.Remap(value,f1,t1,f2,t2) 是线性插值，端点必须与"条件越高越不卡壳"一致。
            // 此前 5 段的 f2/t2 写反，导致段内趋势反向（79% 耐久 1.93% 卡壳、61% 耐久 0.58%），
            // 并在 0.8/0.6/0.5/0.2 四个边界产生 4~20 倍断层。
            if (condition > 0.8f)
            {
                // 100% → 80%: jam 0% → 0.5%
                jamChance = Body.Remap(condition, 0.8f, 1f, 0.005f, 0f);
            }
            else if (condition > 0.6f)
            {
                // 80% → 60%: jam 0.5% → 2%
                jamChance = Body.Remap(condition, 0.6f, 0.8f, 0.02f, 0.005f);
            }
            else if (condition > 0.5f)
            {
                // 60% → 50%: jam 2% → 10%
                jamChance = Body.Remap(condition, 0.5f, 0.6f, 0.1f, 0.02f);
            }
            else if (condition > 0.2f)
            {
                // 50% → 20%: jam 10% → 30%
                jamChance = Body.Remap(condition, 0.2f, 0.5f, 0.3f, 0.1f);
            }
            else
            {
                // 20% → 0%: jam 30% → 60%（用户未指定，假设延续上升趋势）
                jamChance = Body.Remap(condition, 0f, 0.2f, 0.6f, 0.3f);
            }

            // 上限截断
            if (jamChance > 1f)
            {
                jamChance = 1f;
            }

            __result = jamChance;
            return false; // 跳过原版方法
        }
        catch
        {
            return true; // 出错时回退到原版逻辑
        }
    }
}


/// <summary>
/// Together 的 JamChance Postfix 会用 ForceJam/远端状态强制 3f 或 -1f，
/// 覆盖我们的耐久公式，导致自定义枪频繁卡壳。
/// 这里用 Last 优先级在最后按实际 condition 覆盖回来；
/// 但仅在 Fire 开火时机生效（非开火时机必须保留 Prefix 的 0，见结论 #1）。
/// </summary>
[HarmonyPatch(typeof(GunScript), nameof(GunScript.JamChance))]
[HarmonyPriority(Priority.Last)]
internal static class JamChanceFinalPatch
{
    private static void Postfix(GunScript __instance, ref float __result)
    {
        // 审查结论 #1：Prefix 在非 Fire 时机（抛壳/上膛）已令 __result=0 并跳过原版，
        // 但本 Postfix 带 Priority.Last 会无条件覆写，等于每发子弹又多 2 次判定（1-(1-p)^3）。
        // 非开火时机直接归零返回，同时压住 Together 的 ForceJam 覆写。
        if (!SuppressorSystem.FireEffectsPatch.InFire)
        {
            __result = 0f;
            return;
        }

        try
        {
            var item = __instance.GetComponent<Item>();
            if (item == null || !WeaponItemRegistration.IsWeaponItem(item.id)) return;

            // 审查结论 #2：condition 为 0~1（Item.cs），删除 0~100 归一化死代码。
            float condition = item.condition;

            float chance;
            if (condition > 0.8f) chance = Body.Remap(condition, 0.8f, 1f, 0.005f, 0f);
            else if (condition > 0.6f) chance = Body.Remap(condition, 0.6f, 0.8f, 0.02f, 0.005f);
            else if (condition > 0.5f) chance = Body.Remap(condition, 0.5f, 0.6f, 0.1f, 0.02f);
            else if (condition > 0.2f) chance = Body.Remap(condition, 0.2f, 0.5f, 0.3f, 0.1f);
            else chance = Body.Remap(condition, 0f, 0.2f, 0.6f, 0.3f);

            __result = Mathf.Clamp01(chance);
            
        }
        catch (System.Exception ex)
        {
            // 禁止空 catch，失败必须留痕。
            Plugin.Log?.LogDebug($"[JamChanceFinalPatch] Postfix ignored: {ex.Message}");
        }
    }
}
