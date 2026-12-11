// W3：不依赖 Unity / 游戏程序集的配件兼容、拆卸与开火倍率规则。
// 保留旧实现的判断顺序与历史差异；运行时只负责把这些结果应用到组件。
using System;
using System.Collections.Generic;

namespace CUTarkovWeaponMod.Core.Rules;

using CUTarkovWeaponMod.Core.Defs;

public static class AttachmentRules
{
    private static readonly AttachmentSlot[] SlotCheckOrder =
    {
        AttachmentSlot.Tactical, AttachmentSlot.Grip, AttachmentSlot.Handguard,
        AttachmentSlot.Stock, AttachmentSlot.Muzzle, AttachmentSlot.Barrel,
        AttachmentSlot.Slide, AttachmentSlot.Base, AttachmentSlot.Magazine,
        AttachmentSlot.DustCover, AttachmentSlot.Sight, AttachmentSlot.Foregrip,
    };

    public sealed class AttachDecision
    {
        public bool Allowed { get; init; }
        public string Reason { get; init; } = "";
        public string[] DetachBeforeAttach { get; init; } = Array.Empty<string>();
    }

    public sealed class FirePlan
    {
        public bool Present;
        public float KnockBack = 1f;
        public float Spread = 1f;
        public float Loudness = 1f;
        public float ConditionLoss = 1f;
        public float DamageAdd;
        public bool HideMuzzle;
        public float BarrelDelta;
        public float MuzzleDelta;
        public string SilencedSound = "";
        public bool UsesGenericSilencedSound;
        public bool LegacyBarrelRestoreOverwrite;
    }

