using System;
using System.Collections.Generic;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 瞄准系统（长按右键瞄准）。
///
/// 机制：
/// - 长按右键（iteminteract）→ aimProgress 从 0 累积到 1（每把枪不同开镜时间）
/// - 松开右键 → aimProgress 逐渐下降
/// - 开火时 FireEffectsPatch 根据 aimProgress 计算有效散布：
///     未瞄准(0)：spread = baseSpread × 腰射倍率（按枪械类型 / 每枪腰射表）
///     瞄准满(1)：spread = baseSpread × 开镜精度倍率（各瞄具/枪托额外降低）
/// - 散布收敛使用 ease-out 曲线：前 50% 瞄准时间即可获得约 75% 的精度提升，
///   避免"读条 1 秒多还在飘"的迟滞感。
/// - 各配件对开镜时间做加减，最终被 AimTimeMin/AimTimeMax 夹紧（0.3~1.0 秒）。
/// - 瞄准时玩家眼睛半闭（eyeCloseTime）+ 准星十字从远到近汇拢
/// </summary>
public static class AimSystem
{
    // ===== 参数 =====
    private const float AimedSpreadMultDefault = 0.60f; // 无专属配置的枪：开镜满精度 = 基础散布 ×0.6
    private const float AimTimeMin = 0.30f;             // 开镜时间下限（再快的配装也不会低于此值）
    private const float AimTimeMax = 1.00f;             // 开镜时间上限（避免多配件叠加出 3~4 秒开镜）
    public const float AimDecayPerSecond = 3.33f;       // 松开右键后 aimProgress 下降速度（0.3 秒从 1 降到 0）

    // ===== 腰射散布分级（未瞄准惩罚）=====
    // 按枪械类型分级，让不同枪械的腰射精度差异明显：
    // - 机枪/狙击枪：腰射散布最大（×5.5）
    // - 步枪/半自动卡宾枪：其次（×4.0）
    // - 冲锋枪：再次（×3.0）
    // - 手枪/霰弹枪：最小（×2.0）
    private const float UnaimedMultMachineGun = 5.5f;
    private const float UnaimedMultRifle = 4.0f;
    private const float UnaimedMultSMG = 3.0f;
    private const float UnaimedMultPistolShotgun = 2.0f;

