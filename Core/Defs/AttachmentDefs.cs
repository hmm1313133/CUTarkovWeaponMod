// W3：89 个枪械配件的真实定义。数值来自旧 ItemSystem、AimSystem 与 FireEffectsPatch。
// 本文件只依赖 System，由静态测试直接 Link 编译并逐项锁定旧值。
using System;
using System.Collections.Generic;

namespace CUTarkovWeaponMod.Core.Defs;

public enum AttachmentSlot
{
    Sight, Muzzle, Handguard, Stock, Grip, Foregrip, Tactical,
    Magazine, DustCover, Barrel, Slide, Base,
}

public enum AttachmentVisualKind
{
    None, Muzzle, Suppressor, Wt0032, Handguard, HexagonHandguard, WasrHandguard,
    Grip, Stock, Cqr, Pdc, Foregrip, Tactical, Sight, GlockSlide, GlockBase,
    GlockMuzzle, P90Muzzle, UmpMuzzle, SksHandguard, SksStock, SksDustCover,
    M4Handguard, M4LongHandguard, M4LongBarrel, M4Grip, M4Stock,
}

public sealed class AttachmentDef
{
    public string Id { get; init; } = "";
    public string IconFile { get; init; } = "";
    public string TemplateId { get; init; } = "bruisekit";
    public string RegisteredTags { get; init; } = "attachment,backflip";
    public string SpawnTags { get; init; } = "attachment,backflip";
    public float Weight { get; init; } = 0.1f;
    public int Value { get; init; }
    public int Recognition { get; init; } = 5;
    public bool DestroyAtZeroCondition { get; init; } = true;
    public bool SmallBattery { get; init; }
    public bool FlashlightTemplate { get; init; }
    public float? RegisteredIconPpu { get; set; }
    public float SpawnIconPpu { get; set; } = 14f;
    public float SpawnPivotX { get; init; } = 0.5f;
    public float SpawnPivotY { get; init; } = 0.5f;
    public string[] Slots { get; init; } = Array.Empty<string>();
    public string? Ownership { get; init; }
    public bool RequiresLeatherman { get; init; }
    public string? Prerequisite { get; init; }
    public bool RailPrerequisite { get; init; }
    public bool PdcPrerequisite { get; init; }
    public bool NoOverlay { get; init; }
    public AttachmentVisualKind Visual { get; init; }

    public float KnockBackMult { get; init; } = 1f;
    public float SpreadMult { get; init; } = 1f;
    public float LoudnessMult { get; init; } = 1f;
    public float ConditionLossMult { get; init; } = 1f;
    public float HipFireSpreadMult { get; init; } = 1f;
    public float AimTimeDelta { get; init; }
    public float DamageAdd { get; init; }
    public bool HasStockConditionalEffect { get; init; }
    public float KnockBackMultWithStock { get; init; } = 1f;
    public float KnockBackMultWithoutStock { get; init; } = 1f;
    public float AimTimeDeltaWithStock { get; init; }
    public float AimTimeDeltaWithoutStock { get; init; }
    public bool HideMuzzleFlash { get; init; }
    public float BarrelDeltaX { get; init; }
    public float MuzzleDeltaX { get; init; }
    public bool GenericSilencedSound { get; init; }
    public string SilencedSound { get; init; } = "";
    public bool LegacyBarrelRestoreOverwrite { get; init; }
    public bool IsLongHandguard { get; init; }
    public bool IsFeedConversion { get; init; }
    /// <summary>各档位强度系数（原版前瞻常量 5 × 该系数），由 <see cref="AttachmentDefs.ZoomFactorFor"/> 换算。</summary>
    public float[] ZoomFactors { get; init; } = Array.Empty<float>();
    /// <summary>各档位标称倍率（1x / 3x / 4x / 6x / 8x），只用于 HUD 显示。</summary>
    public float[] ZoomNominals { get; init; } = Array.Empty<float>();
    public float ZoomTransitionTime { get; init; }
}

public static class AttachmentDefs
{
    private static readonly Dictionary<string, AttachmentDef> ById =
        new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<AttachmentDef> All { get; }

