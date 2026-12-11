using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Rules;
using CUTarkovWeaponMod.Framework;
using CUTarkovWeaponMod.Runtime.Invocation;

/// <summary>W3：Unity 状态与纯配件规则之间的适配器。这里不写具体配件数值。</summary>
public static class AttachmentSimulation
{
    public static AttachmentRules.AttachDecision Validate(Item gun, string attachmentId)
    {
        var holder = gun.GetComponent<GunAttachmentHolder>();
        var script = gun.GetComponent<GunScript>();
        return AttachmentRules.CanAttach(gun.id, attachmentId,
            holder?.attachmentIds ?? new List<string>(), script != null && script.hasMag);
    }

    public static void ApplyAttachDetach(Item gun, string attachmentId, bool dryRun)
        => ApplyAttachDetach(gun, attachmentId, dryRun, Invocation.Local());

    /// <summary>
    /// W4：安装前必须先卸下的冲突配件，角色上下文一路传下去。
    /// 旧实现在联机客户端整段跳过 M4 的级联（会漏卸附属配件），现在三种角色行为一致。
    /// </summary>
    public static void ApplyAttachDetach(Item gun, string attachmentId, bool dryRun, InvocationRules.Context ctx)
    {
        var decision = Validate(gun, attachmentId);
        if (!decision.Allowed || dryRun) return;
        if (gun.id.Equals("dvl10", StringComparison.OrdinalIgnoreCase) && attachmentId == "dvl10_silenced")
            foreach (var id in decision.DetachBeforeAttach) SuppressorSystem.DetachSingle(gun, id, ctx);
        else if (gun.id.Equals("m4a1", StringComparison.OrdinalIgnoreCase))
            foreach (var id in decision.DetachBeforeAttach) SuppressorSystem.DetachCascade(gun, id, ctx);
    }

    public static List<string> Dependents(Item gun, string attachmentId)
    {
        var holder = gun.GetComponent<GunAttachmentHolder>();
        return AttachmentRules.GetDetachDependents(attachmentId, holder?.attachmentIds ?? new List<string>());
    }

    public static bool LongBarrelWithoutHandguard(Item? gun)
    {
        if (gun == null) return false;
        var holder = gun.GetComponent<GunAttachmentHolder>();
        return AttachmentRules.LongBarrelWithoutHandguard(gun.id, holder?.attachmentIds ?? new List<string>());
    }
}
