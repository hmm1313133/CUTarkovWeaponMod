using System;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Core.Defs;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Simulation;

/// <summary>近战攻击：Red Rebel / M2 Sword 的 AttackInfo 数值来自数据定义。</summary>
public static class MeleeUse
{
    public static void Apply(MeleeDef def, Body body, Item item)
    {
        var atk = new AttackInfo
        {
            damage = def.Damage,
            structuralDamage = def.StructuralDamage,
            attackCooldownMult = def.AttackCooldownMult,
            distance = def.Distance,
            knockBack = def.KnockBack,
            cooldown = def.Cooldown,
            attackAnim = Resources.Load<GameObject>("SwingAnim"),
            staminaUse = def.StaminaUse,
            piercing = false,
            swingSounds = new[] { "" },
            volume = def.Volume,
            rotateAmount = def.RotateAmount,
        };

        if (body.Attack(atk, body.handSlot))
            item.condition -= def.ConditionLossPerAttack;
    }
}

/// <summary>修枪套件：把手中的枪修到满耐久，消耗 1/4 套件耐久。权威守卫与旧代码一致。</summary>
public static class RepairKitUse
{
    public static void Apply(Body body, Item item)
    {
        // 旧守卫：多人时只有权威端施加效果（专用服务器无本地 PlayerCamera.main）。
        if (WeaponExecution.IsMultiplayer && !WeaponExecution.ShouldApplyUseEffect(body, item)) return;
        if (item.condition <= 0f) return;
        if (!body.HoldingItem(body.handSlot)) return;

        var heldItem = body.GetItem(body.handSlot);
        if (heldItem == null) return;
        var gun = heldItem.GetComponent<GunScript>();
        if (gun == null) return;
        if (heldItem.condition >= 1f) return;

        heldItem.SetCondition(1f);

        item.condition -= RepairKitDef.DurabilityPerUse;
        if (item.condition <= 0f)
        {
            item.condition = 0f;
            UnityEngine.Object.Destroy(item.gameObject);
        }
    }
}

/// <summary>
/// Red Rebel 蹬墙跳：与旧 RedRebelJumpPatch 一致。
/// 保留 [HarmonyPatch] 特性，由 PatchAllIsolated 自动挂载。
/// </summary>
[HarmonyPatch(typeof(Body), nameof(Body.Jump))]
public static class RedRebelJumpPatch
{
    private const float ConditionLossPerJump = 0.001f;
    private const float StaminaPerJump = 2.0f;

    [HarmonyPostfix]
    public static void Postfix(Body __instance)
    {
        try
        {
            if (__instance.firstWallJump) return;

            var handItem = __instance.GetItem(__instance.handSlot);
            if (handItem == null) return;
            if (!handItem.id.Equals("redrebel", StringComparison.OrdinalIgnoreCase)) return;

            if (handItem.condition <= 0f) return;
            if (__instance.stamina < StaminaPerJump) return;

            if (__instance.jumpCooldown > 0f && __instance.jumpCooldown <= 0.25f)
            {
                __instance.firstWallJump = true;
                handItem.condition -= ConditionLossPerJump;
                __instance.stamina -= StaminaPerJump;
            }
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[RedRebel] jump patch failed: {ex.Message}");
        }
    }
}