    static AttachmentDefs()
    {
        var defs = new List<AttachmentDef>(89);

        // 无独立 ItemSystem 的内部供弹改件：旧 GlobalItems 中不存在，不能采用旧表的推断重量/价值。
        defs.Add(new AttachmentDef
        {
            Id = "sks_integral_mag", IconFile = "guns/sks/SKS10round.png",
            RegisteredTags = "attachment", SpawnTags = "attachment",
            Weight = 0f, Value = 0, Recognition = 0,
            Slots = new[] { "Magazine" }, Ownership = "sks", RequiresLeatherman = true,
            NoOverlay = true, IsFeedConversion = true,
        });

        defs.Add(new AttachmentDef
        {
            Id = "hexagonakm", IconFile = "guns/akm/hexagonakm.png", Slots = new[] { "Muzzle" },
            KnockBackMult = 0.985f, SpreadMult = 1f, LoudnessMult = 0.35f,
            ConditionLossMult = 1.10f, AimTimeDelta = 0.17f, HideMuzzleFlash = true,
            BarrelDeltaX = -0.35f, GenericSilencedSound = true, LegacyBarrelRestoreOverwrite = true,
            RegisteredIconPpu = 14f, Visual = AttachmentVisualKind.Suppressor,
        });
        defs.Add(new AttachmentDef
        {
            Id = "dynacomp", IconFile = "guns/akm/dynacomp.png", Slots = new[] { "Muzzle" },
            Ownership = "akm", KnockBackMult = 0.92f, AimTimeDelta = 0.02f,
            Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "dtk1", IconFile = "guns/akm/dtk-1.png", Slots = new[] { "Muzzle" },
            Ownership = "akm", KnockBackMult = 0.88f, AimTimeDelta = 0.03f,
            HideMuzzleFlash = true, Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "rotor43762", IconFile = "guns/akm/Rotor43 7.62x39.png", Slots = new[] { "Muzzle" },
            KnockBackMult = 0.97f, LoudnessMult = 0.5f, ConditionLossMult = 1.15f,
            AimTimeDelta = 0.32f, HideMuzzleFlash = true, BarrelDeltaX = -0.35f,
            GenericSilencedSound = true, RegisteredIconPpu = 14f, Visual = AttachmentVisualKind.Suppressor,
        });
        defs.Add(new AttachmentDef
        {
            Id = "srvvakm", IconFile = "guns/akm/srvvakm.png", Slots = new[] { "Muzzle" },
            Ownership = "akm", KnockBackMult = 0.89f, AimTimeDelta = 0.04f,
            Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "dtk4m", IconFile = "guns/akm/dtk4m.png", Slots = new[] { "Muzzle" },
            Ownership = "akm", KnockBackMult = 0.924f, SpreadMult = 1f, LoudnessMult = 0.55f,
            AimTimeDelta = 0.22f, HideMuzzleFlash = true, GenericSilencedSound = true,
            Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "dtkp", IconFile = "guns/akm/dtkp.png", Slots = new[] { "Muzzle" },
            Ownership = "akm", KnockBackMult = 0.96f, SpreadMult = 1f, LoudnessMult = 0.5f,
            AimTimeDelta = 0.11f, HideMuzzleFlash = true, GenericSilencedSound = true,
            Visual = AttachmentVisualKind.Muzzle,
        });

        AddM4Muzzle(defs, "rotor43", "Rotor43 556.png", 0.975f, 1f, 0.60f, 1.12f, 0.21f, true);
        AddM4Muzzle(defs, "nt4", "NT-4.png", 0.94f, 1f, 0.50f, 1.09f, 0.35f, true);
        AddM4Muzzle(defs, "sakerasr556", "SAKER ASR 556.png", 0.915f, 1f, 0.52f, 1.075f, 0.23f, true);
        AddM4Muzzle(defs, "kx3", "kx3.png", 0.95f, 1f, 1f, 0.95f, 0.05f, false);
        AddM4Muzzle(defs, "vp09", "vp-09.png", 0.925f, 1f, 1f, 1f, 0.04f, false);

        defs.Add(new AttachmentDef
        {
            Id = "ac858", IconFile = "guns/ax/ac858.png", Slots = new[] { "Muzzle" },
            Ownership = "axmc", KnockBackMult = 0.77f, AimTimeDelta = 0.02f,
            SpawnIconPpu = 13.2f, Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "hekate_dt338", IconFile = "guns/ax/hekate dt.338.png", Slots = new[] { "Muzzle" },
            Ownership = "axmc", KnockBackMult = 0.95f, LoudnessMult = 0.35f, AimTimeDelta = 0.12f,
            HideMuzzleFlash = true, GenericSilencedSound = true, SpawnIconPpu = 13.2f,
            Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "tmb338lm", IconFile = "guns/ax/tmb338lm.png", Slots = new[] { "Muzzle" },
            Ownership = "axmc", KnockBackMult = 0.795f, AimTimeDelta = 0.02f,
            SpawnIconPpu = 13.2f, Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "tsm338lm", IconFile = "guns/ax/TSM .338LM.png", Slots = new[] { "Muzzle" },
            Ownership = "axmc", KnockBackMult = 0.945f, LoudnessMult = 0.47f, AimTimeDelta = 0.11f,
            Prerequisite = "tmb338lm", HideMuzzleFlash = true, GenericSilencedSound = true,
            SpawnIconPpu = 13.2f, Visual = AttachmentVisualKind.Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "axmc_grip", IconFile = "guns/ax/grip.png", Slots = new[] { "Grip" },
            Ownership = "axmc", AimTimeDelta = -0.33f, SpawnIconPpu = 13.2f, NoOverlay = true,
        });
        defs.Add(new AttachmentDef
        {
            Id = "dvl10_silenced", IconFile = "guns/dvl10/dvl10silenced_piece.png",
            Slots = new[] { "Muzzle" }, Ownership = "dvl10", RequiresLeatherman = true,
            KnockBackMult = 0.85f, SpreadMult = 0.95f, LoudnessMult = 0.35f, AimTimeDelta = -0.12f,
            SilencedSound = "guns/dvl10/dvl_silenced.wav", SpawnIconPpu = 13.2f,
            SpawnPivotX = 0.30f, NoOverlay = true,
        });
        defs.Add(new AttachmentDef
        {
            Id = "p90attenuator", IconFile = "guns/p90/Attenuator.png", Slots = new[] { "Muzzle" },
            Ownership = "p90", KnockBackMult = 0.90f, LoudnessMult = 0.55f, AimTimeDelta = 0.10f,
            HideMuzzleFlash = true, BarrelDeltaX = -0.35f,
            SilencedSound = "guns/p90/p90_silenced.wav", Visual = AttachmentVisualKind.P90Muzzle,
        });
        defs.Add(new AttachmentDef
        {
            Id = "ump_oem", IconFile = "guns/ump45/UMP OEM.png", Slots = new[] { "Muzzle" },
            Ownership = "ump45", KnockBackMult = 0.93f, LoudnessMult = 0.40f, AimTimeDelta = 0.05f,
            HideMuzzleFlash = true, BarrelDeltaX = -0.35f,
            SilencedSound = "guns/ump45/ump_silenced.wav", RegisteredIconPpu = 14f,
            Visual = AttachmentVisualKind.UmpMuzzle,
        });

        AddAkmHandguard(defs, "moeakm", "moeakm.png", 0.99f, 0.97f, -0.10f);
        AddAkmHandguard(defs, "hexagonak_hg", "hexagonak_hg.png", 0.995f, 0.95f, -0.15f, true);
        AddAkmHandguard(defs, "b10mb19", "b10m+b19.png", 0.997f, 0.95f, -0.06f);
        AddAkmHandguard(defs, "wasr", "wasr.png", 0.977f, 1.005f, -0.09f);
        AddAkmHandguard(defs, "akml", "akm-l.png", 1f, 0.97f, -0.17f);
        AddM4Handguard(defs, "moesl", "MOE SL.png", 0.997f, 1f, -0.07f);
        AddM4Handguard(defs, "viper", "viper.png", 0.997f, 0.988f, -0.05f);
        AddM4Handguard(defs, "kacris", "kac ris.png", 1f, 1f, -0.07f);
        AddM4Handguard(defs, "smrmk16", "SMR Mk.16 13.5.png", 1f, 0.99f, -0.26f, true);
        AddM4Handguard(defs, "adarwood", "2-15木制.png", 1f, 1.01f, -0.12f, true);
        AddM4Handguard(defs, "lvoa", "LVOA-S.png", 1f, 0.985f, -0.25f, true);
        defs.Add(new AttachmentDef
        {
            Id = "m4longbarrel", IconFile = "guns/m4/m4a1_longbarrel.png", Slots = new[] { "Barrel" },
            Ownership = "m4a1", RequiresLeatherman = true, KnockBackMult = 0.94f,
            SpreadMult = 0.90f, AimTimeDelta = 0.21f, DamageAdd = 10f,
            BarrelDeltaX = 1.14f, MuzzleDeltaX = 1.14f, Visual = AttachmentVisualKind.M4LongBarrel,
        });

        defs.Add(new AttachmentDef
        {
            Id = "uas_sks", IconFile = "guns/sks/uas sks.png", Slots = new[] { "Handguard" },
            Ownership = "sks", RequiresLeatherman = true, KnockBackMult = 0.70f,
            ConditionLossMult = 0.93f, HipFireSpreadMult = 0.94f, AimTimeDelta = -0.50f,
            SpawnIconPpu = 22.5f, SpawnPivotX = 0.30f, Visual = AttachmentVisualKind.SksHandguard,
        });
        defs.Add(new AttachmentDef
        {
            Id = "tapco_intrafuse", IconFile = "guns/sks/Tapco intrafuse.png", Slots = new[] { "Handguard" },
            Ownership = "sks", RequiresLeatherman = true, ConditionLossMult = 0.98f,
            HipFireSpreadMult = 0.97f, HasStockConditionalEffect = true,
            KnockBackMultWithStock = 0.95f, KnockBackMultWithoutStock = 1.26f,
            AimTimeDeltaWithStock = -0.22f, AimTimeDeltaWithoutStock = 0.30f,
            SpawnIconPpu = 22.5f, SpawnPivotX = 0.30f, Visual = AttachmentVisualKind.SksHandguard,
        });
        defs.Add(new AttachmentDef
        {
            Id = "hexagon_sks", IconFile = "guns/sks/hexagonsks.png", Slots = new[] { "Muzzle" },
            Ownership = "sks", KnockBackMult = 0.987f, SpreadMult = 1f, LoudnessMult = 0.35f,
            AimTimeDelta = 0.22f, HideMuzzleFlash = true, BarrelDeltaX = -0.35f,
            GenericSilencedSound = true, Visual = AttachmentVisualKind.Suppressor,
        });
        defs.Add(new AttachmentDef
        {
            Id = "wt0032_1", IconFile = "guns/sks/WT0032-1.png", Slots = new[] { "Muzzle" },
            Ownership = "sks", Visual = AttachmentVisualKind.Wt0032,
        });
        defs.Add(new AttachmentDef
        {
            Id = "sks_mc", IconFile = "guns/sks/SKS MC.png", Slots = new[] { "Stock" },
            Ownership = "sks", RequiresLeatherman = true, KnockBackMult = 0.90f, AimTimeDelta = -0.23f,
            SpawnIconPpu = 22.5f, SpawnPivotX = 0.30f, Visual = AttachmentVisualKind.SksStock,
        });
        defs.Add(new AttachmentDef
        {
            Id = "mtu017", IconFile = "guns/sks/MTU017.png", Slots = new[] { "DustCover" },
            Ownership = "sks", RequiresLeatherman = true, SpawnIconPpu = 22.5f, SpawnPivotX = 0.30f,
            Visual = AttachmentVisualKind.SksDustCover,
        });

        AddGrip(defs, "rk3", "guns/akm/rk3.png", "akm", 0.975f, 0.99f, -0.25f);
        AddGrip(defs, "mg47", "guns/akm/mg47.png", "akm", 0.98f, 1f, 0f);
        AddGrip(defs, "ags74", "guns/akm/ags74.png", "akm", 0.97f, 0.97f, -0.15f, 0.95f);
        AddGrip(defs, "td120001", "guns/m4/TD120001.png", "m4a1", 0.985f, 1f, -0.09f);
        AddGrip(defs, "starkarrg", "guns/m4/stark ar rg.png", "m4a1", 0.98f, 1f, -0.10f);
        AddGrip(defs, "miad", "guns/m4/MIAD.png", "m4a1", 0.99f, 1f, -0.06f);
        AddGrip(defs, "f1st2pc", "guns/m4/f1 st2 pc.png", "m4a1", 0.98f, 0.99f, -0.33f);
        AddGrip(defs, "ergo", "guns/m4/ergo.png", "m4a1", 0.974f, 0.98f, -0.15f, 0.95f);

        AddStock(defs, "opforaa47", "guns/akm/opforaa47.png", "akm", 0.75f, 0.97f, -0.35f);
        AddStock(defs, "kocherga", "guns/akm/kocherga.png", "akm", 0.83f, 0.98f, -0.25f);
        AddStock(defs, "zhukovs", "guns/akm/zhukovs.png", "akm", 0.81f, 0.94f, -0.50f);
        defs.Add(new AttachmentDef
        {
            Id = "cqr47", IconFile = "guns/akm/cqr47.png", Slots = new[] { "Stock", "Grip" },
            Ownership = "akm", RequiresLeatherman = true, KnockBackMult = 0.75f,
            SpreadMult = 0.98f, AimTimeDelta = -0.60f, RegisteredIconPpu = 11f,
            Visual = AttachmentVisualKind.Cqr,
        });
        AddStock(defs, "vipermod1", "guns/m4/vipermod1.png", "m4a1", 1.10f, 1f, -0.42f);
        AddStock(defs, "ctr", "guns/m4/ctr.png", "m4a1", 0.82f, 0.975f, -0.25f);
        AddStock(defs, "ds150fde", "guns/m4/ds150fde.png", "m4a1", 0.835f, 0.97f, -0.22f);
        AddStock(defs, "acs", "guns/m4/acs.png", "m4a1", 0.75f, 1f, -0.12f);
        AddStock(defs, "moefg", "guns/m4/moefg.png", "m4a1", 0.80f, 0.975f, -0.23f);
        AddStock(defs, "moefde", "guns/m4/moefde.png", "m4a1", 0.80f, 0.975f, -0.23f);
        AddStock(defs, "moesg", "guns/m4/moesg.png", "m4a1", 0.80f, 0.975f, -0.23f);
        defs.Add(new AttachmentDef
        {
            Id = "pdc", IconFile = "guns/akm/pdc.png", Slots = new[] { "DustCover" },
            Ownership = "akm", RequiresLeatherman = true, ConditionLossMult = 0.995f,
            RegisteredIconPpu = 14f, Visual = AttachmentVisualKind.Pdc,
        });

        AddForegrip(defs, "shift", "shift.png", 0.98f, -0.06f);
        AddForegrip(defs, "se5", "se5.png", 0.99f, -0.11f, 0.965f);
        AddForegrip(defs, "rk0", "rk0.png", 0.983f, -0.04f);
        AddForegrip(defs, "rk2", "rk2.png", 0.955f, 0.03f, 1.022f);
        AddForegrip(defs, "b25ur1", "b-25u rk-1.png", 0.963f, -0.07f, 0.88f);
        AddForegrip(defs, "cobra", "cobra.png", 0.995f, -0.14f);
        AddForegrip(defs, "p2", "p_2.png", 0.99f, -0.04f);
        AddForegrip(defs, "afg", "AFG.png", 0.98f, -0.05f, 0.965f);

        defs.Add(new AttachmentDef
        {
            Id = "vipercut", IconFile = "guns/glock/Glock Viper Cut.png", Slots = new[] { "Slide" },
            Ownership = "glock17", RequiresLeatherman = true, KnockBackMult = 0.98f,
            ConditionLossMult = 0.95f, AimTimeDelta = -0.03f, SpawnIconPpu = 20f,
            Visual = AttachmentVisualKind.GlockSlide,
        });
        defs.Add(new AttachmentDef
        {
            Id = "ps9", IconFile = "guns/glock/PS9.png", Slots = new[] { "Slide" },
            Ownership = "glock17", RequiresLeatherman = true, KnockBackMult = 0.995f,
            AimTimeDelta = -0.01f, SpawnIconPpu = 20f, Visual = AttachmentVisualKind.GlockSlide,
        });
        defs.Add(new AttachmentDef
        {
            Id = "um3", IconFile = "guns/glock/um3.png", Slots = new[] { "Base" },
            Ownership = "glock17", AimTimeDelta = 0.03f, SpawnIconPpu = 20f,
            Visual = AttachmentVisualKind.GlockBase,
        });
        defs.Add(new AttachmentDef
        {
            Id = "awlw", IconFile = "guns/glock/awlw.png", Slots = new[] { "Barrel" },
            Ownership = "glock17", RequiresLeatherman = true, NoOverlay = true,
        });
        AddGlockMuzzle(defs, "g3port", "g 3 port.png", 0.90f, 1f, 1f, 0.02f);
        AddGlockMuzzle(defs, "lw9", "lw9.png", 0.88f, 1f, 1f, 0.03f);
        AddGlockMuzzle(defs, "osprey9", "Osprey 9.png", 0.93f, 0.40f, 1.068f, 0.08f);
        AddGlockMuzzle(defs, "srd9", "srd9.png", 0.98f, 0.70f, 1.008f, 0.15f);

        AddSight(defs, "mrs", "mrs.png", 0.90f, -0.05f, true);
        AddSight(defs, "acrop1", "acro p-1.png", 0.90f, -0.07f, false);
        AddSight(defs, "dp", "DP.png", 0.88f, -0.07f, false);
        AddSight(defs, "eotech553", "eotech553.png", 0.84f, -0.10f, true);
        // 倍镜档位写标称倍率；强度系数由 AddSight 按护目镜基准（3x = 1.0）换算。
        // 旧值是标称 × 1.5（3x→4.5、4x→6、6x→9、8x→12），实机反馈放大太大（2026-12-11）。
        AddSight(defs, "hhs1", "hhs1.png", 0.75f, 0.14f, true, new[] { 1f, 3f }, 0.25f);
        AddSight(defs, "specterdr", "specterdr.png", 0.75f, 0.17f, true, new[] { 1f, 4f }, 0.333f);
        AddSight(defs, "monstr2x32", "monstr2x32.png", 0.85f, 0.07f, true, new[] { 2f }, 0.2f);
        AddSight(defs, "ta01nsn", "ta01nsn.png", 0.72f, 0.10f, true, new[] { 4f }, 0.2f);
        AddSight(defs, "razorhd", "razorhd.png", 0.65f, 0.17f, true, new[] { 1f, 3f, 6f }, 0.2f);
        AddSight(defs, "pm2", "pm2.png", 0.65f, 0.24f, true, new[] { 1f, 3f, 6f, 8f }, 0.2f);

        AddTactical(defs, "lastac2", "lastac2.png", 0.05f);
        AddTactical(defs, "klesch2u", "2u.png", 0.09f);
        AddTactical(defs, "baldrpro", "baldrpro.png", 0.06f);
        AddTactical(defs, "tbl", "TBL.png", 0.03f);

        ApplyLegacyIconPpu(defs);
        All = defs;
        foreach (var def in defs)
        {
            if (ById.ContainsKey(def.Id))
                throw new InvalidOperationException($"[AttachmentDefs] duplicate id '{def.Id}'.");
            ById.Add(def.Id, def);
        }
    }

