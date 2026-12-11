using System;
using System.Reflection;
using CUTarkovWeaponMod.Core;
using HarmonyLib;
using UnityEngine;

namespace CUTarkovWeaponMod.Runtime.Presentation;

/// <summary>
/// 正式版的上下后坐力补偿（实机 2026-12-11：mod 枪械没有上下后坐力）。
///
/// 两版程序集逐行核对的事实：
///   - 正式版与 Demo 版的 GunScript.Fire 都会执行
///     <c>body.armsAnimator.SetFloat("gunangle", current + knockBack * 8f)</c>，后坐力代码没有被删；
///   - Demo 版 Body.HandleVisuals 用 <c>Time.deltaTime * 8f * armPowerMult</c> 把 gunangle 拉回瞄准角，
///     且不干预持枪 transform 的朝向，所以上抬肉眼可见；
///   - 正式版把回正系数提到 <c>25f</c>，并且每帧把持枪 transform 的朝向覆写成瞄准角
///     （<c>item.transform.eulerAngles = new Vector3(0f, 0f, z2)</c>；<c>forceNoMovement</c> 时写 localEulerAngles），
///     上抬被当场抹平 —— 观感上就是"没有上下后坐力"。
///
/// 因此正式版由本类在 HandleVisuals 之后把自己的上抬量叠加到持枪 transform 上，
/// 幅度与回正速度都按 Demo 的语义（knockBack × 8 度，回正系数 8 × armPowerMult）。
/// Demo 版不启用（<c>Body.forceNoMovement</c> 字段只在正式版存在），避免与原版表现叠加。
/// </summary>
public static class GunRecoilKick
{
    /// <summary>每发上抬角度 = knockBack × 该系数（与原版 gunangle += knockBack * 8f 一致）。</summary>
    public const float KickDegreesPerKnockBack = 8f;

    /// <summary>回正速度系数（Demo 版 Body.HandleVisuals 的 8f）。</summary>
    public const float RecoverySpeed = 8f;

    /// <summary>上抬量上限（度）。全自动连发时原版 gunangle 会持续累积，这里给 transform 偏移封顶。</summary>
    public const float MaxKickDegrees = 60f;

    private static bool? _needsManualKick;
    private static bool _logged;

    /// <summary>当前游戏版本是否需要本类补偿（正式版需要，Demo 版不需要）。</summary>
    public static bool NeedsManualKick
    {
        get
        {
            if (_needsManualKick != null) return _needsManualKick.Value;
            bool release = typeof(Body).GetField("forceNoMovement",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null;
            _needsManualKick = release;
            return release;
        }
    }

    /// <summary>开火时累加上抬量（度；负值 = 连发偶尔向下抖）。只作用于本 mod 的枪械。</summary>
    public static void AddKick(Item gunItem, float degrees)
    {
        if (gunItem == null || !NeedsManualKick) return;
        if (Mathf.Approximately(degrees, 0f)) return;
        try
        {
            if (!WeaponItemDefs.TryGet(gunItem.id, out var entry) || entry.Gun == null) return;

            var state = gunItem.GetComponent<GunRecoilKickState>();
            if (state == null) state = gunItem.gameObject.AddComponent<GunRecoilKickState>();
            state.Degrees = Mathf.Clamp(state.Degrees + degrees, -MaxKickDegrees, MaxKickDegrees);

            if (!_logged)
            {
                _logged = true;
                WeaponLog.Info($"[GunRecoil] manual vertical kick enabled (release build): " +
                               $"'{gunItem.id}' kick {degrees:0.##} deg (knockBack={gunItem.GetComponent<GunScript>()?.knockBack}).");
            }
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunRecoil] AddKick failed for '{gunItem.id}': {ex.Message}");
        }
    }

    /// <summary>
    /// Body.HandleVisuals 之后调用：游戏刚把持枪朝向覆写成瞄准角，这里叠上抬量并按 Demo 的速度回正。
    /// </summary>
    internal static void ApplyToHeldGun(Body body)
    {
        if (body == null || !NeedsManualKick) return;
        try
        {
            if (!body.HoldingItem(body.handSlot)) return;
            var item = body.GetItem(body.handSlot);
            if (item == null || item.GetComponent<GunScript>() == null) return;

            var state = item.GetComponent<GunRecoilKickState>();
            if (state == null) return;
            if (Mathf.Abs(state.Degrees) < 0.01f)
            {
                state.Degrees = 0f;
                return;
            }

            // 朝右时正角度 = 枪口上抬；朝左时相反（与原版 num 的符号一致）。
            float sign = body.isRight ? 1f : -1f;
            var euler = item.transform.eulerAngles;
            item.transform.eulerAngles = new Vector3(euler.x, euler.y, euler.z + sign * state.Degrees);

            float armPower = 1f;
            var slots = body.slots;
            if (slots != null && body.handSlot >= 0 && body.handSlot < slots.Length && slots[body.handSlot] != null)
                armPower = slots[body.handSlot].armPowerMult;
            state.Degrees = Mathf.Lerp(state.Degrees, 0f, Time.deltaTime * RecoverySpeed * armPower);
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[GunRecoil] ApplyToHeldGun failed: {ex.Message}");
        }
    }
}

/// <summary>挂在枪上的上抬状态（度）。</summary>
internal sealed class GunRecoilKickState : MonoBehaviour
{
    public float Degrees;
}

/// <summary>
/// Body.HandleVisuals 后置：正式版每帧在这里把持枪 transform 覆写成瞄准角，
/// 我们的上抬量必须排在这一步之后叠加，否则下一帧就被抹平。
/// </summary>
[HarmonyPatch(typeof(Body), "HandleVisuals")]
internal static class BodyGunRecoilKickPatch
{
    [HarmonyPostfix]
    private static void Postfix(Body __instance) => GunRecoilKick.ApplyToHeldGun(__instance);
}
