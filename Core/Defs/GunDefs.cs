// ============================================================================
// W2 第四批：枪械数据定义（15 把枪）。
//
// 数值逐字照搬各 *ItemSystem.cs 的 const 与 CloneItemInfo / ConfigureSpawnedItem。
// 每把枪的**贴图 pivot / PPU 都不同**（0.30~0.75、10~28），直接影响持枪外观，
// 必须逐项保留，不能套用 WeaponAssets 的归一化 PPU（旧链路里这些枪的图标
// 由各自 RegisterWithCUCoreLib / ConfigureSpawnedItem 覆盖，归一化值不生效）。
//
// GunScript 数值经 CUCoreLib 官方 GunProperties 表达（Awake 一次注册），
// 模板字段（category / slotRotation / rotSpeed / useAction / combineable）
// 由 Runtime/Simulation/GunTemplateFields 在 Item.SetupItems 时从 rifle/pistol/shotgun 补齐，
// 其中 useAction 必须复制原版枪的回调，否则左键不会设置 triggerPressed。
//
// 保留在 Framework 的枪械专属逻辑（本批不动）：
//  - SKS 的配件驱动贴图切换（sks_10 / sks_a5 / sks_integral）→ Runtime/Simulation/GunConfiguration
//    里的命名钩子；
//  - M4A1 / AKM 的弹鼓贴图、GunVisualComposer / M4VisualComposer 合成 → W3；
//  - 消音音效预载（SuppressorSystem.TryLoad*SilencedSound）→ 保留为钩子。
// ============================================================================

using System;

namespace CUTarkovWeaponMod.Core.Defs;

/// <summary>枪械定义：GunScript 数值、物品表数值、贴图与音效。</summary>
public sealed class GunDef
{
    public string Id { get; init; } = "";
    /// <summary>原版 prefab：rifle / pistol / shotgun。</summary>
    public string TemplateId { get; init; } = "rifle";
    public string AmmoType { get; init; } = AmmoTypes.Rifle;
    /// <summary>Pump=0 / SemiAuto=1 / Auto=2；null 表示沿用 prefab（手枪、AA12、MP133）。</summary>
    public int? FiringMode { get; init; }
    /// <summary>SKS 专属：Direct feed 允许子弹直接压入弹仓。</summary>
    public bool DirectFeed { get; init; }

    public int MagCapacity { get; init; }
    public float KnockBack { get; init; }
    public float AnimalDamage { get; init; }
    public float StructureDamage { get; init; }
    public float Loudness { get; init; }
    public int ShotsPerFire { get; init; } = 1;
    public float VerticalSpread { get; init; }
    public float ConditionLossPerShot { get; init; }
    public float DesiredGasTime { get; init; }

    public float Weight { get; init; }
    public int Value { get; init; }
    public int Recognition { get; init; }
    /// <summary>只有 AKM 是 true，其余 14 把都是 false。</summary>
    public bool DestroyAtZeroCondition { get; init; }

    public string IconFile { get; init; } = "";
    public string NoMagIconFile { get; init; } = "";
    public float PivotX { get; init; } = 0.30f;
    public float PivotY { get; init; } = 0.5f;
    public float Ppu { get; init; } = 14f;
    /// <summary>弹鼓贴图（AKM 的 akm_x47、M4A1 的 m4a1_mag560），供视觉合成器使用。</summary>
    public string DrumIconFile { get; init; } = "";

    /// <summary>音效目录与文件名（不含 .wav）。</summary>
    public string SoundDir { get; init; } = "";
    public string FireSound { get; init; } = "";
    public string RackSound { get; init; } = "";
    public string UnrackSound { get; init; } = "";

    /// <summary>枪管 / 枪口火光偏移；null 表示不调整（手枪、P90）。</summary>
    public float? BarrelOffsetX { get; init; }
    public float MuzzleOffsetX { get; init; }