    /// <summary>
    /// 旧实现的图标 PPI（注册图标与世界图标共用同一个 Sprite）：
    /// 数值逐项取自 HEAD 已删除的 *ItemSystem.cs 里 Sprite.Create 的 pixelsPerUnit。
    ///
    /// W3 抽取时只写回了少数几项，其余配件的背包图标回落到 WeaponIconSizing 归一值
    /// （审计 M4），4 个 AKM 后托的世界图标也从 11 变成 14（审计 M5）。这里统一写回，
    /// 覆盖各 Add* 辅助方法里的临时取值。
    /// </summary>
    private static readonly Dictionary<string, float> LegacyIconPpu =
        new(StringComparer.OrdinalIgnoreCase)
    {
        { "ac858", 13.2f },
        { "acrop1", 14f },
        { "acs", 14f },
        { "adarwood", 14f },
        { "afg", 14f },
        { "ags74", 14f },
        { "akml", 14f },
        { "awlw", 14f },
        { "axmc_grip", 13.2f },
        { "b10mb19", 14f },
        { "b25ur1", 14f },
        { "baldrpro", 7f },
        { "cobra", 14f },
        { "cqr47", 11f },
        { "ctr", 14f },
        { "dp", 14f },
        { "ds150fde", 14f },
        { "dtk1", 14f },
        { "dtk4m", 14f },
        { "dtkp", 14f },
        { "dvl10_silenced", 13.2f },
        { "dynacomp", 14f },
        { "eotech553", 14f },
        { "ergo", 14f },
        { "f1st2pc", 14f },
        { "g3port", 14f },
        { "hekate_dt338", 13.2f },
        { "hexagon_sks", 14f },
        { "hexagonak_hg", 14f },
        { "hexagonakm", 14f },
        { "hhs1", 14f },
        { "kacris", 14f },
        { "klesch2u", 7f },
        { "kocherga", 11f },
        { "kx3", 14f },
        { "lastac2", 7f },
        { "lvoa", 14f },
        { "lw9", 14f },
        { "m4longbarrel", 14f },
        { "mg47", 14f },
        { "miad", 14f },
        { "moeakm", 14f },
        { "moefde", 14f },
        { "moefg", 14f },
        { "moesg", 14f },
        { "moesl", 14f },
        { "monstr2x32", 14f },
        { "mrs", 14f },
        { "mtu017", 22.5f },
        { "nt4", 14f },
        { "opforaa47", 11f },
        { "osprey9", 14f },
        { "p2", 14f },
        { "p90attenuator", 14f },
        { "pdc", 14f },
        { "pm2", 14f },
        { "ps9", 20f },
        { "razorhd", 14f },
        { "rk0", 14f },
        { "rk2", 14f },
        { "rk3", 14f },
        { "rotor43", 14f },
        { "rotor43762", 14f },
        { "sakerasr556", 14f },
        { "se5", 14f },
        { "shift", 14f },
        { "sks_mc", 22.5f },
        { "smrmk16", 14f },
        { "specterdr", 14f },
        { "srd9", 14f },
        { "srvvakm", 14f },
        { "starkarrg", 14f },
        { "ta01nsn", 14f },
        { "tapco_intrafuse", 22.5f },
        { "tbl", 7f },
        { "td120001", 14f },
        { "tmb338lm", 13.2f },
        { "tsm338lm", 13.2f },
        { "uas_sks", 22.5f },
        { "um3", 20f },
        { "ump_oem", 14f },
        { "viper", 14f },
        { "vipercut", 20f },
        { "vipermod1", 14f },
        { "vp09", 14f },
        { "wasr", 14f },
        { "wt0032_1", 14f },
        { "zhukovs", 11f },
    };

