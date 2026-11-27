using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 倍镜视野变远幅度补丁。
///
/// 正式版 PlayerCamera.HandleCameraPosition() 里：
///   vector2 = 鼠标偏移 × (zoomTime > 0f ? 5f : 1f)
/// 即 zoomTime > 0 时视野变远幅度固定 ×5。
///
/// 旧实现用 Prefix 整段替换该方法；正式版该方法新增了 customLookPos / fastCam /
/// forceNoMovement 等逻辑，整段替换会丢功能。这里改为 Transpiler：
/// 只把该方法里唯一的 5f 常量替换成 5f × 当前倍镜倍率。
/// </summary>
[HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.HandleCameraPosition))]
public static class AimZoomFovPatch
{
    [HarmonyTranspiler]
    public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        var replacement = AccessTools.Method(typeof(AimZoomFovPatch), nameof(GetLookaheadMultiplier));

        var matcher = new CodeMatcher(list).MatchForward(false, new CodeMatch(OpCodes.Ldc_R4, 5f));
        if (matcher.IsInvalid)
        {
            Plugin.Log.LogWarning("[AimZoomFov] 未找到 HandleCameraPosition 中的 5f 常量，倍镜视野扩展已跳过。");
            return list;
        }

        // 关键：必须**原地修改**这条指令，不能替换成新的 CodeInstruction 对象。
        // ternary 的分支（brtrue/brfalse）会以标签形式指向这条 ldc.r4 5；
        // 替换对象会让原标签失去目标，Harmony 编译时报
        // "Label #1 is not marked in method"，进而使 PatchAll() 中断、后续补丁与注册全部跳过。
        matcher.Instruction.opcode = OpCodes.Call;
        matcher.Instruction.operand = replacement;
        return matcher.InstructionEnumeration();
    }

    /// <summary>原版 ×5；装上倍镜并放大后按倍率放大（HHS-1 4.5、SpecterDR 6 …）。</summary>
    private static float GetLookaheadMultiplier()
    {
        var cam = PlayerCamera.main;
        if (cam == null || cam.body == null) return 5f;
        return 5f * GetZoomFactor(cam.body);
    }

    /// <summary>获取当前手持枪械倍镜的视野变远幅度（倍率）。</summary>
    private static float GetZoomFactor(Body body)
    {
        var handItem = body.GetItem(body.handSlot);
        if (handItem == null || handItem.GetComponent<GunScript>() == null) return 1f;

        // 以 SpecterDR 4x→实际6x 为基准，整体 ×1.5 重新标定：
        //   HHS-1 3x→4.5x、SpecterDR 4x→6x
        var hhs = handItem.GetComponent<Hhs1Controller>();
        if (hhs != null && hhs.IsZoomed)
            return 4.5f;

        var spec = handItem.GetComponent<SpecterDrController>();
        if (spec != null && spec.IsZoomed)
            return 6f;

        var monstr = handItem.GetComponent<Monstr2x32Controller>();
        if (monstr != null && monstr.IsZoomed)
            return 3f;

        var ta01 = handItem.GetComponent<Ta01nsnController>();
        if (ta01 != null && ta01.IsZoomed)
            return 6f;

        var razor = handItem.GetComponent<RazorHdController>();
        if (razor != null && razor.Mode > 0)
            return razor.Mode switch { 1 => 4.5f, 2 => 9f, _ => 1f };

        var pm2 = handItem.GetComponent<Pm2Controller>();
        if (pm2 != null && pm2.Mode > 0)
            return pm2.Mode switch { 1 => 4.5f, 2 => 9f, 3 => 12f, _ => 1f };

        return 1f;
    }
}
