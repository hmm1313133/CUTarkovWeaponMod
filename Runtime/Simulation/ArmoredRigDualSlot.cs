using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using HarmonyLib;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>
/// 弹挂甲双槽位投射：10 份逐字相同的 *DualSlotPatch 收敛成一个通用 Postfix。
///
/// 行为与旧实现一致：查询 bandolier 且原方法没找到真实弹挂时，
/// 若 outertorso 上穿的是弹挂甲，就把它作为 bandolier 的穿戴物返回，
/// 从而阻止再穿一件弹挂；真实弹挂优先（__result == null 才处理）。
///
/// MBSS 例外：旧实现是 Prefix + 遍历肢体做真实弹挂优先 + 同时覆盖两个重载，
/// 语义与 Postfix 版本不同，继续由 Framework/MbssDualSlotPatch 单独保留。
/// </summary>
public static class ArmoredRigDualSlot
{
    /// <summary>由定义表派生，不再手写第二份 id 清单。</summary>
    public static readonly HashSet<string> RigIds =
        new(ArmoredRigDefs.All.Select(d => d.Id), StringComparer.OrdinalIgnoreCase);

    private static bool _inPatch;

    public static void Postfix(Body __instance, string id, ref Item __result)
    {
        if (_inPatch) return;
        if (id != "bandolier" || __result != null) return;

        _inPatch = true;
        try
        {
            var upTorsoItem = __instance.GetWearableBySlotID("outertorso");
            if (upTorsoItem != null && RigIds.Contains(upTorsoItem.id))
                __result = upTorsoItem;
        }
        finally
        {
            _inPatch = false;
        }
    }
}