    /// <summary>把旧图标 PPI 写回每条定义（注册图标 + 世界图标）。表中没有的 id 保持原值。</summary>
    private static void ApplyLegacyIconPpu(List<AttachmentDef> defs)
    {
        foreach (var def in defs)
        {
            if (!LegacyIconPpu.TryGetValue(def.Id, out var ppu)) continue;
            def.RegisteredIconPpu = ppu;
            def.SpawnIconPpu = ppu;
        }
    }

    private static void AddM4Muzzle(List<AttachmentDef> defs, string id, string file,
        float kb, float spread, float loudness, float condition, float aim, bool silenced)
    {
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = "guns/m4/" + file, Slots = new[] { "Muzzle" }, Ownership = "m4a1",
            KnockBackMult = kb, SpreadMult = spread, LoudnessMult = loudness,
            ConditionLossMult = condition, AimTimeDelta = aim, HideMuzzleFlash = silenced,
            BarrelDeltaX = silenced ? -0.35f : 0f, GenericSilencedSound = silenced,
            RegisteredIconPpu = 14f, Visual = AttachmentVisualKind.Muzzle,
        });
    }

    private static void AddAkmHandguard(List<AttachmentDef> defs, string id, string file,
        float kb, float condition, float aim, bool hexagon = false)
    {
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = "guns/akm/" + file, Slots = new[] { "Handguard" }, Ownership = "akm",
            RequiresLeatherman = true, KnockBackMult = kb, ConditionLossMult = condition,
            AimTimeDelta = aim, RegisteredIconPpu = id == "b10mb19" || id == "akml" ? null : 14f,
            Visual = id == "wasr" ? AttachmentVisualKind.WasrHandguard
                : hexagon ? AttachmentVisualKind.HexagonHandguard : AttachmentVisualKind.Handguard,
        });
    }

    private static void AddM4Handguard(List<AttachmentDef> defs, string id, string file,
        float kb, float condition, float aim, bool longHandguard = false)
    {
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = "guns/m4/" + file, Slots = new[] { "Handguard" }, Ownership = "m4a1",
            RequiresLeatherman = true, KnockBackMult = kb, ConditionLossMult = condition,
            AimTimeDelta = aim, IsLongHandguard = longHandguard,
            Visual = longHandguard ? AttachmentVisualKind.M4LongHandguard : AttachmentVisualKind.M4Handguard,
        });
    }

    private static void AddGrip(List<AttachmentDef> defs, string id, string file, string owner,
        float kb, float spread, float aim, float hip = 1f)
    {
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = file, Slots = new[] { "Grip" }, Ownership = owner,
            RequiresLeatherman = true, KnockBackMult = kb, SpreadMult = spread, AimTimeDelta = aim,
            HipFireSpreadMult = hip, RegisteredIconPpu = owner == "akm" ? 14f : 14f,
            Visual = owner == "m4a1" ? AttachmentVisualKind.M4Grip : AttachmentVisualKind.Grip,
        });
    }

    private static void AddStock(List<AttachmentDef> defs, string id, string file, string owner,
        float kb, float spread, float aim)
    {
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = file, Slots = new[] { "Stock" }, Ownership = owner,
            RequiresLeatherman = true, KnockBackMult = kb, SpreadMult = spread, AimTimeDelta = aim,
            RegisteredIconPpu = owner == "akm" ? 11f : 14f,
            Visual = owner == "m4a1" ? AttachmentVisualKind.M4Stock : AttachmentVisualKind.Stock,
        });
    }

    private static void AddForegrip(List<AttachmentDef> defs, string id, string file,
        float kb, float aim, float hip = 1f)
    {
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = "guns/common/" + file, Slots = new[] { "Foregrip" },
            KnockBackMult = kb, AimTimeDelta = aim, HipFireSpreadMult = hip,
            RailPrerequisite = true, Visual = AttachmentVisualKind.Foregrip,
        });
    }

    private static void AddGlockMuzzle(List<AttachmentDef> defs, string id, string file,
        float kb, float loudness, float condition, float aim)
    {
        bool silenced = id == "osprey9" || id == "srd9";
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = "guns/glock/" + file, Slots = new[] { "Muzzle" }, Ownership = "glock17",
            Prerequisite = "awlw", KnockBackMult = kb, LoudnessMult = loudness,
            ConditionLossMult = condition, AimTimeDelta = aim, HideMuzzleFlash = silenced,
            BarrelDeltaX = silenced ? -0.35f : 0f, GenericSilencedSound = silenced,
            Visual = AttachmentVisualKind.GlockMuzzle,
        });
    }

    /// <summary>nominals 是各档位的**标称倍率**（1x / 3x / 4x / 6x / 8x）；强度系数按护目镜基准换算。</summary>
    private static void AddSight(List<AttachmentDef> defs, string id, string file,
        float spread, float aim, bool pdc, float[]? nominals = null, float transition = 0f)
    {
        var nominal = nominals ?? Array.Empty<float>();
        var factors = new float[nominal.Length];
        for (int i = 0; i < nominal.Length; i++) factors[i] = ZoomFactorFor(nominal[i]);

        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = "guns/common/" + file, Slots = new[] { "Sight" },
            SpreadMult = spread, AimTimeDelta = aim, PdcPrerequisite = pdc,
            SpawnTags = "attachment", DestroyAtZeroCondition = false,
            FlashlightTemplate = true, RegisteredIconPpu = 14f,
            ZoomFactors = factors, ZoomNominals = nominal,
            ZoomTransitionTime = transition, Visual = AttachmentVisualKind.Sight,
        });
    }

    private static void AddTactical(List<AttachmentDef> defs, string id, string file, float aim)
    {
        defs.Add(new AttachmentDef
        {
            Id = id, IconFile = "guns/common/" + file, TemplateId = "flashlight",
            Slots = new[] { "Tactical" }, RegisteredTags = "attachment", SpawnTags = "attachment",
            DestroyAtZeroCondition = false, SmallBattery = true, FlashlightTemplate = true,
            SpawnIconPpu = 7f, AimTimeDelta = aim, RailPrerequisite = true,
            Visual = AttachmentVisualKind.Tactical,
        });
    }

    public static bool TryGet(string id, out AttachmentDef def) => ById.TryGetValue(id ?? "", out def!);

    public static AttachmentSlot? PrimarySlot(string id) =>
        TryGet(id, out var def) && Enum.TryParse<AttachmentSlot>(def.Slots[0], out var slot) ? slot : null;

    public static bool IsInSlot(AttachmentSlot slot, string id)
    {
        if (slot == AttachmentSlot.Magazine && string.Equals(id, "sks_a5_mag", StringComparison.OrdinalIgnoreCase)) return true;
        return Occupies(id, slot);
    }

    public static IEnumerable<string> IdsInSlot(AttachmentSlot slot)
    {
        foreach (var def in All) if (Occupies(def.Id, slot)) yield return def.Id;
        if (slot == AttachmentSlot.Magazine) yield return "sks_a5_mag";
    }

    /// <summary>
    /// 护目镜基准：原版 autozoomgoggles 的前瞻强度（常量 5）按标称 3x 对齐（用户实机定标 2026-12-11）。
    /// 倍镜实际强度 = 原版常量 5 × ZoomFactor，所以 3x 档恰好等于护目镜。
    /// </summary>
    public const float GogglesBaselineNominal = 3f;

    /// <summary>标称倍率 → 强度系数（3x = 1.0 = 护目镜；4x ≈ 1.33；6x = 2.0；8x ≈ 2.67）。</summary>
    public static float ZoomFactorFor(float nominal) => nominal / GogglesBaselineNominal;

    public static bool HasZoom(string id) => TryGet(id, out var def) && def.ZoomFactors.Length > 0;

    public static bool Occupies(string id, AttachmentSlot slot) =>
        // sks_a5_mag 没有 AttachmentDef（它是弹匣物品），但确实占 Magazine 槽：
        // 旧实现靠 MagSlotIds 同时包含两个 id 来互斥，抽取后必须在这里补上，否则弹匣槽互斥失效。
        (slot == AttachmentSlot.Magazine && string.Equals(id, "sks_a5_mag", StringComparison.OrdinalIgnoreCase))
        || (TryGet(id, out var def) && Array.IndexOf(def.Slots, slot.ToString()) >= 0);
}
