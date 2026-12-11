using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using CUTarkovWeaponMod.Runtime.Presentation;
using CUTarkovWeaponMod.Core.Rules;
using CUTarkovWeaponMod.Runtime.Invocation;
using UnityEngine;
using UnityEngine.Networking;
using System.Linq;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 消音器系统：读取枪械的 GunAttachmentHolder，应用消音器效果。
///
/// Hexagon AKM 效果（安装后）：
/// - 听力损伤 -65%（loudness × 0.35）
/// - 后坐力 -1.5%（knockBack × 0.985）
/// - 每发耐久损耗 +10%（conditionLossPerShot × 1.10）
/// - 开火音效替换为消音版
///
/// 交互（无容器 UI）：
/// - 安装：把消音器拖到 AKM 上（Body.CombineItems）
/// - 卸下：右键 AKM（useAction）
/// - 存档：GunAttachmentHolder + WeaponItemSaveProvider
/// </summary>
public static class SuppressorSystem
{
    // 效果参数（倍率 / 枪口与弹道偏移 / 消音音效）已全部迁到 Core/Defs/AttachmentDefs，
    // 本文件不再保留手写常量。

    private static AudioClip? _cachedSilencedSound;

    // 倍镜控制器缓存（ScopeZoomPatch 每帧调用 IsMagnifiedSightZoomed，避免每帧 6 次 GetComponent）
    private static int _sightZoomCachedItemId = int.MinValue;
    private static Runtime.Presentation.AttachmentOpticController? _optic;

    public static void InvalidateSightZoomCache(Item gunItem)
    {
        if (gunItem != null && _sightZoomCachedItemId == gunItem.GetInstanceID())
            _sightZoomCachedItemId = int.MinValue;
    }

    // ===== 配件状态查询 =====

    /// <summary>检查枪械是否装有指定配件。</summary>
    public static bool IsAttachmentInstalled(Item? gunItem, string attachmentId)
    {
        if (gunItem == null || string.IsNullOrEmpty(attachmentId)) return false;
        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        return holder != null && holder.attachmentIds.Contains(attachmentId);
    }

    /// <summary>检查枪械是否装有消音器（快捷方式）。</summary>
    public static bool IsSuppressorAttached(Item gunItem)
        => IsAttachmentInstalled(gunItem, "hexagonakm");

    /// <summary>检查枪械是否装有任一改装护木（MOE SL 等）。</summary>
    public static bool IsHandguardInstalled(Item? gunItem)
    {
        if (gunItem == null) return false;
        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
            if (HandguardSlotIds.Contains(id)) return true;
        return false;
    }

    /// <summary>判断是否为霰弹枪（霰弹枪除枪口收束器外，其他精度增益无效）。</summary>
    public static bool IsShotgun(Item gunItem)
    {
        if (gunItem == null) return false;
        return gunItem.id == "mp133" || gunItem.id == "mp153" || gunItem.id == "aa12";
    }

    /// <summary>
    /// 计算枪械配装后的综合属性倍率（供 Shift 展开面板显示）。
    /// 返回 (后坐倍率, 精度倍率, 噪音倍率, 耐久损耗倍率)。
    /// </summary>
    public static (float knockBackMult, float spreadMult, float loudnessMult, float conditionMult) GetEffectiveStats(Item gunItem)
    {
        var holder = gunItem != null ? gunItem.GetComponent<GunAttachmentHolder>() : null;
        if (holder == null || holder.attachmentIds == null) return (1f, 1f, 1f, 1f);
        var stats = Core.Rules.AttachmentRules.Aggregate(holder.attachmentIds);
        return (stats.KnockBack, stats.Spread, stats.Loudness, stats.Condition);
    }

    /// <summary>把单个配件的属性倍率累加到当前倍率上（供已装汇总和悬停属性预览共用）。</summary>
    private static void ApplyAttachmentStatEffects(string id, Item? gunItem, ref float kb, ref float sp, ref float ld, ref float cd)
    {
        if (!Core.Defs.AttachmentDefs.TryGet(id, out var def)) return;
        if (def.HasStockConditionalEffect)
            kb *= HasAnyStock(gunItem) ? def.KnockBackMultWithStock : def.KnockBackMultWithoutStock;
        else kb *= def.KnockBackMult;
        sp *= def.SpreadMult;
        ld *= def.LoudnessMult;
        cd *= def.ConditionLossMult;
    }


    /// <summary>获取单个配件的属性倍率（用于改枪面板悬停预览）。</summary>
    public static (float knockBackMult, float spreadMult, float loudnessMult, float conditionMult) GetAttachmentStatMults(string attachmentId, Item? gun = null)
    {
        float kb = 1f, sp = 1f, ld = 1f, cd = 1f;
        ApplyAttachmentStatEffects(attachmentId, gun, ref kb, ref sp, ref ld, ref cd);
        return (kb, sp, ld, cd);
    }

    /// <summary>
    /// 各配件对腰射散布的乘算系数（用户指定）。
    /// 正收益（更准）为 &lt;1，负收益（更散）为 &gt;1。
    /// 约束：最终腰射散布不会低于枪械基础垂直散布（腰射精度不能超过枪械精度）。
    /// </summary>
    public static float GetHipFireSpreadMult(Item gunItem)
    {
        if (gunItem == null) return 1f;
        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return 1f;

        var baldr = gunItem.GetComponent<BaldrProController>();
        var tbl = gunItem.GetComponent<TblController>();
        bool baldrLaser = baldr != null && (baldr.CurrentMode == BaldrProController.Mode.Laser || baldr.CurrentMode == BaldrProController.Mode.Both);
        bool tblOn = tbl != null && tbl.IsOn;
        return Core.Rules.AttachmentRules.HipFireMultiplier(holder.attachmentIds, baldrLaser, tblOn);
    }

    /// <summary>判断物品是否为可安装的枪械配件。</summary>
    public static bool IsAttachmentItem(Item item)
    {
        if (item == null) return false;
        var tags = item.Stats.GetTags();
        return tags != null && Array.IndexOf(tags, "attachment") >= 0;
    }

    // ===== 战术设备（每把枪同时只能安装一个）=====
    // 战术设备槽位互斥：LAS/TAC 2 与 Klesch-2U 都是装在护木上的手电，不能同时装两把。