    // ===== 每把枪的瞄准恢复时间（秒）=====
    private static readonly Dictionary<string, float> AimTimeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { "axmc", 0.90f },
        { "dvl10", 0.75f },
        { "vss", 0.60f },
        { "sks", 0.55f },
        { "m4a1", 0.55f },
        { "akm", 0.55f },
        { "usp", 0.35f },
        { "glock17", 0.35f },
        { "rpd", 0.85f },
        { "ump45", 0.45f },
        { "p90", 0.40f },
        { "mp133", 0.60f },
        { "mp153", 0.60f },
        { "aa12", 0.65f },
        { "deagle", 0.45f },
    };

    // ===== 每把枪的腰射散布（用户指定：0=最准，0.8=最宽） =====
    private static readonly Dictionary<string, float> HipFireSpreadMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { AA12ItemSystem.ItemKey, 0.30f },
        { AKMItemSystem.ItemKey, 0.24f },
        { AXMCItemSystem.ItemKey, 0.42f },
        { DeagleItemSystem.ItemKey, 0.24f },
        { DVL10ItemSystem.ItemKey, 0.38f },
        { Glock17ItemSystem.ItemKey, 0.20f },
        { M4A1ItemSystem.ItemKey, 0.22f },
        { MP133ItemSystem.ItemKey, 0.26f },
        { MP153ItemSystem.ItemKey, 0.27f },
        { P90ItemSystem.ItemKey, 0.17f },
        { RPDItemSystem.ItemKey, 0.30f },
        { SKSItemSystem.ItemKey, 0.23f },
        { UMP45ItemSystem.ItemKey, 0.17f },
        { USPItemSystem.ItemKey, 0.19f },
        { VSSItemSystem.ItemKey, 0.25f },
    };

    // ===== 开镜满精度倍率（×基础 spread；越小越准）=====
    // 旧版为 1.0（开镜只取消腰射惩罚，不提供任何精度收益），玩家反馈"开镜也打不中"。
    // 现在开镜本身提供 30%~50% 的精度提升，瞄具/枪托/握把再在此基础上乘算。
    private static readonly Dictionary<string, float> AimedSpreadMultMap = new(StringComparer.OrdinalIgnoreCase)
    {
        // 狙击 / 精确射手：开镜收益最大
        { AXMCItemSystem.ItemKey, 0.50f },
        { DVL10ItemSystem.ItemKey, 0.50f },
        { VSSItemSystem.ItemKey, 0.55f },
        { SKSItemSystem.ItemKey, 0.55f },
        // 步枪 / 机枪
        { M4A1ItemSystem.ItemKey, 0.55f },
        { AKMItemSystem.ItemKey, 0.55f },
        { RPDItemSystem.ItemKey, 0.55f },
        // 冲锋枪
        { UMP45ItemSystem.ItemKey, 0.65f },
        { P90ItemSystem.ItemKey, 0.65f },
        // 手枪 / 霰弹枪：本身基础散布较大，开镜收益略低
        { USPItemSystem.ItemKey, 0.70f },
        { Glock17ItemSystem.ItemKey, 0.70f },
        { DeagleItemSystem.ItemKey, 0.70f },
        { MP133ItemSystem.ItemKey, 0.70f },
        { MP153ItemSystem.ItemKey, 0.70f },
        { AA12ItemSystem.ItemKey, 0.70f },
    };

    // ===== 各配件对瞄准速度的影响（秒，正=减慢，负=加快）=====
    // 2026-11 重平衡：所有配件影响按"正向 ×0.35、负向 ×0.50"压缩，
    // 避免单件消音器 +1.0s / 单件枪托 -1.2s 让配装差距过大。
    private static readonly Dictionary<string, float> AttachmentAimTimeDelta = new(StringComparer.OrdinalIgnoreCase)
    {
        { HexagonAKMSuppressorItemSystem.ItemKey, 0.17f },   // 重平衡：原 +0.50s → +0.17s
        { Rotor43ItemSystem.ItemKey, 0.21f },   // 重平衡：原 +0.60s → +0.21s
        { Nt4ItemSystem.ItemKey, 0.35f },   // 重平衡：原 +1.00s → +0.35s
        { SakerItemSystem.ItemKey, 0.23f },   // 重平衡：原 +0.65s → +0.23s
        { Kx3ItemSystem.ItemKey, 0.05f },   // 重平衡：原 +0.15s → +0.05s
        { Vp09ItemSystem.ItemKey, 0.04f },   // 重平衡：原 +0.12s → +0.04s
        { Rotor43762ItemSystem.ItemKey, 0.32f },   // 重平衡：原 +0.90s → +0.32s
        { HexagonSksItemSystem.ItemKey, 0.22f },   // 重平衡：原 +0.62s → +0.22s
        { SksMcItemSystem.ItemKey, -0.23f },   // 重平衡：原 -0.45s → -0.23s
        { SrvvAkmItemSystem.ItemKey, 0.04f },   // 重平衡：原 +0.12s → +0.04s
        { Dtk4mItemSystem.ItemKey, 0.22f },   // 重平衡：原 +0.62s → +0.22s
        { DtkpItemSystem.ItemKey, 0.11f },   // 重平衡：原 +0.32s → +0.11s
        { Ac858ItemSystem.ItemKey, 0.02f },   // 重平衡：原 +0.05s → +0.02s
        { HekateDt338ItemSystem.ItemKey, 0.12f },   // 重平衡：原 +0.35s → +0.12s
        { Tmb338lmItemSystem.ItemKey, 0.02f },   // 重平衡：原 +0.06s → +0.02s
        { Tsm338lmItemSystem.ItemKey, 0.11f },   // 重平衡：原 +0.32s → +0.11s
        { AxmcGripItemSystem.ItemKey, -0.33f },   // 重平衡：原 -0.65s → -0.33s
        { Dvl10SilencedItemSystem.ItemKey, -0.12f },   // 重平衡：原 -0.25s → -0.12s
        { MoeAkmItemSystem.ItemKey, -0.10f },   // 重平衡：原 -0.20s → -0.10s
        { UasSksItemSystem.ItemKey, -0.50f },   // 重平衡：原 -1.00s → -0.50s
        { HexagonAkHandguardItemSystem.ItemKey, -0.15f },   // 重平衡：原 -0.30s → -0.15s
        { Rk3ItemSystem.ItemKey, -0.25f },   // 重平衡：原 -0.50s → -0.25s
        { Ags74ItemSystem.ItemKey, -0.15f },   // 重平衡：原 -0.30s → -0.15s
        { Td120001ItemSystem.ItemKey, -0.09f },   // 重平衡：原 -0.18s → -0.09s
        { StarkArrgItemSystem.ItemKey, -0.10f },   // 重平衡：原 -0.20s → -0.10s
        { MiadItemSystem.ItemKey, -0.06f },   // 重平衡：原 -0.12s → -0.06s
        { F1st2pcItemSystem.ItemKey, -0.33f },   // 重平衡：原 -0.65s → -0.33s
        { ErgoItemSystem.ItemKey, -0.15f },   // 重平衡：原 -0.30s → -0.15s
        { Vipermod1ItemSystem.ItemKey, -0.42f },   // 重平衡：原 -0.85s → -0.42s
        { CtrItemSystem.ItemKey, -0.25f },   // 重平衡：原 -0.50s → -0.25s
        { Ds150fdeItemSystem.ItemKey, -0.22f },   // 重平衡：原 -0.44s → -0.22s
        { AcsItemSystem.ItemKey, -0.12f },   // 重平衡：原 -0.25s → -0.12s
        { MoefgItemSystem.ItemKey, -0.23f },   // 重平衡：原 -0.45s → -0.23s
        { MoefdeItemSystem.ItemKey, -0.23f },   // 重平衡：原 -0.45s → -0.23s
        { MoesgItemSystem.ItemKey, -0.23f },   // 重平衡：原 -0.45s → -0.23s
        { MrsItemSystem.ItemKey, -0.05f },   // 重平衡：原 -0.10s → -0.05s
        { Eotech553ItemSystem.ItemKey, -0.10f },   // 重平衡：原 -0.20s → -0.10s
        { DeltaPointItemSystem.ItemKey, -0.07f },   // 重平衡：原 -0.15s → -0.07s
        { AcroP1ItemSystem.ItemKey, -0.07f },   // 重平衡：原 -0.15s → -0.07s
        { Hhs1ItemSystem.ItemKey, 0.14f },   // 重平衡：原 +0.40s → +0.14s
        { SpecterDrItemSystem.ItemKey, 0.17f },   // 重平衡：原 +0.50s → +0.17s
        { Monstr2x32ItemSystem.ItemKey, 0.07f },   // 重平衡：原 +0.20s → +0.07s
        { Ta01nsnItemSystem.ItemKey, 0.10f },   // 重平衡：原 +0.30s → +0.10s
        { RazorHdItemSystem.ItemKey, 0.17f },   // 重平衡：原 +0.50s → +0.17s
        { Pm2ItemSystem.ItemKey, 0.24f },   // 重平衡：原 +0.70s → +0.24s
        { OpforAak7ItemSystem.ItemKey, -0.35f },   // 重平衡：原 -0.70s → -0.35s
        { KochergaItemSystem.ItemKey, -0.25f },   // 重平衡：原 -0.50s → -0.25s
        { ZhukovSItemSystem.ItemKey, -0.50f },   // 重平衡：原 -1.00s → -0.50s
        { Cqr47ItemSystem.ItemKey, -0.60f },   // 重平衡：原 -1.20s → -0.60s
        { ShiftForegripItemSystem.ItemKey, -0.06f },   // 重平衡：原 -0.12s → -0.06s
        { Se5ForegripItemSystem.ItemKey, -0.11f },   // 重平衡：原 -0.22s → -0.11s
        { Rk0ForegripItemSystem.ItemKey, -0.04f },   // 重平衡：原 -0.08s → -0.04s
        { Rk2ForegripItemSystem.ItemKey, 0.03f },   // 重平衡：原 +0.10s → +0.03s
        { B25ur1ForegripItemSystem.ItemKey, -0.07f },   // 重平衡：原 -0.15s → -0.07s
        { CobraForegripItemSystem.ItemKey, -0.14f },   // 重平衡：原 -0.27s → -0.14s
        { P2ForegripItemSystem.ItemKey, -0.04f },   // 重平衡：原 -0.08s → -0.04s
        { AfgForegripItemSystem.ItemKey, -0.05f },   // 重平衡：原 -0.10s → -0.05s
        { B10mB19ItemSystem.ItemKey, -0.06f },   // 重平衡：原 -0.12s → -0.06s
        { WasrItemSystem.ItemKey, -0.09f },   // 重平衡：原 -0.17s → -0.09s
        { MoeSlItemSystem.ItemKey, -0.07f },   // 重平衡：原 -0.14s → -0.07s
        { ViperItemSystem.ItemKey, -0.05f },   // 重平衡：原 -0.10s → -0.05s
        { KacRisItemSystem.ItemKey, -0.07f },   // 重平衡：原 -0.15s → -0.07s
        { SmrMk16ItemSystem.ItemKey, -0.26f },   // 重平衡：原 -0.52s → -0.26s
        { AdarWoodItemSystem.ItemKey, -0.12f },   // 重平衡：原 -0.25s → -0.12s
        { LvoaItemSystem.ItemKey, -0.25f },   // 重平衡：原 -0.50s → -0.25s
        { M4LongBarrelItemSystem.ItemKey, 0.21f },   // 重平衡：原 +0.60s → +0.21s
        { TblItemSystem.ItemKey, 0.03f },   // 重平衡：原 +0.10s → +0.03s
        { Klesch2UItemSystem.ItemKey, 0.09f },   // 重平衡：原 +0.25s → +0.09s
        { BaldrProItemSystem.ItemKey, 0.06f },   // 重平衡：原 +0.18s → +0.06s
        { LasTac2ItemSystem.ItemKey, 0.05f },   // 重平衡：原 +0.15s → +0.05s
        { DynacompItemSystem.ItemKey, 0.02f },   // 重平衡：原 +0.05s → +0.02s
        { Dtk1ItemSystem.ItemKey, 0.03f },   // 重平衡：原 +0.10s → +0.03s
        { AkmLItemSystem.ItemKey, -0.17f },   // 重平衡：原 -0.35s → -0.17s
        { GlockViperCutItemSystem.ItemKey, -0.03f },   // 重平衡：原 -0.05s → -0.03s
        { GlockPs9ItemSystem.ItemKey, -0.01f },   // 重平衡：原 -0.02s → -0.01s
        { GlockUm3ItemSystem.ItemKey, 0.03f },   // 重平衡：原 +0.10s → +0.03s
        { GlockG3PortItemSystem.ItemKey, 0.02f },   // 重平衡：原 +0.05s → +0.02s
        { GlockLw9ItemSystem.ItemKey, 0.03f },   // 重平衡：原 +0.08s → +0.03s
        { GlockOsprey9ItemSystem.ItemKey, 0.08f },   // 重平衡：原 +0.22s → +0.08s
        { GlockSrd9ItemSystem.ItemKey, 0.15f },   // 重平衡：原 +0.42s → +0.15s
        { P90AttenuatorItemSystem.ItemKey, 0.10f },   // 重平衡：原 +0.30s → +0.10s
        { UmpOemItemSystem.ItemKey, 0.05f },   // 重平衡：原 +0.15s → +0.05s
    };

    // ===== 弹匣对瞄准速度的影响（秒，正=减慢，负=加快）=====
    // 弹匣通过 GunAttachmentHolder.currentMagId 追踪（不在 attachmentIds 中）
    private static readonly Dictionary<string, float> MagazineAimTimeDelta = new(StringComparer.OrdinalIgnoreCase)
    {
        { AKMMagItemSystem.ItemKey, 0.00f },
        { M4A1MagItemSystem.ItemKey, 0.00f },
        { X47MagItemSystem.ItemKey, 0.15f },
        { M4A1Mag560ItemSystem.ItemKey, 0.18f },
        { GlockBigStickMagItemSystem.ItemKey, 0.05f },
        { GlockG50MagItemSystem.ItemKey, 0.25f },
    };

    // ===== 运行时状态 =====
    // 以 Item.GetInstanceID() 为键：避免 Dictionary 强引用 Item（长局/大量掉落物时无法回收）。
    private static readonly Dictionary<int, float> AimProgressMap = new();
    private static readonly Dictionary<int, float> AimTimeCache = new();

    /// <summary>
    /// 缓存容量上限。AimTimeCache 是派生数据，整体 Clear 只会触发重算，无副作用；
    /// 但 AimProgressMap 存的是正在累积的瞄准进度，整表 Clear 会让下一帧 TryGetValue miss
    /// 从 0 重算（开镜进度突然掉回 0），故 UpdateAim 改为只淘汰单个旧条目（审查结论 #6）。
    /// </summary>
    private const int MaxAimCacheEntries = 256;

    // 审查结论 #7：不再永久缓存 iteminteract 键位（玩家在设置里改键后旧键仍生效）。
    // 对齐 NvgKeybindPatch.CurrentKey / GunsmithKeybindPatch.CurrentKey，每次访问实时读取。
    private static KeyCode AimKeyBind => KeyBinds.GetBind("iteminteract");
    private static int _cachedAimGunId = int.MinValue;
    private static GunScript? _cachedAimGun;

    private static int KeyOf(Item item) => item.GetInstanceID();

    /// <summary>获取枪械原厂瞄准恢复时间（不含配件影响）。</summary>
    public static float GetBaseAimTime(string gunId)
    {
        if (string.IsNullOrEmpty(gunId)) return 0.60f;
        return AimTimeMap.TryGetValue(gunId, out var t) ? t : 0.60f;
    }

    /// <summary>获取单个配件对瞄准时间的影响（秒，正=减慢，负=加快）。</summary>
    public static float GetAttachmentAimTimeDelta(string attachmentId, Item? gun = null)
    {
        if (string.IsNullOrEmpty(attachmentId)) return 0f;
        if (string.Equals(attachmentId, TapcoIntrafuseItemSystem.ItemKey, StringComparison.OrdinalIgnoreCase))
        {
            if (gun != null)
                return SuppressorSystem.HasAnyStock(gun)
                    ? TapcoIntrafuseItemSystem.AimTimeDeltaWithStock
                    : TapcoIntrafuseItemSystem.AimTimeDeltaNoStock;
            return TapcoIntrafuseItemSystem.AimTimeDeltaNoStock;
        }
        return AttachmentAimTimeDelta.TryGetValue(attachmentId, out var delta) ? delta : 0f;
    }

    /// <summary>获取枪械的开镜时间（基础 + 配件影响，夹在 0.3~1.0 秒）。</summary>
    public static float GetAimTime(Item gunItem)
    {
        if (gunItem == null) return 0.60f;
        int key = KeyOf(gunItem);
        if (AimTimeCache.TryGetValue(key, out var cached)) return cached;

        float time = AimTimeMap.TryGetValue(gunItem.id, out var baseTime) ? baseTime : 0.60f;
        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        if (holder != null && holder.attachmentIds != null)
        {
            // 统一走 GetAttachmentAimTimeDelta：Tapco 的动态值也只在这里计算一次，
            // 避免旧版"表中查不到 Tapco，再额外补一次"的重复维护。
            foreach (var id in holder.attachmentIds)
                time += GetAttachmentAimTimeDelta(id, gunItem);

            // 弹匣影响（通过 currentMagId 追踪；标准弹匣为 0，只有弹鼓/加长弹匣有惩罚）
            if (!string.IsNullOrEmpty(holder.currentMagId)
                && MagazineAimTimeDelta.TryGetValue(holder.currentMagId, out var magDelta))
                time += magDelta;
        }
        time = Mathf.Clamp(time, AimTimeMin, AimTimeMax);
        if (AimTimeCache.Count >= MaxAimCacheEntries) AimTimeCache.Clear();
        AimTimeCache[key] = time;
        return time;
    }

    /// <summary>获取枪械当前瞄准进度（0~1）。</summary>
    public static float GetAimProgress(Item gunItem)
    {
        if (gunItem == null) return 0f;
        return AimProgressMap.TryGetValue(KeyOf(gunItem), out var p) ? p : 0f;
    }

    /// <summary>清空瞄准进度缓存（安装/卸下配件后调用）。</summary>
    public static void InvalidateAimTimeCache(Item gunItem)
    {
        if (gunItem != null) AimTimeCache.Remove(KeyOf(gunItem));
    }

    /// <summary>每帧更新瞄准进度（由 AimController 调用）。</summary>
    public static void UpdateAim(Item gunItem, bool aiming)
    {
        if (gunItem == null) return;

        int key = KeyOf(gunItem);
        if (!AimProgressMap.TryGetValue(key, out var progress))
            progress = 0f;

        if (aiming)
        {
            float time = GetAimTime(gunItem);
            progress = Mathf.MoveTowards(progress, 1f, Time.deltaTime / time);
        }
        else
        {
            progress = Mathf.MoveTowards(progress, 0f, Time.deltaTime * AimDecayPerSecond);
        }

        // 审查结论 #6：容量满时整表 Clear 会把其它枪的进度一起抹掉，下一帧 TryGetValue miss
        // 从 0 重算 → 开镜进度突然掉回 0。改为只淘汰一个非当前 key 的旧条目，
        // 随后无条件把当前 key 的 progress 写回，保证正在瞄准的枪连续。
        if (AimProgressMap.Count >= MaxAimCacheEntries && !AimProgressMap.ContainsKey(key))
        {
            int? evictKey = null;
            foreach (var k in AimProgressMap.Keys)
            {
                if (k != key) { evictKey = k; break; }
            }
            if (evictKey.HasValue) AimProgressMap.Remove(evictKey.Value);
        }
        AimProgressMap[key] = progress;
    }

    /// <summary>
    /// 瞄准进度 → 散布收敛权重（ease-out）。
    /// 线性收敛会让玩家在 1.6s 读条的大半程都处于"很飘"的状态；
    /// ease-out 让前 50% 时间拿到约 75% 的精度，手感更跟手。
    /// </summary>
    public static float GetAimEase(float progress)
    {
        progress = Mathf.Clamp01(progress);
        return 1f - (1f - progress) * (1f - progress);
    }

    /// <summary>获取枪械开镜满精度倍率（×基础 spread）。</summary>
    public static float GetAimedSpreadMult(Item gunItem)
    {
        if (gunItem != null && AimedSpreadMultMap.TryGetValue(gunItem.id, out var m))
            return m;
        return AimedSpreadMultDefault;
    }

    /// <summary>按瞄准进度获取当前散布倍率（不含配件散布乘算，供开火补丁使用）。</summary>
    public static float GetSpreadMultAt(Item gunItem, float progress)
    {
        float unaimed = GetUnaimedSpreadMult(gunItem);
        float aimed = GetAimedSpreadMult(gunItem);
        return Mathf.Lerp(unaimed, aimed, GetAimEase(progress));
    }

    /// <summary>计算开火时的有效散布倍率（供 FireEffectsPatch 使用）。</summary>
    public static float GetEffectiveSpreadMult(Item gunItem)
        => GetSpreadMultAt(gunItem, GetAimProgress(gunItem));

    /// <summary>
    /// 当前实际散布（含配件散布乘算），供准星显示使用。
    /// 与 FireEffectsPatch 的乘法顺序保持一致：基础 spread × 配件倍率 × 瞄准倍率。
    /// </summary>
    public static float GetCurrentSpread(Item gunItem, GunScript? gun)
    {
        if (gunItem == null || gun == null) return 0f;
        float spread = gun.verticalSpread;
        spread *= SuppressorSystem.GetEffectiveStats(gunItem).spreadMult;
        spread *= GetEffectiveSpreadMult(gunItem);
        return Mathf.Max(0f, spread);
    }

    /// <summary>
    /// 获取枪械的腰射（未瞄准）散布倍率，按枪械类型分级。
    /// 机枪/狙击最大，步枪/半自动卡宾其次，冲锋枪再次，手枪/霰弹最小。
    /// </summary>
    public static float GetUnaimedSpreadMult(Item gunItem)
        => GetUnaimedSpreadMult(gunItem, gunItem != null ? gunItem.GetComponent<GunScript>() : null);

    public static float GetUnaimedSpreadMult(Item gunItem, GunScript? gun)
    {
        if (gunItem == null || string.IsNullOrEmpty(gunItem.id)) return UnaimedMultRifle;

        // 用户指定的每枪腰射散布：乘数 = 目标腰射散布 / 枪械基础垂直散布
        if (HipFireSpreadMap.TryGetValue(gunItem.id, out var desiredHipSpread))
        {
            float baseSpread = gun != null && gun.verticalSpread > 0.001f ? gun.verticalSpread : 1f;
            float hipSpread = desiredHipSpread * SuppressorSystem.GetHipFireSpreadMult(gunItem);
            if (hipSpread < baseSpread) hipSpread = baseSpread; // 腰射精度不能超过枪械精度
            return hipSpread / baseSpread;
        }

        string id = gunItem.id;

        // 机枪/狙击枪：腰射散布最大
        if (id == RPDItemSystem.ItemKey
            || id == AXMCItemSystem.ItemKey
            || id == DVL10ItemSystem.ItemKey
            || id == VSSItemSystem.ItemKey)
            return UnaimedMultMachineGun;

        // 冲锋枪
        if (id == UMP45ItemSystem.ItemKey
            || id == P90ItemSystem.ItemKey)
            return UnaimedMultSMG;

        // 手枪/霰弹枪：腰射散布最小
        if (id == USPItemSystem.ItemKey
            || id == Glock17ItemSystem.ItemKey
            || id == DeagleItemSystem.ItemKey
            || id == MP133ItemSystem.ItemKey
            || id == MP153ItemSystem.ItemKey
            || id == AA12ItemSystem.ItemKey)
            return UnaimedMultPistolShotgun;

        // 默认（步枪/半自动卡宾枪：AKM/M4A1/SKS 等）
        return UnaimedMultRifle;
    }

    /// <summary>
    /// 每帧驱动玩家手持枪的瞄准（由 PlayerInputLockPatch.Postfix 调用）。
    /// 直接更新瞄准进度 + 准星视觉，不依赖 MonoBehaviour Update
    /// （枪在手上时 GameObject 可能不 active，Update 不执行）。
    /// 手槽物品变化时立即清除旧枪的瞄准进度：切枪后必须重新开镜，
    /// 避免"按住右键切枪再切回来直接满精度"。
    /// </summary>
    public static void TickPlayerAim(PlayerCamera cam)
    {
        try
        {
            var body = cam != null ? cam.body : null;
            if (body == null) return;

            var handItem = body.GetItem(body.handSlot);
            int handId = handItem != null ? handItem.GetInstanceID() : int.MinValue;

            if (handId != _cachedAimGunId)
            {
                // 旧实现只在手持时调用 UpdateAim，切走/空手后旧枪的进度会冻结在 1.0。
                // 这里在检测到手槽变化时同时清掉旧枪和新枪的进度：
                // - 旧枪：不能把开镜进度带到下一次装备；
                // - 新枪：同一把枪如果有历史残留（例如快速切走再切回），也从 0 开始。
                if (_cachedAimGunId != int.MinValue)
                    AimProgressMap.Remove(_cachedAimGunId);
                AimProgressMap.Remove(handId);
                _cachedAimGunId = handId;
                _cachedAimGun = handItem != null ? handItem.GetComponent<GunScript>() : null;
            }

            GunScript? handGun = _cachedAimGun;
            if (handItem == null || handGun == null)
            {
                // 无手持枪：隐藏准星（丢枪/换背包/空手时）
                AimCrosshair.Hide();
                return;
            }

            // 右键瞄准输入：审查结论 #7，每帧动态读取键位，改键后立即生效。
            bool aiming = Input.GetKey(AimKeyBind);

            // 更新瞄准进度
            UpdateAim(handItem, aiming);

            // 准星视觉（实时跟踪精准度）
            AimCrosshair.SetProgress(GetAimProgress(handItem), handItem);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Aim] TickPlayerAim failed: {ex.Message}");
        }
    }
}

// 注意：瞄准驱动统一由 AimSystem.TickPlayerAim（PlayerInputLockPatch.Postfix）处理，
// 它只针对手持枪，避免多把枪的 MonoBehaviour 竞争全局准星（AimCrosshair 是全局单例）
// 以及双重累积瞄准进度导致速度翻倍的问题。