    public static bool Has(IReadOnlyList<string> installed, string id)
    {
        for (int i = 0; i < installed.Count; i++)
            if (string.Equals(installed[i], id, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static bool IsAkm(string gunId) =>
        gunId?.IndexOf("akm", StringComparison.OrdinalIgnoreCase) >= 0;

    public static bool IsShotgun(string gunId) =>
        gunId == "mp133" || gunId == "mp153" || gunId == "aa12";

    public static bool IsMuzzle(string id) => AttachmentDefs.Occupies(id, AttachmentSlot.Muzzle);
    public static bool IsHandguard(string id) => AttachmentDefs.Occupies(id, AttachmentSlot.Handguard);
    public static bool IsStock(string id) => AttachmentDefs.Occupies(id, AttachmentSlot.Stock);
    public static bool IsSight(string id) => AttachmentDefs.Occupies(id, AttachmentSlot.Sight);
    public static bool IsForegrip(string id) => AttachmentDefs.Occupies(id, AttachmentSlot.Foregrip);
    public static bool IsTactical(string id) => AttachmentDefs.Occupies(id, AttachmentSlot.Tactical);
    public static bool IsM4Only(string id) => AttachmentDefs.TryGet(id, out var def) && def.Ownership == "m4a1";
    public static bool IsSksOnly(string id) =>
        (AttachmentDefs.TryGet(id, out var def) && def.Ownership == "sks") || id == "sks_a5_mag";
    public static bool IsAkmOnly(string id) => AttachmentDefs.TryGet(id, out var def) && def.Ownership == "akm";

    public static bool HasSlot(IReadOnlyList<string> installed, AttachmentSlot slot, string? newId = null)
    {
        for (int i = 0; i < installed.Count; i++)
        {
            string id = installed[i];
            if (!AttachmentDefs.Occupies(id, slot)) continue;
            if (slot == AttachmentSlot.Muzzle && newId != null)
            {
                if (string.Equals(id, "wt0032_1", StringComparison.OrdinalIgnoreCase)
                    && RequiresWt0032(newId)) continue;
                if (string.Equals(id, "tmb338lm", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(newId, "tsm338lm", StringComparison.OrdinalIgnoreCase)) continue;
            }
            return true;
        }
        return false;
    }

    public static bool HasHandguardExceptWasr(IReadOnlyList<string> installed)
    {
        for (int i = 0; i < installed.Count; i++)
            if (IsHandguard(installed[i]) && installed[i] != "wasr") return true;
        return false;
    }

    public static readonly IReadOnlyList<string> MicroSightIds = new[] { "mrs", "eotech553", "dp", "acrop1" };

    public static bool IsMicroSight(string id) =>
        id == "mrs" || id == "eotech553" || id == "dp" || id == "acrop1";

    public static bool RequiresWt0032(string id) => IsMuzzle(id) && id != "wt0032_1" && id != "hexagon_sks";

    public static AttachDecision CanAttach(string gunId, string attachmentId,
        IReadOnlyList<string> installed, bool hasMagazine)
    {
        if (IsShotgun(gunId)) return Deny("shotgun");
        AttachmentDefs.TryGet(attachmentId, out var def);
        string owner = def?.Ownership ?? "";
        bool ownerMatches = owner == "akm" ? IsAkm(gunId) : gunId == owner;
        bool sksWtMuzzle = gunId == "sks" && RequiresWt0032(attachmentId) && Has(installed, "wt0032_1");
        bool sksExempt = gunId == "sks" && IsSksOnly(attachmentId);
        if (!string.IsNullOrEmpty(owner) && !ownerMatches
            && !(owner == "akm" && (sksWtMuzzle || sksExempt))
            && !(owner == "m4a1" && gunId == "sks" && IsStock(attachmentId) && Has(installed, "tapco_intrafuse")))
            return Deny("ownership:" + owner);

        if (gunId == "m4a1" && (IsTactical(attachmentId) || IsForegrip(attachmentId))
            && (Has(installed, "adarwood") || !HasHandguardExceptWasr(installed)))
            return Deny("m4-rail");
        if (gunId == "sks")
        {
            bool hasUas = Has(installed, "uas_sks");
            bool hasTapco = Has(installed, "tapco_intrafuse");
            if (Has(installed, "sks_mc") && attachmentId != "sks_mc"
                && (IsTactical(attachmentId) || IsForegrip(attachmentId) || IsSight(attachmentId)
                    || IsHandguard(attachmentId) || (IsStock(attachmentId) && IsM4Only(attachmentId))))
                return Deny("sks-mc");
            if (attachmentId == "mtu017" && hasUas) return Deny("sks-uas-mtu");
            if (attachmentId == "uas_sks" && Has(installed, "mtu017")) return Deny("sks-uas-mtu");
            if (IsSight(attachmentId) && !Has(installed, "mtu017") && (!hasUas || !IsMicroSight(attachmentId)))
                return Deny("sks-sight");
            if (IsTactical(attachmentId) && !hasUas) return Deny("sks-tactical");
            if (IsForegrip(attachmentId) && !hasTapco) return Deny("sks-foregrip");
            if (IsStock(attachmentId) && IsM4Only(attachmentId) && !hasTapco) return Deny("sks-stock");
            if (IsMuzzle(attachmentId) && attachmentId != "wt0032_1" && attachmentId != "hexagon_sks"
                && !Has(installed, "wt0032_1")) return Deny("sks-muzzle");
            if (IsHandguard(attachmentId) && attachmentId != "uas_sks" && attachmentId != "tapco_intrafuse")
                return Deny("sks-handguard");
        }
        if (gunId == "axmc" && attachmentId == "tsm338lm" && !Has(installed, "tmb338lm"))
            return Deny("axmc-tmb");
        if (gunId == "deagle" && IsSight(attachmentId) && !IsMicroSight(attachmentId)) return Deny("deagle-sight");
        if (gunId == "glock17")
        {
            if (owner == "glock17")
            {
                if (IsMuzzle(attachmentId) && !Has(installed, "awlw")) return Deny("glock-awlw");
            }
            else if (IsSight(attachmentId))
            {
                if (!Has(installed, "um3") || !IsMicroSight(attachmentId)) return Deny("glock-sight");
            }
            else if (!IsTactical(attachmentId)) return Deny("glock-attachment");
        }
        if (gunId == "p90" && attachmentId != "p90attenuator") return Deny("p90");
        if (gunId == "ump45" && attachmentId != "ump_oem" && !IsForegrip(attachmentId)
            && !IsTactical(attachmentId) && (!IsSight(attachmentId) || attachmentId == "razorhd" || attachmentId == "pm2"))
            return Deny("ump45");
        if (gunId == "dvl10" && (IsForegrip(attachmentId)
            || (IsTactical(attachmentId) && Has(installed, "dvl10_silenced")))) return Deny("dvl10");

        var detach = new List<string>();
        if (gunId == "dvl10" && attachmentId == "dvl10_silenced")
            for (int i = 0; i < installed.Count; i++)
                if (IsTactical(installed[i])) detach.Add(installed[i]);

        foreach (var slot in SlotCheckOrder)
        {
            if (!AttachmentDefs.Occupies(attachmentId, slot)) continue;
            if (HasSlot(installed, slot, attachmentId)) return Deny("slot:" + slot);
        }
        if (attachmentId == "sks_a5_mag" && Has(installed, "sks_integral_mag")) return Deny("sks-integral");

        if (gunId == "m4a1" && AttachmentDefs.Occupies(attachmentId, AttachmentSlot.Barrel))
        {
            for (int i = 0; i < installed.Count; i++)
            {
                string id = installed[i];
                if (IsHandguard(id) && !(AttachmentDefs.TryGet(id, out var old) && old.IsLongHandguard)) detach.Add(id);
                if (IsMuzzle(id)) detach.Add(id);
            }
        }

        bool dependent = IsTactical(attachmentId) || IsForegrip(attachmentId);
        if ((attachmentId == "wasr" || attachmentId == "adarwood")
            && (HasSlot(installed, AttachmentSlot.Tactical) || HasSlot(installed, AttachmentSlot.Foregrip)))
            return Deny("handguard-no-rail");
        if ((Has(installed, "wasr") || Has(installed, "adarwood")) && dependent)
            return Deny("handguard-no-rail");
        if (def != null && def.IsLongHandguard && !Has(installed, "m4longbarrel")) return Deny("m4-long-barrel");
        if (IsHandguard(attachmentId) && (def == null || !def.IsLongHandguard) && Has(installed, "m4longbarrel"))
            return Deny("m4-long-handguard");
        if (attachmentId == "sks_integral_mag" && hasMagazine) return Deny("sks-loaded-magazine");
        return new AttachDecision { Allowed = true, DetachBeforeAttach = detach.ToArray() };
    }

    private static AttachDecision Deny(string reason) => new() { Reason = reason };

    public static List<string> GetDetachDependents(string attachmentId, IReadOnlyList<string> installed)
    {
        var result = new List<string>();
        bool barrel = AttachmentDefs.Occupies(attachmentId, AttachmentSlot.Barrel);
        foreach (var id in installed)
        {
            if (string.Equals(id, attachmentId, StringComparison.OrdinalIgnoreCase)) continue;
            AttachmentDefs.TryGet(id, out var def);
            if (attachmentId == "uas_sks" && IsSight(id) && IsMicroSight(id)) result.Add(id);
            else if (attachmentId == "tapco_intrafuse" && IsStock(id) && IsM4Only(id)) result.Add(id);
            else if (attachmentId == "wt0032_1" && RequiresWt0032(id)) result.Add(id);
            else if (attachmentId == "tmb338lm" && id == "tsm338lm") result.Add(id);
            if (result.Contains(id)) continue;
            if (def != null && (def.Prerequisite == attachmentId
                || (def.RailPrerequisite && (attachmentId == "moeakm" || attachmentId == "hexagonak_hg" || attachmentId == "akml"))
                || (def.PdcPrerequisite && attachmentId == "pdc"))) { result.Add(id); continue; }
            if (barrel && (IsHandguard(id) || IsMuzzle(id) || IsForegrip(id) || IsTactical(id))) { result.Add(id); continue; }
            if (IsHandguard(attachmentId) && (IsForegrip(id) || IsTactical(id)) && !result.Contains(id)) result.Add(id);
        }
        return result;
    }

    public static float AimDelta(string id, IReadOnlyList<string> installed)
    {
        if (!AttachmentDefs.TryGet(id, out var def)) return 0f;
        return def.HasStockConditionalEffect
            ? HasSlot(installed, AttachmentSlot.Stock) ? def.AimTimeDeltaWithStock : def.AimTimeDeltaWithoutStock
            : def.AimTimeDelta;
    }

    public static float HipFireMultiplier(IReadOnlyList<string> installed, bool baldrLaserOn, bool tblOn)
    {
        float value = 1f;
        foreach (var id in installed)
        {
            if (!AttachmentDefs.TryGet(id, out var def)) continue;
            if (id == "baldrpro") { if (baldrLaserOn) value *= 0.75f; }
            else if (id == "tbl") { if (tblOn) value *= 0.75f; }
            else value *= def.HipFireSpreadMult;
        }
        return value;
    }

    public static (float KnockBack, float Spread, float Loudness, float Condition) Aggregate(
        IReadOnlyList<string> installed, bool applyShotgunSpread = true)
    {
        float kb = 1f, spread = 1f, loud = 1f, condition = 1f;
        foreach (var id in installed)
        {
            if (!AttachmentDefs.TryGet(id, out var def)) continue;
            kb *= def.HasStockConditionalEffect
                ? HasSlot(installed, AttachmentSlot.Stock) ? def.KnockBackMultWithStock : def.KnockBackMultWithoutStock
                : def.KnockBackMult;
            if (applyShotgunSpread) spread *= def.SpreadMult;
            loud *= def.LoudnessMult;
            condition *= def.ConditionLossMult;
        }
        return (kb, spread, loud, condition);
    }

    // FireEffectsPatch 的固定旧分支顺序，兼容特殊枪口恢复行为，不改成安装顺序。
    private static readonly string[] FireOrder =
    {
        "moeakm", "moesl", "viper", "uas_sks", "tapco_intrafuse", "sks_mc", "smrmk16", "adarwood", "lvoa",
        "opforaa47", "kocherga", "zhukovs", "hexagonak_hg", "b10mb19", "wasr", "cqr47", "vipermod1", "ctr",
        "ds150fde", "acs", "moefg", "moefde", "moesg", "rk3", "mg47", "ags74", "td120001", "starkarrg",
        "miad", "f1st2pc", "ergo", "pdc", "shift", "se5", "rk0", "rk2", "b25ur1", "cobra", "p2", "afg",
        "mrs", "eotech553", "dp", "acrop1", "hhs1", "specterdr", "monstr2x32", "ta01nsn", "razorhd", "pm2",
        "dynacomp", "dtk1", "srvvakm", "dtk4m", "dtkp", "ac858", "hekate_dt338", "tmb338lm", "tsm338lm",
        "dvl10_silenced", "vipercut", "ps9", "g3port", "lw9", "osprey9", "srd9", "p90attenuator", "ump_oem",
        "akml", "m4longbarrel", "rotor43", "nt4", "sakerasr556", "kx3", "vp09", "rotor43762", "hexagon_sks",
        "hexagonakm",
    };

    public static FirePlan BuildFirePlan(IReadOnlyList<string> installed, bool shotgun)
    {
        var plan = new FirePlan();
        foreach (var id in FireOrder)
        {
            if (!Has(installed, id) || !AttachmentDefs.TryGet(id, out var def)) continue;
            plan.Present = true;
            plan.KnockBack *= def.HasStockConditionalEffect
                ? HasSlot(installed, AttachmentSlot.Stock) ? def.KnockBackMultWithStock : def.KnockBackMultWithoutStock
                : def.KnockBackMult;
            if (!shotgun) plan.Spread *= def.SpreadMult;
            plan.Loudness *= def.LoudnessMult;
            plan.ConditionLoss *= def.ConditionLossMult;
            plan.DamageAdd += def.DamageAdd;
            plan.HideMuzzle |= def.HideMuzzleFlash;
            plan.BarrelDelta += def.BarrelDeltaX;
            plan.MuzzleDelta += def.MuzzleDeltaX;
            if (!string.IsNullOrEmpty(def.SilencedSound)) plan.SilencedSound = def.SilencedSound;
            else if (def.GenericSilencedSound)
            {
                plan.SilencedSound = "generic";
                plan.UsesGenericSilencedSound = true;
            }
            if (def.LegacyBarrelRestoreOverwrite) plan.LegacyBarrelRestoreOverwrite = true;
        }
        return plan;
    }

    public static bool LongBarrelWithoutHandguard(string gunId, IReadOnlyList<string> installed) =>
        gunId == "m4a1" && Has(installed, "m4longbarrel") && !HasSlot(installed, AttachmentSlot.Handguard);
}