    private static readonly HashSet<string> TacticalDeviceIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Tactical), StringComparer.OrdinalIgnoreCase);

    // ===== 护木槽（互斥）=====
    // 占用护木槽的配件：同一把枪只能装一个护木。
    // MOE AKM 与 Hexagon AK 管状护木互斥。

    /// <summary>前握把护木前提的标记值：不是真实配件 id，只表示「需先装任一改装护木」。</summary>
    public const string AnyHandguardPrereq = "any_handguard";

    private static readonly HashSet<string> HandguardSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Handguard), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用护木槽的配件。</summary>
    public static bool IsHandguardItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Handguard, attachmentId);

    /// <summary>判断是否为长枪管专属护木（SMR Mk.16 / 2-15木制 / LVOA-S）。</summary>
    public static bool IsLongBarrelHandguardItem(string attachmentId)
        => Core.Defs.AttachmentDefs.TryGet(attachmentId, out var def) && def.IsLongHandguard;

    /// <summary>枪上是否已装有占用护木槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherHandguard(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (HandguardSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    // ===== 后托槽（互斥）=====
    // 占用后托槽的配件：普通枪托 + 一体式枪托（CQR47 含后托）。同一把枪只能装一个后托。

    private static readonly HashSet<string> StockSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Stock), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用后托槽的配件。</summary>
    public static bool IsStockItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Stock, attachmentId);

    /// <summary>枪上是否已装有占用后托槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherStock(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (StockSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    // ===== 后握把槽（互斥）=====
    // 占用后握把槽的配件：一体式枪托（如 CQR47 握把+后托一体）与独立后握把互斥，
    // 同一把枪只能装一个。

    private static readonly HashSet<string> GripSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Grip), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用后握把槽的配件（一体式枪托 / 独立后握把）。</summary>
    public static bool IsGripSlotItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Grip, attachmentId);

    /// <summary>枪上是否已装有占用后握把槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherGripSlotItem(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (GripSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    // ===== 枪口槽（互斥）=====
    // 占用枪口槽的配件：消音器等。同一把枪只能装一个枪口装置。
    // 未来制作制退器/消焰器等枪口配件时加入此集合。

    private static readonly HashSet<string> MuzzleSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Muzzle), StringComparer.OrdinalIgnoreCase);

    // ===== 弹匣槽（供弹方式切换）=====
    // SKS 默认装 10 发弹仓改件（Direct 弹仓模式）。
    // 卸下弹仓改件后可安装 SKS-A5 弹匣（切换为 Mag 弹匣模式）。
    private static readonly HashSet<string> MagSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Magazine), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用弹匣槽的配件（弹仓改件/可拆卸弹匣）。</summary>
    public static bool IsMagItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Magazine, attachmentId);

    /// <summary>枪上是否已装有占用弹匣槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherMag(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (MagSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    // ===== 枪管槽（互斥）=====
    // 占用枪管槽的配件：加长枪管等。同一把枪只能装一个枪管。
    // 枪口槽与枪管槽分离：后期制作的枪口装置（消音器/制退器等）可同时
    // 安装到普通枪管和加长枪管上。

    private static readonly HashSet<string> BarrelSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Barrel), StringComparer.OrdinalIgnoreCase);

    // ===== 套筒槽（互斥）=====
    // 占用套筒槽的配件：格洛克改装机匣（套筒）。同一把枪只能装一个套筒。

    private static readonly HashSet<string> SlideSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Slide), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用套筒槽的配件。</summary>
    public static bool IsSlideItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Slide, attachmentId);

    /// <summary>枪上是否已装有占用套筒槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherSlide(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (SlideSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    // ===== 基座槽（互斥）=====
    // 占用基座槽的配件：格洛克瞄具基座。同一把枪只能装一个基座。

    private static readonly HashSet<string> BaseSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Base), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用基座槽的配件。</summary>
    public static bool IsBaseItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Base, attachmentId);

    /// <summary>枪上是否已装有占用基座槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherBase(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (BaseSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    // ===== 防尘盖槽（互斥）=====
    // 占用防尘盖槽的配件：导轨防尘盖等。同一把枪只能装一个防尘盖。

    private static readonly HashSet<string> DustCoverSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.DustCover), StringComparer.OrdinalIgnoreCase);

    // ===== 瞄准镜槽（互斥）=====
    // 占用瞄准镜槽的配件：反射式瞄具等。同一把枪只能装一个瞄准镜。

    private static readonly HashSet<string> SightSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Sight), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用瞄准镜槽的配件。</summary>
    public static bool IsSightItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Sight, attachmentId);

    /// <summary>枪上是否已安装瞄准镜配件（用于 AXMC 视野扩展判断）。</summary>
    public static bool IsSightItemInstalled(Item gunItem)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
            if (IsSightItem(id)) return true;
        return false;
    }

    /// <summary>
    /// 判断枪械原厂是否可安装瞄准镜（豁免 PDC 防尘盖前提）。
    /// 集中管理所有"原厂即可装瞄准镜"的枪械，避免逐个硬编码遗漏。
    /// 新枪原厂可装瞄准镜时，只需在此方法加一行。
    /// </summary>
    public static bool IsGunSightExempt(Item? gunItem)
    {
        if (gunItem == null) return false;
        // M4A1：机匣顶部有皮卡汀尼导轨
        if (IsM4Gun(gunItem)) return true;
        // AXMC：机匣顶部有皮卡汀尼导轨
        if (IsAxmcGun(gunItem)) return true;
        // DVL-10：原厂即可安装所有瞄准镜
        if (IsDvl10Gun(gunItem)) return true;
        // UMP45：原厂可安装除 Razor HD / PM II 外的瞄准镜（具体拦截见 IsAttachmentBlockedForUmp）
        if (IsUmpGun(gunItem)) return true;
        // 沙鹰：原厂即可安装白名单瞄准镜（553/MRS/微型速瞄）
        if (IsDeagleGun(gunItem)) return true;
        return false;
    }

    /// <summary>带倍率的倍镜 ID（HHS-1/SpecterDR/Monstr/TA01NSN/RazorHD/PM II）。</summary>
    private static readonly HashSet<string> MagnifiedSightIds = new(Core.Defs.AttachmentDefs.All.Where(d => d.ZoomFactors.Length > 0).Select(d => d.Id), StringComparer.OrdinalIgnoreCase);

    /// <summary>枪上是否已安装带倍率的倍镜（用于 AXMC 视野扩展判断，1x 红点不放大）。</summary>
    public static bool IsMagnifiedSightInstalled(Item gunItem)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
            if (MagnifiedSightIds.Contains(id)) return true;
        return false;
    }

    /// <summary>
    /// 倍镜是否已放大（IsZoomed/Mode>0）。
    /// 用于 AXMC 视野扩展判断：1x 档位（倍镜未放大）不激活视野扩展。
    /// </summary>
    public static bool IsMagnifiedSightZoomed(Item? gunItem)
    {
        if (gunItem == null) return false;

        int itemId = gunItem.GetInstanceID();
        if (itemId != _sightZoomCachedItemId)
        {
            _sightZoomCachedItemId = itemId;
            _optic = gunItem.GetComponent<Runtime.Presentation.AttachmentOpticController>();
        }
        return _optic != null && _optic.IsZoomed;
    }

    /// <summary>枪上是否已装有占用瞄准镜槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherSight(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (SightSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    /// <summary>判断是否为占用防尘盖槽的配件。</summary>
    public static bool IsDustCoverItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.DustCover, attachmentId);

    /// <summary>枪上是否已装有占用防尘盖槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherDustCover(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (DustCoverSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    /// <summary>判断是否为占用枪口槽的配件。</summary>
    public static bool IsMuzzleItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Muzzle, attachmentId);

    /// <summary>判断是否为占用枪管槽的配件。</summary>
    public static bool IsBarrelItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Barrel, attachmentId);

    /// <summary>枪上是否已装有占用枪管槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherBarrel(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (BarrelSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    /// <summary>枪上是否已装有占用枪口槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherMuzzle(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (!MuzzleSlotIds.Contains(id)) continue;
            // WT0032-1 是螺纹转换器：DTK-1 等膛口装置依附于它，不算冲突
            if (string.Equals(id, "wt0032_1", StringComparison.OrdinalIgnoreCase)
                && IsMuzzleDeviceRequiresWt0032(attachmentId))
                continue;
            // TMB 338LM 是消焰器：TSM 338LM 声音抑制器依附于它，不算冲突
            if (string.Equals(id, "tmb338lm", StringComparison.OrdinalIgnoreCase)
                && string.Equals(attachmentId, "tsm338lm", StringComparison.OrdinalIgnoreCase))
                continue;
            return true;
        }
        return false;
    }

    /// <summary>判断是否为战术设备（占用战术设备槽位）。</summary>
    public static bool IsTacticalDevice(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Tactical, attachmentId);

    /// <summary>获取枪上当前已装的战术设备 ID；未装返回 null。</summary>
    public static string? GetInstalledTacticalDevice(Item gunItem)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return null;
        foreach (var id in holder.attachmentIds)
            if (TacticalDeviceIds.Contains(id)) return id;
        return null;
    }

    /// <summary>
    /// 枪上是否已装有战术设备（含同型号，防止重复安装）。
    /// 用于面板禁用按钮与安装拦截。
    /// </summary>
    public static bool HasOtherTacticalDevice(Item gunItem, string attachmentId)
    {
        var installed = GetInstalledTacticalDevice(gunItem);
        return installed != null;
    }

    // ===== 前握把槽（互斥）=====
    // 占用前握把槽的配件：垂直前握把等。同一把枪只能装一个前握把。

    private static readonly HashSet<string> ForegripSlotIds = new(Core.Defs.AttachmentDefs.IdsInSlot(Core.Defs.AttachmentSlot.Foregrip), StringComparer.OrdinalIgnoreCase);

    /// <summary>判断是否为占用前握把槽的配件。</summary>
    public static bool IsForegripItem(string attachmentId)
        => Core.Defs.AttachmentDefs.IsInSlot(Core.Defs.AttachmentSlot.Foregrip, attachmentId);

    // ===== AKM 专属配件 =====
    // 以下配件（护木、后托、后握把、防尘盖）只为 AKM 设计，其他枪械无法安装。
    // 前握把、战术设备、瞄准镜、枪口等为通用配件，不在此列。

    private static readonly HashSet<string> AkmOnlySlotIds = new(StringComparer.OrdinalIgnoreCase);

    static SuppressorSystem()
    {
        foreach (var def in Core.Defs.AttachmentDefs.All)
            if (def.Ownership == "akm") AkmOnlySlotIds.Add(def.Id);
    }

    /// <summary>判断是否为 AKM 专属配件（护木/后托/后握把）。</summary>
    public static bool IsAkmOnlyItem(string attachmentId)
        => Core.Defs.AttachmentDefs.TryGet(attachmentId, out var def) && def.Ownership == "akm";

    /// <summary>判断枪是否为 AKM 系。</summary>
    public static bool IsAkmGun(Item? gunItem)
        => gunItem != null
           && gunItem.id.IndexOf("akm", StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>判断枪是否为 M4A1。</summary>
    public static bool IsM4Gun(Item? gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "m4a1", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// M4A1 是否处于「已装加长枪管但没有护木」状态 —— 此状态下枪械无法开火。
    /// 加长枪管是单枪管（无护木、无导轨），必须安装护木才能正常射击：
    /// 普通护木（MOE SL / Viper / KAC RIS）或长枪管专属护木（SMR Mk.16 / 2-15木制 / LVOA-S）。
    /// </summary>
    public static bool IsLongBarrelWithoutHandguard(Item? gunItem) =>
        Runtime.Simulation.AttachmentSimulation.LongBarrelWithoutHandguard(gunItem);

    /// <summary>判断枪是否为 SKS。</summary>
    public static bool IsSksGun(Item? gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "sks", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断枪是否为 AXMC。</summary>
    public static bool IsAxmcGun(Item gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "axmc", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断枪是否为沙鹰（Desert Eagle）。</summary>
    public static bool IsDeagleGun(Item? gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "deagle", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断枪是否为格洛克（Glock 17）。</summary>
    public static bool IsGlockGun(Item gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "glock17", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断枪是否为 P90。</summary>
    public static bool IsP90Gun(Item? gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "p90", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断枪是否为 UMP45。</summary>
    public static bool IsUmpGun(Item? gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "ump45", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断是否为 P90 专属配件（Attenuator 消音器）。</summary>
    public static bool IsP90OnlyItem(string attachmentId)
        => !string.IsNullOrEmpty(attachmentId)
           && string.Equals(attachmentId, "p90attenuator", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// P90 限制：原厂只能改装枪口（Attenuator 消音器）。
    /// 其他配件（瞄准镜/护木/后托/握把/防尘盖/弹匣槽等）P90 不可装。
    /// </summary>
    public static bool IsAttachmentBlockedForP90(Item? gun, string attachmentId)
    {
        if (!IsP90Gun(gun)) return false;
        // P90 专属枪口消音器直接放行
        if (IsP90OnlyItem(attachmentId)) return false;
        // 其他配件 P90 不可装
        return true;
    }

    /// <summary>判断是否为 UMP 专属配件（B&T OEM .45 ACP UMP 消音器）。</summary>
    public static bool IsUmpOnlyItem(string attachmentId)
        => !string.IsNullOrEmpty(attachmentId)
           && string.Equals(attachmentId, "ump_oem", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// UMP 限制：原厂可安装前握把、枪口（UMP OEM）、战术设备（手电/激光），
    /// 以及除 Razor HD / PM II 之外的瞄准镜。
    /// </summary>
    public static bool IsAttachmentBlockedForUmp(Item? gun, string attachmentId)
    {
        if (!IsUmpGun(gun)) return false;
        // UMP 专属消音器直接放行
        if (IsUmpOnlyItem(attachmentId)) return false;
        // 前握把/战术设备：原厂即可安装
        if (IsForegripItem(attachmentId) || IsTacticalDevice(attachmentId)) return false;
        // 瞄准镜：除 Razor HD 和 PM II 外均可安装
        if (IsSightItem(attachmentId))
            return string.Equals(attachmentId, "razorhd", StringComparison.OrdinalIgnoreCase)
                || string.Equals(attachmentId, "pm2", StringComparison.OrdinalIgnoreCase);
        // 其他枪口/护木/后托/握把/防尘盖/弹匣槽等 UMP 不可装
        return true;
    }

    /// <summary>判断是否为格洛克专属配件（套筒/基座/枪管/枪口）。</summary>
    public static bool IsGlockOnlyItem(string attachmentId)
        => Core.Defs.AttachmentDefs.TryGet(attachmentId, out var def) && def.Ownership == "glock17";

    /// <summary>
    /// 格洛克限制：原厂只可安装战术手电（战术设备）。
    /// 套筒（Viper Cut/PS9）、基座（UM3）、枪管（AW螺纹）可直接安装。
    /// 枪口配件需要先装 AW螺纹枪管。
    /// 瞄准镜需要先装 UM3 基座，且仅白名单（553/MRS/微型速瞄）。
    /// </summary>
    public static bool IsAttachmentBlockedForGlock(Item gun, string attachmentId)
    {
        if (!IsGlockGun(gun)) return false;
        // 格洛克专属配件（套筒/基座/枪管）直接放行
        if (IsGlockOnlyItem(attachmentId))
        {
            // 枪口配件需要先装 AW螺纹枪管
            if (IsMuzzleItem(attachmentId))
                return !IsAttachmentInstalled(gun, "awlw");
            return false;
        }
        // 瞄准镜：需要先装 UM3 基座，且仅白名单（553/MRS/微型速瞄）
        if (IsSightItem(attachmentId))
        {
            if (!IsAttachmentInstalled(gun, "um3")) return true;
            return !IsSightAllowedForUas(attachmentId);
        }
        // 战术设备：原厂即可安装（格洛克原厂只可安装战术手电）
        if (IsTacticalDevice(attachmentId))
            return false;
        // 其他配件（护木/后托/握把/防尘盖/弹匣槽等）格洛克不可装
        return true;
    }

    /// <summary>判断枪是否为 DVL-10。</summary>
    public static bool IsDvl10Gun(Item gunItem)
        => gunItem != null
           && string.Equals(gunItem.id, "dvl10", StringComparison.OrdinalIgnoreCase);

    /// <summary>判断是否为 DVL 专属配件（DVL-10 消音枪管枪口组合）。</summary>
    public static bool IsDvl10OnlyItem(string attachmentId)
        => !string.IsNullOrEmpty(attachmentId)
           && string.Equals(attachmentId, "dvl10_silenced", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// DVL-10 限制：原厂即可安装所有瞄准镜和战术设备，也可安装 M4 系列后握把。
    /// 装了 DVL-10 消音套件后不可安装战术设备（互斥），且装消音套件时挤下已装的战术设备。
    /// </summary>
    public static bool IsAttachmentBlockedForDvl10(Item gun, string attachmentId)
    {
        if (!IsDvl10Gun(gun)) return false;
        // DVL-10 无前握把导轨：不可安装前握把
        if (IsForegripItem(attachmentId)) return true;
        // 装了消音套件后不可安装战术设备（互斥）
        if (IsAttachmentInstalled(gun, "dvl10_silenced")
            && IsTacticalDevice(attachmentId))
            return true;
        return false;
    }

    /// <summary>
    /// 沙鹰限制：原厂即可安装瞄准镜和战术设备。
    /// 瞄准镜只能安装白名单（553全息 / MRS / 微型速瞄），与 UAS 白名单一致。
    /// </summary>
    public static bool IsAttachmentBlockedForDeagle(Item? gun, string attachmentId)
    {
        if (!IsDeagleGun(gun)) return false;
        // 瞄准镜：仅白名单（553/MRS/微型速瞄）
        if (IsSightItem(attachmentId))
            return !IsSightAllowedForUas(attachmentId);
        return false;
    }

    /// <summary>判断是否为 AXMC 专属配件（AC-858 / Hekate DT / TMB 338LM / TSM 338LM / 握把垫）。</summary>
    public static bool IsAxmcOnlyItem(string attachmentId)
        => Core.Defs.AttachmentDefs.TryGet(attachmentId, out var def) && def.Ownership == "axmc";

    /// <summary>
    /// AXMC 限制：原厂即可安装瞄准镜、手电、握把垫、枪口。
    /// TSM 338LM 声音抑制器需要先装 TMB 338LM 膛口制退器（类似 SKS 转接器效果）。
    /// </summary>
    public static bool IsAttachmentBlockedForAxmc(Item gun, string attachmentId)
    {
        if (!IsAxmcGun(gun)) return false;
        // TSM 338LM 需要 TMB 338LM 前提
        if (string.Equals(attachmentId, "tsm338lm", StringComparison.OrdinalIgnoreCase))
            return !IsAttachmentInstalled(gun, "tmb338lm");
        return false;
    }

    /// <summary>判断是否为 SKS 专属配件（UAS / Tapco INTRAFUSE / Hexagon SKS / WT0032-1 / SKS MC / MTU017）。</summary>
    public static bool IsSksOnlyItem(string attachmentId) => Core.Rules.AttachmentRules.IsSksOnly(attachmentId);

    /// <summary>
    /// SKS 原厂限制：原厂 SKS 不可安装护木、瞄准镜、前后握把、手电、枪口装置。
    /// 装了 UAS 套件后可安装手电和瞄准镜（仅 553/MRS/微型速瞄），前握把仍不可装（UAS 无下导轨）。
    /// 装了 Tapco INTRAFUSE 套件后可安装前握把和 M4 系列后托，不可安装手电和瞄准镜。
    /// 装了 WT0032-1 螺纹转换器后可安装枪口装置（DTK-1 等）。
    /// 装了 SKS MC 枪托后无附加安装位（不可安装手电、握把、瞄准镜、护木、M4后托等
    /// 依附于枪托的配件），但枪口装置等不依附于枪托的配件仍可安装。
    /// </summary>
    public static bool IsAttachmentBlockedForSks(Item? gun, string attachmentId)
    {
        if (!IsSksGun(gun)) return false;
        // 已装 UAS / Tapco / WT0032-1 / SKS MC 套件
        bool hasUas = IsAttachmentInstalled(gun, "uas_sks");
        bool hasTapco = IsAttachmentInstalled(gun, "tapco_intrafuse");
        bool hasWt0032 = IsAttachmentInstalled(gun, "wt0032_1");
        bool hasSksMc = IsAttachmentInstalled(gun, "sks_mc");

        // SKS MC 枪托：无附加安装位，拦截依附于枪托的配件
        // （战术设备/前握把/瞄准镜/护木/M4后托），枪口装置等不依附于枪托的配件放行
        if (hasSksMc
            && !string.Equals(attachmentId, "sks_mc", StringComparison.OrdinalIgnoreCase)
            && (IsTacticalDevice(attachmentId)
                || IsForegripItem(attachmentId)
                || IsSightItem(attachmentId)
                || IsHandguardItem(attachmentId)
                || (IsStockItem(attachmentId) && IsM4OnlyItem(attachmentId))))
            return true;

        // MTU017 机匣基座：仅 SKS 原厂/SKS MC/Tapco 可装，UAS 不可装（互斥）
        if (string.Equals(attachmentId, "mtu017", StringComparison.OrdinalIgnoreCase))
            return hasUas; // 装了 UAS 则不可装 MTU017
        // UAS 套件：装了 MTU017 则不可装 UAS（互斥）
        if (string.Equals(attachmentId, "uas_sks", StringComparison.OrdinalIgnoreCase)
            && IsAttachmentInstalled(gun, "mtu017"))
            return true;

        // 瞄准镜：原厂不可装；装了 UAS 后仅白名单（553/MRS/微型速瞄）可装；Tapco 后不可装；
        // 装了 MTU017 后所有瞄准镜可装
        if (IsSightItem(attachmentId))
        {
            if (IsAttachmentInstalled(gun, "mtu017")) return false; // MTU017 解锁所有瞄准镜
            if (!hasUas) return true; // 原厂/Tapco 不可装瞄准镜
            return !IsSightAllowedForUas(attachmentId); // UAS 后仅白名单
        }
        // 手电（战术设备）：原厂不可装；装了 UAS 后可装；Tapco 后不可装
        if (IsTacticalDevice(attachmentId))
            return !hasUas;
        // 前握把：原厂不可装；UAS 无下导轨不可装；装了 Tapco 后可装
        if (IsForegripItem(attachmentId))
            return !hasTapco;
        // M4 系列后托：原厂不可装；装了 Tapco 后可装（Tapco 有缓冲管接口）
        if (IsStockItem(attachmentId) && IsM4OnlyItem(attachmentId))
            return !hasTapco;
        // 枪口装置：Hexagon SKS 直接可装（SKS 专属消音器，无需转换器）；
        // DTK-1 等 AKM 膛口装置需要 WT0032-1（WT0032-1 本身是转换器，安装时不受此限制）
        if (IsMuzzleItem(attachmentId)
            && !string.Equals(attachmentId, "wt0032_1", StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(attachmentId, "hexagon_sks", StringComparison.OrdinalIgnoreCase))
                return false; // Hexagon SKS 直接可装
            return !hasWt0032; // DTK-1 等需要 WT0032-1
        }
        // 护木：原厂不可装（UAS/Tapco 本身是护木，安装时不受此限制，见 AttachToGun 处理）
        if (IsHandguardItem(attachmentId)
            && !string.Equals(attachmentId, "uas_sks", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(attachmentId, "tapco_intrafuse", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    /// <summary>
    /// 判断枪口装置是否需要 WT0032-1 螺纹转换器（DTK-1 等 AKM 膛口装置）。
    /// 排除：WT0032-1 本身、Hexagon SKS（SKS 专属消音器，直接装枪口）。
    /// </summary>
    public static bool IsMuzzleDeviceRequiresWt0032(string attachmentId)
        => IsMuzzleItem(attachmentId)
           && !string.Equals(attachmentId, "wt0032_1", StringComparison.OrdinalIgnoreCase)
           && !string.Equals(attachmentId, "hexagon_sks", StringComparison.OrdinalIgnoreCase);

    /// <summary>UAS 套件允许安装的瞄准镜白名单（553全息 / MRS / 微型速瞄）。</summary>
    public static bool IsSightAllowedForUas(string attachmentId)
    {
        foreach (var s in Core.Rules.AttachmentRules.MicroSightIds)
            if (string.Equals(s, attachmentId, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>
    /// M4A1 初始限制：无法安装战术设备和前握把（原厂护木无下导轨），
    /// 但可直接安装瞄准镜（机匣顶部有皮卡汀尼导轨）。
    /// 装了带 M-LOK 接口的护木（MOE SL/Viper/KAC RIS/SMR/2-15/LVOA-S）后可安装战术设备和前握把。
    /// 注意：2-15木制护木不可安装握把和战术设备（在 AttachToGun 单独拦截）。
    /// </summary>
    public static bool IsAttachmentBlockedForM4(Item? gun, string attachmentId)
    {
        if (!IsM4Gun(gun)) return false;
        // 战术设备（手电/激光）与前握把：装了带 M-LOK 接口的护木后允许
        if (IsTacticalDevice(attachmentId) || IsForegripItem(attachmentId))
        {
            // 2-15木制护木不可安装握把和战术设备
            if (IsAttachmentInstalled(gun, "adarwood"))
                return true;
            return !HasAnyHandguardExceptWasr(gun);
        }
        return false;
    }

    /// <summary>判断是否为 M4 专属配件（MOE SL / Viper / KAC RIS / 长枪管专属护木 / 加长枪管仅 M4 可装）。</summary>
    public static bool IsM4OnlyItem(string attachmentId)
        => Core.Rules.AttachmentRules.IsM4Only(attachmentId);

    /// <summary>枪上是否已装有占用前握把槽的配件（含同型号，防止重复安装）。</summary>
    public static bool HasOtherForegrip(Item gunItem, string attachmentId)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (ForegripSlotIds.Contains(id))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 前握把的安装前提（条件化）：仅 AKM 系枪需要先装改装护木（任一非 WASR 护木），
    /// 其他枪（如 M4A1 等原厂带下导轨）无前提。
    /// WASR 护木特殊：装 WASR 后不可装前握把，故不算满足前提。
    /// 缺前提时只返回标记 <see cref="AnyHandguardPrereq"/>（不是真实配件 id）：
    /// 实际放行的是 HandguardSlotIds 里全部非 WASR 护木，提示按标记统一显示
    /// 「需先安装任一改装护木」，不再枚举 3 个代表 ID（审查 G8）。
    /// </summary>
    public static List<string> GetForegripMissingPrereq(Item? gunItem, string attachmentId)
    {
        var missing = new List<string>();
        if (!IsForegripItem(attachmentId)) return missing;
        if (gunItem == null) return missing;
        // 仅 AKM 系枪需要改装护木
        if (gunItem.id.IndexOf("akm", StringComparison.OrdinalIgnoreCase) < 0) return missing;
        if (!HasAnyHandguardExceptWasr(gunItem)) missing.Add(AnyHandguardPrereq);
        return missing;
    }

    /// <summary>
    /// 判断配件是否为"附属配件"（护木下的手电/激光/前握把）。
    /// 仅这些视为附属配件并分组标示；瞄准镜等虽依赖 PDC，但视为主配件。
    /// </summary>
    public static bool IsDependentAttachment(string attachmentId)
    {
        return IsForegripItem(attachmentId) || IsTacticalDevice(attachmentId);
    }

    /// <summary>
    /// 返回配件 attachmentId 依附的已装主配件 ID（如手电→护木、前握把→护木）。
    /// 若该配件是主配件（不依附任何已装配件）则返回 null。
    /// </summary>
    public static string? GetParentAttachmentId(Item gunItem, string attachmentId)
    {
        if (gunItem == null) return null;
        var holder = gunItem.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return null;

        // 前握把 / 战术设备：依附于已装的非 WASR 护木
        if (IsForegripItem(attachmentId) || IsTacticalDevice(attachmentId))
        {
            foreach (var id in holder.attachmentIds)
            {
                if (HandguardSlotIds.Contains(id)
                    && !string.Equals(id, "wasr", StringComparison.OrdinalIgnoreCase))
                    return id;
            }
            return null;
        }

        // SKS 装了 UAS：白名单瞄准镜依附于 UAS（UAS 自带导轨，替代 PDC 前提）
        if (IsSksGun(gunItem)
            && IsSightItem(attachmentId)
            && IsSightAllowedForUas(attachmentId)
            && holder.attachmentIds.Contains("uas_sks"))
            return "uas_sks";

        // SKS 装了 Tapco：M4 后托依附于 Tapco（Tapco 有缓冲管接口）
        if (IsSksGun(gunItem)
            && IsStockItem(attachmentId)
            && IsM4OnlyItem(attachmentId)
            && holder.attachmentIds.Contains("tapco_intrafuse"))
            return "tapco_intrafuse";

        // SKS 装了 WT0032-1：枪口装置（DTK-1 等）依附于 WT0032-1（螺纹转换器）
        // 排除 Hexagon SKS（SKS 专属消音器，直接装枪口，不依附于转换器）
        if (IsSksGun(gunItem)
            && IsMuzzleDeviceRequiresWt0032(attachmentId)
            && holder.attachmentIds.Contains("wt0032_1"))
            return "wt0032_1";

        // AXMC 装了 TMB 338LM：TSM 338LM 声音抑制器依附于 TMB（类似 SKS 转接器效果）
        if (string.Equals(attachmentId, "tsm338lm", StringComparison.OrdinalIgnoreCase)
            && holder.attachmentIds.Contains("tmb338lm"))
            return "tmb338lm";

        // AND 前提
        var prereqs = ToolSystem.GetPrerequisites(attachmentId);
        if (prereqs != null)
        {
            foreach (var p in prereqs)
                if (holder.attachmentIds.Contains(p)) return p;
        }

        // OR 前提组
        if (ToolSystem.OrPrerequisiteGroups.TryGetValue(attachmentId, out var alts))
        {
            foreach (var a in alts)
                if (holder.attachmentIds.Contains(a)) return a;
        }

        return null;
    }

    /// <summary>枪上是否已装任一护木（排除 WASR，因 WASR 不可装战术设备/前握把）。</summary>
    public static bool HasAnyHandguardExceptWasr(Item? gunItem)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
        {
            if (!HandguardSlotIds.Contains(id)) continue;
            if (string.Equals(id, "wasr", StringComparison.OrdinalIgnoreCase)) continue;
            return true;
        }
        return false;
    }

    /// <summary>枪上是否已装任一护木。</summary>
    public static bool HasAnyHandguard(Item gunItem)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
            if (HandguardSlotIds.Contains(id)) return true;
        return false;
    }

    /// <summary>枪上是否已装任一后托（用于 Tapco INTRAFUSE 动态效果判断）。</summary>
    public static bool HasAnyStock(Item? gunItem)
    {
        var holder = gunItem?.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds == null) return false;
        foreach (var id in holder.attachmentIds)
            if (StockSlotIds.Contains(id)) return true;
        return false;
    }

    // ===== 安装 / 卸下 =====

    /// <summary>把配件安装到枪上（追加到列表末尾）。成功返回 true。</summary>
    public static bool AttachToGun(Item gun, Item attachment, bool dryRun = false)
        => AttachToGun(gun, attachment, dryRun, Invocation.Local());

    /// <summary>
    /// W4：按回调角色执行安装。三种角色都在本进程落地状态；
    /// 表现（音效）只在本机操作者机器上播放，配件镜像只由权威端销毁。
    /// </summary>
    public static bool AttachToGun(Item gun, Item attachment, bool dryRun, InvocationRules.Context ctx)
    {
        try
        {
            InvalidateSightZoomCache(gun);


            var decision = Runtime.Simulation.AttachmentSimulation.Validate(gun, attachment.id);
            if (!decision.Allowed)
            {
                Plugin.Log.LogInfo($"[Attachment] Blocked installing '{attachment.id}' on '{gun.id}': {decision.Reason}.");
                return false;
            }
            Runtime.Simulation.AttachmentSimulation.ApplyAttachDetach(gun, attachment.id, dryRun, ctx);
            if (dryRun) return true;

            var holder = gun.GetComponent<GunAttachmentHolder>();
            if (holder == null) holder = gun.gameObject.AddComponent<GunAttachmentHolder>();

            holder.attachmentIds.Add(attachment.id);

            // ===== SKS 供弹方式切换 =====
            // 核心规则：只要配件栏没有 10 发弹仓改件，枪械就是 Mag 模式。
            // 安装 SKS-A5 弹匣：直接切 Mag 模式（无需级联卸弹仓，卸弹仓本身已切 Mag）
            if (string.Equals(attachment.id, "sks_a5_mag", StringComparison.OrdinalIgnoreCase))
            {
                var gunScript = gun.GetComponent<GunScript>();
                if (gunScript != null)
                {
                    gunScript.feedType = GunScript.FeedType.Mag;
                    gunScript.magCapacity = Core.Defs.AmmoBoxLookup.SksA5MagCapacity;
                    gunScript.roundsInMag = 0;
                    Plugin.Log.LogInfo($"[SKS-A5] Installed: switched to Mag mode, magCapacity={Core.Defs.AmmoBoxLookup.SksA5MagCapacity}.");
                }
                GunVisualComposer.Rebuild(gun); // 刷新为 SKS-A5 弹匣贴图
            }
            // SKS 10 发弹仓改件：安装时切换为弹仓模式（Direct）
            // （守卫已在上方 holder.attachmentIds.Add 之前处理，此处只做模式切换）
            else if (string.Equals(attachment.id, "sks_integral_mag", StringComparison.OrdinalIgnoreCase))
            {
                var gunScript = gun.GetComponent<GunScript>();
                if (gunScript != null)
                {
                    gunScript.feedType = GunScript.FeedType.Direct;
                    gunScript.magCapacity = Core.Defs.AmmoBoxLookup.SksBaseCapacity;
                    gunScript.roundsInMag = 0;
                    Plugin.Log.LogInfo($"[SKS Integral] Installed: switched to Direct mode, magCapacity={Core.Defs.AmmoBoxLookup.SksBaseCapacity}.");
                }
                GunVisualComposer.Rebuild(gun); // 刷新为带弹仓贴图
            }

            if (Core.Defs.AttachmentDefs.TryGet(attachment.id, out var attachedDef) && attachedDef.SmallBattery)
            {
                // 物品销毁前保存剩余电量；没有电池的配件不能凭空补电。
                float charge = attachment.battery == null ? 0f : attachment.condition;
                if (attachment.battery == null) holder.noBatteryAttachments.Add(attachment.id);
                else holder.noBatteryAttachments.Remove(attachment.id);
                switch (attachment.id)
                {
                    case "lastac2": holder.lasTacCharge = charge; break;
                    case "klesch2u": holder.kleschCharge = charge; break;
                    case "baldrpro": holder.baldrCharge = charge; break;
                    case "tbl": holder.tblCharge = charge; break;
                }
            }
            if (attachment.id == "lastac2") LasTac2Controller.Attach(gun, holder.lasTacCharge);
            else if (attachment.id == "klesch2u") Klesch2UController.Attach(gun);
            else if (attachment.id == "baldrpro") BaldrProController.Attach(gun);
            else if (attachment.id == "tbl") TblController.Attach(gun);
            else if (Core.Defs.AttachmentDefs.HasZoom(attachment.id))
                AttachmentOpticController.Attach(gun, attachment.id);

            // 表现只在本机操作者机器上播放：主机代客机执行时不得替客机出声（W4）。
            if (ctx.PlaysPresentation) Sound.Play("combine", gun.transform.position);
            Plugin.Log.LogInfo($"[Attachment] Attached '{attachment.id}' to '{gun.id}' ({holder.attachmentIds.Count} total).");

            var gsForSync = gun.GetComponent<GunScript>();
            int syncFt = gsForSync != null ? (int)gsForSync.feedType : 0;
            int syncMc = gsForSync != null ? gsForSync.magCapacity : 0;
            int syncRm = gsForSync != null ? gsForSync.roundsInMag : 0;

            // 客户端：把安装作为请求发给主机，主机执行后复制回来。
            // attachmentIds 是自定义组件字段，Together 不同步，必须显式上报。
            if (ctx.SendsRequest)
            {
                if (!WeaponMpSync.ReportAttachInstall(gun, attachment.id, attachment, syncFt, syncMc, syncRm))
                    Plugin.Log.LogWarning($"[Attachment] Attach report failed for '{attachment.id}' on '{gun.id}'; host state will not match.");
            }
            // 权威端：执行后把自定义状态广播给其他客户端。
            else if (ctx.Broadcasts)
            {
                WeaponMpSync.BroadcastAttachInstall(gun, attachment.id, syncFt, syncMc, syncRm);
            }

            // 配件镜像只由权威端销毁：客户端留着物品，由主机的销毁经 Together 同步回来。
            if (ctx.DestroysItems)
            {
                // 先把配件移出背包槽位（SetParent 立即生效，背包 UI 不再残留），再延迟销毁。
                // 若配件在玩家槽位中，setParent 到枪下后 childCount 立即清零。
                try { attachment.transform.SetParent(gun.transform, false); }
                catch (Exception ex) { Plugin.Log.LogWarning($"[Attachment] SetParent failed: {ex.Message}"); }
                UnityEngine.Object.Destroy(attachment.gameObject);
            }

            // 失效瞄准时间缓存（配件变化影响瞄准速度）。
            // 瞄准驱动由 AimSystem.TickPlayerAim（PlayerInputLockPatch.Postfix）统一处理。
            AimSystem.InvalidateAimTimeCache(gun);

            UpdateSuppressorVisual(gun);
            UpdateHandguardVisual(gun);
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Attachment] AttachToGun failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 从枪上卸下最后安装的配件（LIFO），生成到玩家面前。
    /// 会级联卸下依赖它的附属配件（如卸下护木时同时卸下 LAS/TAC 2）。
    /// 有配件被卸下返回 true；无配件返回 false（调用方走原版动作）。
    /// </summary>
    public static bool TryDetachFromGun(Item gun)
    {
        var holder = gun.GetComponent<GunAttachmentHolder>();
        if (holder == null || holder.attachmentIds.Count == 0) return false;

        var id = holder.attachmentIds[holder.attachmentIds.Count - 1];
        DetachCascade(gun, id);
        return true;
    }

    /// <summary>
    /// 级联卸下：先卸下所有依赖 attachmentId 的已装附属配件（如手电依赖护木），再卸下 attachmentId 本身。
    /// </summary>
    public static void DetachCascade(Item gun, string attachmentId)
        => DetachCascade(gun, attachmentId, Invocation.Local());

    /// <summary>W4：按回调角色级联卸下（角色上下文一路传到每个 DetachSingle）。</summary>
    public static void DetachCascade(Item gun, string attachmentId, InvocationRules.Context ctx)
    {
        try
        {
            var holder = gun.GetComponent<GunAttachmentHolder>();
            if (holder == null) return;

            // 收集依赖 attachmentId 且已装的配件（附属配件）
            var dependents = Runtime.Simulation.AttachmentSimulation.Dependents(gun, attachmentId);

            // 先卸附属，再卸自身
            foreach (var dep in dependents)
                DetachSingle(gun, dep, ctx);
            DetachSingle(gun, attachmentId, ctx);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Attachment] DetachCascade failed: {ex.Message}");
        }
    }

    /// <summary>
    /// 生成卸下的配件物品。
    /// 多人客户端返回 null（不本地创建）：服务器创建后 KrokMP 会同步回来，
    /// 本地创建会产生重复物品（客户端 Utils.Create 不注册网络同步）。
    /// 调用方已有 if (spawned != null) 守卫，返回 null 时自动跳过电量写回等后续逻辑。
    /// </summary>
    private static GameObject? SpawnDetachedAttachment(string id, Vector2 spawnPos, bool skipCreate)
    {
        if (skipCreate) return null;
        return Utils.Create(id, spawnPos, 0f);
    }

    /// <summary>
    /// 从枪上卸下指定配件（从列表移除该项），生成到玩家面前。
    /// 统一处理 LAS/TAC 2 的电量保存、灯光关闭、控制器移除。
    /// </summary>
    public static void DetachSingle(Item gun, string id)
        => DetachSingle(gun, id, Invocation.Local());

    /// <summary>W4：按回调角色卸下单个配件（见 InvocationRules）。</summary>
    public static void DetachSingle(Item gun, string id, InvocationRules.Context ctx)
    {
        try
        {
            InvalidateSightZoomCache(gun);
            var holder = gun.GetComponent<GunAttachmentHolder>();
            if (holder == null || !holder.attachmentIds.Contains(id)) return;
            // 电量快照（战术手电）：必须在下方把 holder.lasTacCharge 等重置之前捕获，
            // 客户端据此上报真实电量 / 电池状态（旧实现上报 0f/false，审计 R7）。
            float syncCharge = 0f;
            bool syncHadBattery = false;
            if (id == "lastac2") syncCharge = holder.lasTacCharge;
            else if (id == "klesch2u") syncCharge = holder.kleschCharge;
            else if (id == "baldrpro") syncCharge = holder.baldrCharge;
            else if (id == "tbl") syncCharge = holder.tblCharge;
            syncHadBattery = !holder.noBatteryAttachments.Contains(id);

            // 状态在本进程落地：本地预测 / 权威执行 / 远端重放三端必须一致。
            holder.attachmentIds.Remove(id);

            var body = gun.GetComponentInParent<Body>() ?? PlayerCamera.main?.body;
            var spawnPos = body != null
                ? (Vector2)body.transform.position + UnityEngine.Random.insideUnitCircle * 1.2f
                : (Vector2)gun.transform.position;

            // 世界物品只由权威端创建；客户端等主机创建后经 Together 同步回来（避免重复物品）。
            bool skipCreate = !ctx.CreatesWorldItems;

            // ===== SKS 供弹方式切换 =====
            // 核心规则：只要配件栏没有 10 发弹仓改件，枪械就是 Mag 模式。
            // 卸下 SKS-A5 弹匣：恢复默认 10 发弹仓改件，切回 Direct 模式
            if (string.Equals(id, "sks_a5_mag", StringComparison.OrdinalIgnoreCase))
            {
                var gunScript = gun.GetComponent<GunScript>();
                if (gunScript != null)
                {
                    gunScript.feedType = GunScript.FeedType.Direct;
                    gunScript.magCapacity = Core.Defs.AmmoBoxLookup.SksBaseCapacity;
                    gunScript.roundsInMag = 0;
                    Plugin.Log.LogInfo($"[SKS-A5] Detached: switched back to Direct mode, magCapacity={Core.Defs.AmmoBoxLookup.SksBaseCapacity}.");
                }
                // 恢复默认 10 发弹仓改件（重新加入 holder，改枪面板左栏重新显示）
                if (holder != null && !holder.attachmentIds.Contains("sks_integral_mag"))
                    holder.attachmentIds.Add("sks_integral_mag");
                GunVisualComposer.Rebuild(gun); // 刷新为带弹仓贴图
            }
            // 卸下 10 发弹仓改件：枪械自动切换为 Mag 模式（此时可直接安装弹匣）
            else if (string.Equals(id, "sks_integral_mag", StringComparison.OrdinalIgnoreCase))
            {
                var gunScript = gun.GetComponent<GunScript>();
                if (gunScript != null)
                {
                    gunScript.feedType = GunScript.FeedType.Mag;
                    gunScript.magCapacity = Core.Defs.AmmoBoxLookup.SksA5MagCapacity;
                    gunScript.roundsInMag = 0;
                    Plugin.Log.LogInfo($"[SKS Integral] Detached: switched to Mag mode, magCapacity={Core.Defs.AmmoBoxLookup.SksA5MagCapacity}.");
                }
                GunVisualComposer.Rebuild(gun); // 刷新为无弹匣贴图（sksmagout）
            }

            // 战术设备：先保存电量，再关闭表现；物品创建后延迟写回电量，覆盖生成器的满电默认值。
            if (holder != null && Core.Defs.AttachmentDefs.TryGet(id, out var detachedDef) && detachedDef.SmallBattery)
            {
                float savedCharge = Mathf.Max(0.01f, syncCharge);
                var spawned = SpawnDetachedAttachment(id, spawnPos, skipCreate);
                if (spawned != null)
                {
                    var setter = spawned.AddComponent<TacticalLightDetachedCharge>();
                    setter.lightId = id;
                    setter.charge = savedCharge;
                    setter.hadBattery = syncHadBattery;
                }
                if (id == "lastac2")
                {
                    var ctrl = gun.GetComponent<LasTac2Controller>();
                    if (ctrl != null) ctrl.Shutdown();
                    holder.lasTacCharge = 0f;
                }
                else if (id == "klesch2u")
                {
                    var ctrl = gun.GetComponent<Klesch2UController>();
                    if (ctrl != null) ctrl.Shutdown();
                    holder.kleschCharge = 0f;
                }
                else if (id == "baldrpro")
                {
                    var ctrl = gun.GetComponent<BaldrProController>();
                    if (ctrl != null) ctrl.Shutdown();
                    holder.baldrCharge = 0f;
                }
                else if (id == "tbl")
                {
                    var ctrl = gun.GetComponent<TblController>();
                    if (ctrl != null) ctrl.Shutdown();
                    holder.tblCharge = 0f;
                }
            }
            else
            {
                SpawnDetachedAttachment(id, spawnPos, skipCreate);
                if (Core.Defs.AttachmentDefs.HasZoom(id))
                {
                    var ctrl = gun.GetComponent<AttachmentOpticController>();
                    if (ctrl != null) UnityEngine.Object.Destroy(ctrl);
                }
            }

            // 多人客户端：上报服务器（服务器端移除 attachmentIds、创建配件物品、
            // 应用 SKS 供弹状态；物品通过 KrokMP 同步回到本客户端）。
            if (ctx.SendsRequest)
            {
                var gsForSync = gun.GetComponent<GunScript>();
                WeaponMpSync.ReportAttachDetach(
                    gun, id,
                    syncCharge, syncHadBattery,
                    gsForSync != null ? (int)gsForSync.feedType : 0,
                    gsForSync != null ? gsForSync.magCapacity : 0,
                    gsForSync != null ? gsForSync.roundsInMag : 0,
                    spawnPos);
            }
            // 多人主机：本地就是权威，把自定义 attachmentIds 变更广播给客户端。
            else if (ctx.Broadcasts)
            {
                var gsForSync = gun.GetComponent<GunScript>();
                WeaponMpSync.BroadcastAttachDetach(
                    gun, id,
                    gsForSync != null ? (int)gsForSync.feedType : 0,
                    gsForSync != null ? gsForSync.magCapacity : 0,
                    gsForSync != null ? gsForSync.roundsInMag : 0);
            }
            // 表现只在本机操作者机器上播放（主机代客机执行时不得出声）。
            if (ctx.PlaysPresentation) Sound.Play("drop", gun.transform.position);
            Plugin.Log.LogInfo($"[Attachment] Detached '{id}' from '{gun.id}' ({holder!.attachmentIds.Count} left).");
            // 失效瞄准时间缓存（配件变化影响瞄准速度）
            AimSystem.InvalidateAimTimeCache(gun);
            UpdateSuppressorVisual(gun);
            UpdateHandguardVisual(gun);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Attachment] DetachSingle failed: {ex.Message}");
        }
    }

    // ===== 拖拽安装已废除 =====
    // 配件安装/卸下只能通过改枪面板（G 键）进行。
    // 若把配件拖到枪上，将走原版 CanCombine 逻辑（attachment tag 不会被原版识别为可组合项），
    // 不会发生安装，符合预期。

    // ===== M4 加长枪管（无护木）扳机拦截 =====

    /// <summary>
    /// M4A1 处于「已装加长枪管但未装护木」状态时的扳机拦截。
    ///
    /// 在 GunScript.Update 之前直接吞掉这次扳机（triggerPressed=false），
    /// 使枪械既不出声、也不调用 Fire()，同时在枪械 UI 上给玩家一条提示，
    /// 说明需要先安装护木。
    ///
    /// 为什么必须在 Update 层拦截（只拦 Fire() 是不够的）：
    /// 只拦 Fire() 时膛内那发实弹会一直留在膛内，玩家拉栓退弹时会退出一发**实弹**
    /// （带初速飞出、可造成撞击伤害），看起来就像"枪还是打出去了，而且没消耗弹匣弹药"，
    /// 因此需要从扳机层完全拦掉开火路径（扳机声/火光/弹道/后坐/耐久损耗）。
    /// </summary>
    [HarmonyPatch(typeof(GunScript), nameof(GunScript.Update))]
    public static class M4LongBarrelTriggerBlockPatch
    {
        /// <summary>提示显示节流（按住扳机时不重复刷新提示）。</summary>
        private static float _lastHintTime = -99f;

        /// <summary>这把枪是否握在本机玩家手里（Together 重放远端开火时为 false）。</summary>
        private static bool IsLocallyHeldGun(GunScript gun)
        {
            try
            {
                var localBody = PlayerCamera.main?.body;
                if (localBody == null) return false;
                var holder = Runtime.Compat.TogetherGunTracker.GetHolderBody(gun);
                // 没有 tracker（单机 / tracker 尚未扫描）时按本机处理；读失败时宁可拦截。
                return holder == null || holder == localBody;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogDebug($"[SuppressorSystem.M4LongBarrelTriggerBlockPatch] IsLocallyHeldGun ignored: {ex.Message}");
                return true;
            }
        }

        [HarmonyPrefix]
        public static void Prefix(GunScript __instance)
        {
            try
            {
                if (__instance == null || !__instance.triggerPressed) return;
                // 只拦本机玩家手里的枪：Together 重放远端玩家开火时同样走 GunScript.Update，
                // 吞掉重放并在重放机器上弹提示是错的（W4）。
                if (!IsLocallyHeldGun(__instance)) return;

                var gunItem = __instance.GetComponent<Item>();
                if (!IsLongBarrelWithoutHandguard(gunItem)) return;

                // 吞掉这次扳机：原版 Update 不会播放扳机音效，也不会调用 Fire()
                __instance.triggerPressed = false;

                float now = Time.time;
                if (now - _lastHintTime < 1.5f) return;
                _lastHintTime = now;
                Hhs1ZoomUiPatch.ShowHint(
                    WModLoc.Tr("wm.hud.need_handguard", "需先安装护木才能开火"));
            }
            catch (Exception ex)
            {
                // 禁止空 catch，失败必须留痕。
                Plugin.Log?.LogDebug($"[SuppressorSystem.M4LongBarrelTriggerBlockPatch] Prefix ignored: {ex.Message}");
            }
        }
    }

    // ===== 开火效果 =====

    [HarmonyPatch(typeof(GunScript), nameof(GunScript.Fire))]
    public static class FireEffectsPatch
    {
        /// <summary>
        /// 卡壳判定时机标志：仅在 Fire() 开火时判定卡壳。
        /// 原版 JamChance() 被 3 个时机调用（Fire 开火 / Update 抛壳 / Update 上膛），
        /// 每发子弹触发 3 次独立判定，导致实际卡壳率 ≈ 1-(1-p)^3，远高于单次概率。
        /// 此标志让 JamChancePatch 只在 Fire 时机返回真实概率，抛壳/上膛返回 0，
        /// 使每发子弹恰好判定一次，卡壳率符合预期。
        /// </summary>
        public static bool InFire;

        public sealed class State
        {
            public bool active;                 // 是否有任一配件效果生效
            public bool loudnessChanged;
            public float loudness;
            public bool knockBackChanged;
            public float knockBack;
            public bool conditionChanged;
            public float conditionLossPerShot;
            public bool fireSoundChanged;
            public AudioClip? fireSound;
            public ParticleSystem? muzzleParticle;
            public bool muzzleWasEmitting;
            public Vector3? muzzleOriginal;   // 加长枪管时火光位置临时偏移，用于恢复
            public Vector3? barrelOriginal;   // 装消音器/加长枪管时弹道起点临时偏移，用于恢复
            public bool spreadChanged;
            public float verticalSpread;
            public bool damageChanged;
            public float animalDamage;
            public float burstGunAngleDelta; // 连发枪口垂直偏移（Postfix 覆盖应用）
        }

        // ===== 连发偶尔向下（垂直方向）=====
        // 连续射击时枪口正常向上仰（原版后座），但连发一段时间后会**偶尔**向下抖一下，
        // 扰乱玩家的压枪节奏：玩家以为在向上压，枪却突然向下，压过头。
        // 规则：
        //   - 前 6 发完全正常（原版后座，无偏移）
        //   - 第 7 发起，每发有概率触发一次向下偏移（偶尔，不是每发）
        //   - 只作用于垂直方向（gunangle），不影响水平后坐力
        //   - 仅全自动（FiringMode.Auto）枪械生效，半自动/泵动不受影响
        //   - 松开扳机（超过重置间隔）后连发计数归零
        private const float BurstResetInterval = 0.4f;   // 超过 0.4s 未开火视为新的一轮
        private const float BurstDownRatio = 1.6f;       // 向下偏移幅度 = 枪械后坐力(knockBack) × 此比例
        private const int BurstStartCount = 6;           // 前 6 发正常后座
        private const float BurstDownChance = 0.46f;     // 第 7 发起每发 46% 概率触发一次向下

        private sealed class BurstState
        {
            public int count;
            public float lastFireTime;
        }

        private static readonly Dictionary<int, BurstState> BurstStates = new();
        private static int _burstPruneCounter;

        /// <summary>
        /// 计算当前连发枪口垂直偏移量（0 = 正常后座；负 = 向下抖动），
        /// 并更新连发计数。前 6 发正常，第 7 发起偶尔向下。
        /// 返回偏移量供 Prefix 存到 State。
        /// </summary>
        private static float CalculateBurstGunAngleDelta(Item gunItem, GunScript gun)
        {
            if (gunItem == null) return 0f;
            // 仅全自动生效（半自动/泵动不受影响）
            if (gun == null || gun.firingMode != GunScript.FiringMode.Auto) return 0f;

            int id = gunItem.GetInstanceID();
            float now = Time.time;

            // 定期清理超过 10 秒未开火的连发状态，避免实例 ID 积累
            if ((++_burstPruneCounter % 600) == 0 && BurstStates.Count > 0)
            {
                var dead = new List<int>();
                foreach (var kv in BurstStates)
                    if (now - kv.Value.lastFireTime > 10f) dead.Add(kv.Key);
                foreach (var key in dead) BurstStates.Remove(key);
            }

            if (!BurstStates.TryGetValue(id, out var st))
            {
                st = new BurstState();
                BurstStates[id] = st;
            }

            // 超过重置间隔：视为新的一轮，从第 1 发重新计
            if (now - st.lastFireTime > BurstResetInterval)
                st.count = 0;

            st.lastFireTime = now;
            st.count++;

            // 前 6 发正常后座，无偏移
            if (st.count <= BurstStartCount) return 0f;

            // 第 7 发起：每发 46% 概率触发一次向下抖动
            // 向下幅度与枪械后坐力数据关联：幅度 = knockBack × BurstDownRatio
            // （后坐力大的枪向下幅度也大，保持相对强度一致）
            if (UnityEngine.Random.value < BurstDownChance)
                return -gun.knockBack * BurstDownRatio;

            return 0f;
        }

        /// <summary>
        /// 获取 GunScript 对应的玩家 body（GunScript.body => PlayerCamera.main.body）。
        /// </summary>
        private static Body? GetGunBody(GunScript gun)
        {
            if (gun == null) return null;
            try
            {
                // 联机下 Together 会在本机重放别人的射击，那时 PlayerCamera.main.body 不是开枪的人。
                // 优先用 tracker 记录的持枪 Body（Together 在 Fire 前扫描解析）。
                var holder = Runtime.Compat.TogetherGunTracker.GetHolderBody(gun);
                if (holder != null) return holder;
                return PlayerCamera.main?.body;
            }
            catch { return null; }
        }

        /// <summary>上次打印"加长枪管无护木无法开火"日志的时间（避免刷屏）。</summary>
        private static float _lastLongBarrelBlockLogTime = -99f;

        [HarmonyPrefix]
        public static bool Prefix(GunScript __instance, bool suicide, out State __state)
        {
            __state = new State();
            // 标记当前处于 Fire() 时机：JamChancePatch 只在此时返回真实卡壳概率
            InFire = true;
            try
            {
                var gunItem = __instance.GetComponent<Item>();
                if (gunItem == null) return true;

                // 缓存 holder 一次：本方法有几十个 IsAttachmentInstalled 调用，
                // 每个都 GetComponent<GunAttachmentHolder>()。开火是热路径，统一改走 HasAttachment()。
                var holder = gunItem.GetComponent<GunAttachmentHolder>();

                // 后坐力兜底必须在配件倍率之前：倍率是在本方法里临时乘上去的。
                Runtime.Simulation.GunConfiguration.EnsureKnockBack(gunItem, __instance);

                if (!suicide && IsLongBarrelWithoutHandguard(gunItem))
                {
                    if (Time.time - _lastLongBarrelBlockLogTime > 1f)
                    {
                        _lastLongBarrelBlockLogTime = Time.time;
                        Plugin.Log.LogInfo("[M4LongBarrel] Cannot fire: long barrel installed but no handguard.");
                    }
                    return false;
                }

                bool shotgun = IsShotgun(gunItem);
                ApplyFirePlan(__instance, gunItem, shotgun, __state);

                // ===== 连发枪口上下交替（垂直方向）=====
                // 连发时枪口不只是向上仰，还会时不时向下（交替方向），扰乱压枪节奏。
                // 只计算偏移量存到 __state，由 Postfix 在 Fire 之后覆盖 gunangle，
                // 避免被原版 Fire 的 gunangle += knockBack*8 抵消。
                // 必须设置 active=true，否则 Postfix 会因 !active 提前返回，连发偏移不生效。
                __state.burstGunAngleDelta = CalculateBurstGunAngleDelta(gunItem, __instance);
                if (__state.burstGunAngleDelta != 0f)
                    __state.active = true;

                // 正式版每帧把持枪朝向覆写成瞄准角，原版 gunangle 的上抬看不到：
                // 按同一幅度把自己的上抬量记到枪上，由 Body.HandleVisuals 后置叠加到 transform。
                // 此时 knockBack 已含配件倍率；连发偶尔向下的偏移一并计入。
                if (!suicide)
                {
                    Runtime.Presentation.GunRecoilKick.AddKick(gunItem,
                        __instance.knockBack * Runtime.Presentation.GunRecoilKick.KickDegreesPerKnockBack
                        + __state.burstGunAngleDelta);
                }
            }
            catch (Exception ex)
            {
                // 禁止空 catch，失败必须留痕。
                Plugin.Log?.LogDebug($"[SuppressorSystem.FireEffectsPatch] Prefix ignored: {ex.Message}");
            }
            return true;
        }

        private static void ApplyFirePlan(GunScript gun, Item gunItem, bool shotgun, State state)
        {
            var holder = gunItem.GetComponent<GunAttachmentHolder>();
            var plan = Core.Rules.AttachmentRules.BuildFirePlan(holder?.attachmentIds ?? new List<string>(), shotgun);
            if (plan.Present) state.active = true;
            // 瞄准进度 → 散布倍率（v2 行为；W3 抽取 FirePlan 时遗漏，审计 B1）。
            // 必须在配件倍率之前乘算，与 AimSystem.GetCurrentSpread 的顺序一致。
            float aimMult = AimSystem.GetEffectiveSpreadMult(gunItem);
            if (aimMult != 1f)
            {
                if (!state.spreadChanged) { state.verticalSpread = gun.verticalSpread; state.spreadChanged = true; }
                gun.verticalSpread *= aimMult;
            }
            if (plan.KnockBack != 1f)
            {
                if (!state.knockBackChanged) { state.knockBack = gun.knockBack; state.knockBackChanged = true; }
                gun.knockBack *= plan.KnockBack;
            }
            if (!shotgun && plan.Spread != 1f)
            {
                if (!state.spreadChanged) { state.verticalSpread = gun.verticalSpread; state.spreadChanged = true; }
                gun.verticalSpread *= plan.Spread;
            }
            if (plan.Loudness != 1f)
            {
                if (!state.loudnessChanged) { state.loudness = gun.loudness; state.loudnessChanged = true; }
                gun.loudness *= plan.Loudness;
            }
            if (plan.ConditionLoss != 1f)
            {
                if (!state.conditionChanged) { state.conditionLossPerShot = gun.conditionLossPerShot; state.conditionChanged = true; }
                gun.conditionLossPerShot *= plan.ConditionLoss;
            }
            if (plan.DamageAdd != 0f)
            {
                if (!state.damageChanged) { state.animalDamage = gun.animalDamage; state.damageChanged = true; }
                gun.animalDamage += plan.DamageAdd;
            }
            if (!string.IsNullOrEmpty(plan.SilencedSound))
            {
                if (!state.fireSoundChanged) { state.fireSound = gun.fireSound; state.fireSoundChanged = true; }
                var sound = plan.UsesGenericSilencedSound ? GetSilencedSoundForGun(gunItem) : AudioClipCache.Get(
                    Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath,
                        "Framework", "Assets", plan.SilencedSound.Replace('/', Path.DirectorySeparatorChar)));
                if (sound != null) gun.fireSound = sound;
            }
            if (gun.muzzleParticle != null && (plan.HideMuzzle || plan.MuzzleDelta != 0f))
            {
                state.muzzleParticle = gun.muzzleParticle;
                state.muzzleWasEmitting = gun.muzzleParticle.emission.enabled;
                if (plan.MuzzleDelta != 0f)
                {
                    state.muzzleOriginal = gun.muzzleParticle.transform.localPosition;
                    gun.muzzleParticle.transform.localPosition += new Vector3(plan.MuzzleDelta, 0f, 0f);
                }
                if (plan.HideMuzzle) gun.muzzleParticle.gameObject.SetActive(false);
            }
            if (gun.barrel != null && plan.BarrelDelta != 0f)
            {
                if (!state.barrelOriginal.HasValue || plan.LegacyBarrelRestoreOverwrite)
                    state.barrelOriginal = gun.barrel.localPosition;
                gun.barrel.localPosition += new Vector3(plan.BarrelDelta, 0f, 0f);
            }
        }

        [HarmonyFinalizer]
        public static void RestoreAfterFire(GunScript __instance, State __state)
        {
            // 清除 Fire 时机标志（必须在 early return 之前，确保每次 Fire 后都复位）
            InFire = false;
            if (__state == null || !__state.active) return;
            try
            {
                if (__state.loudnessChanged) __instance.loudness = __state.loudness;
                if (__state.knockBackChanged) __instance.knockBack = __state.knockBack;
                if (__state.conditionChanged) __instance.conditionLossPerShot = __state.conditionLossPerShot;
                if (__state.fireSoundChanged) __instance.fireSound = __state.fireSound;
                if (__state.spreadChanged) __instance.verticalSpread = __state.verticalSpread;
                if (__state.damageChanged) __instance.animalDamage = __state.animalDamage;

                // 恢复枪口火光
                if (__state.muzzleParticle != null)
                {
                    __state.muzzleParticle.gameObject.SetActive(true);
                    var emission = __state.muzzleParticle.emission;
                    emission.enabled = __state.muzzleWasEmitting;
                    // 恢复火光位置（加长枪管时被往右挪）
                    if (__state.muzzleOriginal.HasValue)
                        __state.muzzleParticle.transform.localPosition = __state.muzzleOriginal.Value;
                }

                // 恢复弹道起点
                if (__state.barrelOriginal.HasValue && __instance.barrel != null)
                    __instance.barrel.localPosition = __state.barrelOriginal.Value;

                // ===== 连发枪口上下交替（覆盖应用）=====
                // 在 Fire 之后覆盖 gunangle，让向下偏移真正生效（不被原版上抬抵消）。
                if (__state.burstGunAngleDelta != 0f)
                {
                    var gunBody = GetGunBody(__instance);
                    if (gunBody != null && gunBody.armsAnimator != null)
                    {
                        float current = gunBody.armsAnimator.GetFloat("gunangle");
                        gunBody.armsAnimator.SetFloat("gunangle", current + __state.burstGunAngleDelta);
                    }
                }
            }
            catch (Exception ex)
            {
                // 禁止空 catch，失败必须留痕。
                Plugin.Log?.LogDebug($"[SuppressorSystem.FireEffectsPatch] RestoreAfterFire ignored: {ex.Message}");
            }
        }
    }

    // ===== 面板打开时抑制玩家操作 =====
    // 改枪面板打开时，禁止开火/使用物品（左键点击面板按钮会触发 UseItemInHand）。

    [HarmonyPatch(typeof(Body), nameof(Body.UseItemInHand))]
    public static class UseItemInHandLockPatch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            // 面板打开或检查弹匣期间（含点击瞬间），抑制开火/使用物品
            return !GunsmithPanel.IsOpen && !Hhs1ZoomUiPatch.ShouldSuppressFire;
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.UseItem))]
    public static class UseItemLockPatch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            return !GunsmithPanel.IsOpen;
        }
    }

    // ===== 面板打开时锁定全部玩家输入 =====
    // 改枪面板是一次性构建的（BuildPanel 只在打开时执行一次），若玩家在面板打开期间
    // 行走/开关背包/捡东西，面板内容会过期（新捡的配件不显示、工具钳状态不刷新）。
    // 因此面板打开时完全禁止玩家操作：移动、跳跃、扔东西、切手、开关背包、拾取、交互等
    // 全部走 PlayerCamera.HandleInput，在此拦截即可。G 键开关面板在 Plugin.Update 中独立检测，不受影响。

    [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.HandleInput))]
    public static class PlayerInputLockPatch
    {
        [HarmonyPrefix]
        public static bool Prefix()
        {
            return !GunsmithPanel.IsOpen;
        }

        [HarmonyPostfix]
        public static void Postfix(PlayerCamera __instance)
        {
            // 驱动瞄准系统：检测手持枪并驱动 AimController
            AimSystem.TickPlayerAim(__instance);
        }
    }

    // ===== 枪械配件视觉（方案 A：运行时纹理合成）=====
    // 配件像素 alpha 合成进主枪械贴图，生成一张新贴图替换 GunScript 状态贴图。
    // 配件与枪械是同一张图，任何来源的抖动（帧动画/transform 旋转）都天然同步，
    // 彻底解决子物体 SpriteRenderer 叠加导致的"抖动延迟不一/时动时不动"。

    public static void UpdateSuppressorVisual(Item gunItem) => RebuildVisual(gunItem);
    public static void UpdateHandguardVisual(Item gunItem) => RebuildVisual(gunItem);
    public static void UpdateMagVisual(Item gunItem) => RebuildVisual(gunItem);

    /// <summary>根据枪械类型分发到对应的视觉合成器。</summary>
    private static void RebuildVisual(Item gunItem)
    {
        if (gunItem == null) return;
        if (string.Equals(gunItem.id, "m4a1", StringComparison.OrdinalIgnoreCase))
        {
            // 合成器已处理时不再重复设置背包图标（SetItemSprite 会触发 CUCoreLib 的
            // ApplyCustomItemRuntime → 贴图像素扫描重建碰撞体，重复调用代价明显）。
            if (!M4VisualComposer.Rebuild(gunItem))
                RestoreBaseStateSprites(gunItem);
            return;
        }

        // 没有配件合成器的枪械（MP133/MP153/RPD/USP/VSS/AA12 等）不会走到合成收尾：
        // 先按定义恢复 GunScript 的 4 个状态贴图（CUCoreLib 会把它们重置成注册图标），
        // 再按当前弹匣状态刷新背包图标（实机 2026-12-11：RPD 装卸弹匣都是同一张图）。
        if (!GunVisualComposer.Rebuild(gunItem))
            RestoreBaseStateSprites(gunItem);
    }

    /// <summary>合成器不支持的枪：按定义恢复状态贴图，再刷新背包图标。</summary>
    private static void RestoreBaseStateSprites(Item gunItem)
    {
        Runtime.Presentation.GunVisuals.RestoreStateSprites(gunItem);
        GunVisualComposer.ApplyStateInventoryIcon(gunItem);
    }

    // ===== 消音音效 =====

    public static AudioClip? TryLoadSilencedSound()
    {
        if (_cachedSilencedSound != null) return _cachedSilencedSound;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "akm", "akm_silenced.wav");
            if (File.Exists(soundPath))
                _cachedSilencedSound = LoadWavSync(soundPath);
            if (_cachedSilencedSound != null)
                Plugin.Log.LogInfo("[Suppressor] Loaded silenced sound 'akm_silenced.wav'.");
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Suppressor] Silenced sound: {ex.Message}"); }
        return _cachedSilencedSound;
    }

    // AXMC 专属消音音效（axmc_silenced.wav）
    private static AudioClip? _cachedAxmcSilencedSound;

    public static AudioClip? TryLoadAxmcSilencedSound()
    {
        if (_cachedAxmcSilencedSound != null) return _cachedAxmcSilencedSound;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "ax", "axmc_silenced.wav");
            if (File.Exists(soundPath))
                _cachedAxmcSilencedSound = LoadWavSync(soundPath);
            if (_cachedAxmcSilencedSound != null)
                Plugin.Log.LogInfo("[Suppressor] Loaded AXMC silenced sound 'axmc_silenced.wav'.");
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Suppressor] AXMC silenced sound: {ex.Message}"); }
        return _cachedAxmcSilencedSound;
    }

    // AKM 专属消音音效（akm_silenced.wav）
    private static AudioClip? _cachedAkmSilencedSound;

    public static AudioClip? TryLoadAkmSilencedSound()
    {
        if (_cachedAkmSilencedSound != null) return _cachedAkmSilencedSound;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "akm", "akm_silenced.wav");
            if (File.Exists(soundPath))
                _cachedAkmSilencedSound = LoadWavSync(soundPath);
            if (_cachedAkmSilencedSound != null)
                Plugin.Log.LogInfo("[Suppressor] Loaded AKM silenced sound 'akm_silenced.wav'.");
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Suppressor] AKM silenced sound: {ex.Message}"); }
        return _cachedAkmSilencedSound;
    }

    // M4A1 专属消音音效（m4a1_silenced.wav）
    private static AudioClip? _cachedM4SilencedSound;

    public static AudioClip? TryLoadM4SilencedSound()
    {
        if (_cachedM4SilencedSound != null) return _cachedM4SilencedSound;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "m4", "m4a1_silenced.wav");
            if (File.Exists(soundPath))
                _cachedM4SilencedSound = LoadWavSync(soundPath);
            if (_cachedM4SilencedSound != null)
                Plugin.Log.LogInfo("[Suppressor] Loaded M4A1 silenced sound 'm4a1_silenced.wav'.");
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Suppressor] M4A1 silenced sound: {ex.Message}"); }
        return _cachedM4SilencedSound;
    }

    // SKS 专属消音音效（sks_silenced.wav）
    private static AudioClip? _cachedSksSilencedSound;

    public static AudioClip? TryLoadSksSilencedSound()
    {
        if (_cachedSksSilencedSound != null) return _cachedSksSilencedSound;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "sks", "sks_silenced.wav");
            if (File.Exists(soundPath))
                _cachedSksSilencedSound = LoadWavSync(soundPath);
            if (_cachedSksSilencedSound != null)
                Plugin.Log.LogInfo("[Suppressor] Loaded SKS silenced sound 'sks_silenced.wav'.");
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Suppressor] SKS silenced sound: {ex.Message}"); }
        return _cachedSksSilencedSound;
    }

    // 格洛克专属消音音效（glock17_silenced.wav）
    private static AudioClip? _cachedGlockSilencedSound;

    public static AudioClip? TryLoadGlockSilencedSound()
    {
        if (_cachedGlockSilencedSound != null) return _cachedGlockSilencedSound;
        try
        {
            var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? Paths.PluginPath;
            var soundPath = Path.Combine(assemblyDir, "Framework", "Assets", "guns", "glock", "glock17_silenced.wav");
            if (File.Exists(soundPath))
                _cachedGlockSilencedSound = LoadWavSync(soundPath);
            if (_cachedGlockSilencedSound != null)
                Plugin.Log.LogInfo("[Suppressor] Loaded Glock silenced sound 'glock17_silenced.wav'.");
        }
        catch (Exception ex) { Plugin.Log.LogWarning($"[Suppressor] Glock silenced sound: {ex.Message}"); }
        return _cachedGlockSilencedSound;
    }

    /// <summary>
    /// 按枪械选择消音开火音效（每把枪使用各自的消音枪声）：
    /// - AKM：akm_silenced.wav
    /// - M4A1：m4a1_silenced.wav
    /// - SKS：sks_silenced.wav
    /// - AXMC：axmc_silenced.wav
    /// - 格洛克：glock17_silenced.wav
    /// - DVL-10：dvl_silenced.wav（由 Dvl10SilencedItemSystem 处理）
    /// - 其他枪：akm_silenced.wav（通用消音音效）
    /// </summary>
    public static AudioClip? GetSilencedSoundForGun(Item gunItem)
    {
        if (gunItem == null) return TryLoadSilencedSound();
        if (IsAkmGun(gunItem)) return TryLoadAkmSilencedSound();
        if (IsM4Gun(gunItem)) return TryLoadM4SilencedSound();
        if (IsSksGun(gunItem)) return TryLoadSksSilencedSound();
        if (IsAxmcGun(gunItem)) return TryLoadAxmcSilencedSound();
        if (IsGlockGun(gunItem)) return TryLoadGlockSilencedSound();
        return TryLoadSilencedSound();
    }

    private static AudioClip? LoadWavSync(string path)
    {
        return AudioClipCache.Get(path);
    }
}