    /// <summary>无独立无匣贴图（霰弹枪与 SKS：normalSpriteNoMag = 主贴图）。</summary>
    public bool NoMagIconIsBaseIcon { get; init; }
    /// <summary>SKS：按已装配件切换贴图并重建合成。</summary>
    public bool UsesSksAttachmentVisuals { get; init; }
    /// <summary>生成时预载对应消音音效（AXMC / AKM）。</summary>
    public string PreloadSilencedSound { get; init; } = "";
}

/// <summary>15 把枪。</summary>
public static class GunDefs
{
    public static readonly GunDef[] All =
    {
        new()
        {
            Id = "axmc", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 0,
            MagCapacity = 10, KnockBack = 18f, AnimalDamage = 310f, StructureDamage = 299f,
            Loudness = 6f, ShotsPerFire = 1, VerticalSpread = 0.05f, ConditionLossPerShot = 0.7f,
            DesiredGasTime = 0f, Weight = 2.52f, Value = 59, Recognition = 8,
            IconFile = "guns/ax/axmc.png", NoMagIconFile = "guns/ax/axmc_magout.png",
            PivotX = 0.30f, Ppu = 13.2f, SoundDir = "ax",
            FireSound = "axmc_fire", RackSound = "axmc_open", UnrackSound = "axmc_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f, PreloadSilencedSound = "axmc",
        },
        new()
        {
            Id = "dvl10", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 0,
            MagCapacity = 10, KnockBack = 12f, AnimalDamage = 205f, StructureDamage = 180f,
            Loudness = 4.5f, ShotsPerFire = 1, VerticalSpread = 0.07f, ConditionLossPerShot = 0.6f,
            DesiredGasTime = 0.15f, Weight = 2.22f, Value = 46, Recognition = 8,
            IconFile = "guns/dvl10/dvl10.png", NoMagIconFile = "guns/dvl10/dvl10_magout.png",
            PivotX = 0.30f, Ppu = 14f, SoundDir = "dvl10",
            FireSound = "dvl10_fire", RackSound = "dvl10_open", UnrackSound = "dvl10_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f,
        },
        new()
        {
            Id = "akm", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 2,
            MagCapacity = 30, KnockBack = 4.5f, AnimalDamage = 120f, StructureDamage = 90f,
            Loudness = 3f, ShotsPerFire = 1, VerticalSpread = 0.08f, ConditionLossPerShot = 0.3f,
            DesiredGasTime = 0.1f, Weight = 2.1f, Value = 45, Recognition = 7,
            DestroyAtZeroCondition = true,
            IconFile = "guns/akm/akm.png", NoMagIconFile = "guns/akm/akm_magout.png",
            DrumIconFile = "guns/akm/akm_x47.png",
            PivotX = 0.35f, Ppu = 14f, SoundDir = "akm",
            FireSound = "akm_fire", RackSound = "akm_open", UnrackSound = "akm_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f, PreloadSilencedSound = "akm",
        },
        new()
        {
            Id = "deagle", TemplateId = "pistol", AmmoType = AmmoTypes.Pistol,
            MagCapacity = 7, KnockBack = 20f, AnimalDamage = 110f, StructureDamage = 60f,
            Loudness = 5.5f, ShotsPerFire = 1, VerticalSpread = 0.17f, ConditionLossPerShot = 0.9f,
            DesiredGasTime = 0.1f, Weight = 1.02f, Value = 21, Recognition = 5,
            IconFile = "guns/deagle/deagle.png", NoMagIconFile = "guns/deagle/deagle_magout.png",
            PivotX = 0.30f, Ppu = 27f, SoundDir = "deagle",
            FireSound = "deagle_fire", RackSound = "deagle_open", UnrackSound = "deagle_close",
        },
        new()
        {
            Id = "glock17", TemplateId = "pistol", AmmoType = AmmoTypes.Pistol,
            MagCapacity = 17, KnockBack = 5f, AnimalDamage = 32f, StructureDamage = 20f,
            Loudness = 2f, ShotsPerFire = 1, VerticalSpread = 0.15f, ConditionLossPerShot = 0.7f,
            DesiredGasTime = 0.1f, Weight = 0.78f, Value = 13, Recognition = 7,
            IconFile = "guns/glock/glock.png", NoMagIconFile = "guns/glock/glock_magout.png",
            PivotX = 0.75f, PivotY = 0.75f, Ppu = 27f, SoundDir = "glock",
            FireSound = "glock_fire", RackSound = "glock_open", UnrackSound = "glock_close",
        },
        new()
        {
            Id = "m4a1", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 2,
            MagCapacity = 30, KnockBack = 3.7f, AnimalDamage = 90f, StructureDamage = 70f,
            Loudness = 2.7f, ShotsPerFire = 1, VerticalSpread = 0.08f, ConditionLossPerShot = 0.32f,
            DesiredGasTime = 0.09f, Weight = 2.04f, Value = 44, Recognition = 9,
            IconFile = "guns/m4/m4a1.png", NoMagIconFile = "guns/m4/m4a1_magout.png",
            DrumIconFile = "guns/m4/m4a1_mag560.png",
            PivotX = 0.30f, Ppu = 15.5f, SoundDir = "m4",
            FireSound = "m4_fire", RackSound = "m4_open", UnrackSound = "m4_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f,
        },
        new()
        {
            Id = "p90", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 2,
            MagCapacity = 50, KnockBack = 3.1f, AnimalDamage = 50f, StructureDamage = 35f,
            Loudness = 1.9f, ShotsPerFire = 1, VerticalSpread = 0.12f, ConditionLossPerShot = 0.28f,
            DesiredGasTime = 0.08f, Weight = 1.8f, Value = 42, Recognition = 10,
            IconFile = "guns/p90/p90.png", NoMagIconFile = "guns/p90/p90_magout.png",
            PivotX = 0.5f, Ppu = 20f, SoundDir = "p90",
            FireSound = "p90_fire", RackSound = "p90_open", UnrackSound = "p90_close",
        },
        new()
        {
            Id = "ump45", TemplateId = "rifle", AmmoType = AmmoTypes.Pistol, FiringMode = 2,
            MagCapacity = 25, KnockBack = 2.8f, AnimalDamage = 44f, StructureDamage = 27f,
            Loudness = 2.2f, ShotsPerFire = 1, VerticalSpread = 0.12f, ConditionLossPerShot = 0.33f,
            DesiredGasTime = 0.1f, Weight = 1.26f, Value = 35, Recognition = 7,
            IconFile = "guns/ump45/ump45.png", NoMagIconFile = "guns/ump45/ump45_magout.png",
            PivotX = 0.45f, Ppu = 12f, SoundDir = "ump45",
            FireSound = "ump_fire", RackSound = "ump_open", UnrackSound = "ump_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 0f,
        },
        new()
        {
            Id = "rpd", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 2,
            MagCapacity = 100, KnockBack = 4.8f, AnimalDamage = 100f, StructureDamage = 70f,
            Loudness = 3f, ShotsPerFire = 1, VerticalSpread = 0.15f, ConditionLossPerShot = 0.36f,
            DesiredGasTime = 0.1f, Weight = 3.6f, Value = 55, Recognition = 8,
            IconFile = "guns/rpd/rpd.png", NoMagIconFile = "guns/rpd/rpd_magout.png",
            PivotX = 0.30f, Ppu = 10f, SoundDir = "rpd",
            FireSound = "rpd_fire", RackSound = "rpd_open", UnrackSound = "rpd_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f,
        },
        new()
        {
            Id = "usp", TemplateId = "pistol", AmmoType = AmmoTypes.Pistol,
            MagCapacity = 12, KnockBack = 3.7f, AnimalDamage = 40f, StructureDamage = 42f,
            Loudness = 2.2f, ShotsPerFire = 1, VerticalSpread = 0.15f, ConditionLossPerShot = 0.4f,
            DesiredGasTime = 0.1f, Weight = 0.72f, Value = 14, Recognition = 6,
            IconFile = "guns/usp/usp.png", NoMagIconFile = "guns/usp/usp_magout.png",
            PivotX = 0.30f, Ppu = 27f, SoundDir = "usp",
            FireSound = "usp_fire", RackSound = "usp_open", UnrackSound = "usp_close",
        },
        new()
        {
            Id = "vss", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 2,
            MagCapacity = 30, KnockBack = 2.8f, AnimalDamage = 105f, StructureDamage = 88f,
            Loudness = 0.32f, ShotsPerFire = 1, VerticalSpread = 0.07f, ConditionLossPerShot = 0.5f,
            DesiredGasTime = 0.08f, Weight = 1.8f, Value = 50, Recognition = 7,
            IconFile = "guns/vss/vss.png", NoMagIconFile = "guns/vss/vss_magout.png",
            PivotX = 0.30f, Ppu = 14f, SoundDir = "vss",
            FireSound = "vss_fire", RackSound = "vss_open", UnrackSound = "vss_close",
            BarrelOffsetX = 3f, MuzzleOffsetX = 0f,
        },
        new()
        {
            Id = "aa12", TemplateId = "rifle", AmmoType = AmmoTypes.Shotgun,
            MagCapacity = 20, KnockBack = 6f, AnimalDamage = 41f, StructureDamage = 30f,
            Loudness = 3.3f, ShotsPerFire = 8, VerticalSpread = 0.22f, ConditionLossPerShot = 0.556f,
            DesiredGasTime = 0.21f, Weight = 2.5f, Value = 48, Recognition = 8,
            IconFile = "guns/aa12/aa12.png", NoMagIconFile = "guns/aa12/aa12_magout.png",
            PivotX = 0.45f, Ppu = 14f, SoundDir = "aa12",
            FireSound = "aa12_fire", RackSound = "aa12_open", UnrackSound = "aa12_close",
            BarrelOffsetX = 1.0f, MuzzleOffsetX = 1.5f,
        },
        new()
        {
            Id = "sks", TemplateId = "rifle", AmmoType = AmmoTypes.Rifle, FiringMode = 1,
            DirectFeed = true,
            MagCapacity = 10, KnockBack = 6f, AnimalDamage = 150f, StructureDamage = 100f,
            Loudness = 2.9f, ShotsPerFire = 1, VerticalSpread = 0.1f, ConditionLossPerShot = 0.6f,
            DesiredGasTime = 0.1f, Weight = 2.04f, Value = 20, Recognition = 8,
            IconFile = "guns/sks/sks_10.png", NoMagIconIsBaseIcon = true,
            PivotX = 0.30f, Ppu = 22.5f, SoundDir = "sks",
            FireSound = "sks_fire", RackSound = "sks_open", UnrackSound = "sks_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f, UsesSksAttachmentVisuals = true,
        },
        new()
        {
            Id = "mp133", TemplateId = "shotgun", AmmoType = AmmoTypes.Shotgun,
            MagCapacity = 4, KnockBack = 14f, AnimalDamage = 40f, StructureDamage = 30f,
            Loudness = 4f, ShotsPerFire = 8, VerticalSpread = 0.18f, ConditionLossPerShot = 2.0f,
            DesiredGasTime = 0f, Weight = 2.28f, Value = 27, Recognition = 6,
            IconFile = "guns/mp133/mp133.png", NoMagIconIsBaseIcon = true,
            PivotX = 0.35f, Ppu = 24f, SoundDir = "mp133",
            FireSound = "mp133_fire", RackSound = "mr133_open", UnrackSound = "mr133_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f,
        },
        new()
        {
            Id = "mp153", TemplateId = "shotgun", AmmoType = AmmoTypes.Shotgun, FiringMode = 1,
            MagCapacity = 8, KnockBack = 12f, AnimalDamage = 41f, StructureDamage = 30f,
            Loudness = 4f, ShotsPerFire = 8, VerticalSpread = 0.2f, ConditionLossPerShot = 1.0f,
            DesiredGasTime = 0.09f, Weight = 2.34f, Value = 37, Recognition = 6,
            IconFile = "guns/mp153/mp153.png", NoMagIconIsBaseIcon = true,
            PivotX = 0.30f, Ppu = 28f, SoundDir = "mp153",
            FireSound = "mp153_fire", RackSound = "mr153_open", UnrackSound = "mr153_close",
            BarrelOffsetX = 1.5f, MuzzleOffsetX = 2f,
        },
    };
}
