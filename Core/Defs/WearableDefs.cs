// ============================================================================
// W2 第二批：可穿戴护具数据定义（护甲 31 + 插板 2 + 头盔 9 + 面罩 2 = 44 条定义，
// 其中 ArmorPlateItemSystem 一个旧文件对应 cheapplate / advancedplate 两条）。
//
// 数值逐字照搬各 *ItemSystem.cs 的常量与 EnsureRegisteredInItemTable 方法体，
// 注释里的减伤百分比、重量、价值与代码不一致时以代码为准（附录 A）。
//
// 与旧实现的结构差异（不改变数值）：
//  - 10 份逐字相同的 *DualSlotPatch 收敛为 Runtime/Simulation 的一个通用 Postfix，
//    由 ArmoredRigDef 标记驱动；MBSS 的 Prefix + 真实弹挂优先 + 双重载版本单独保留。
//  - 7 份逐字相同的「1x1 透明占位图」收敛为一个共享 Sprite（名称不再带物品前缀）。
//  - 图标统一走 WeaponAssets：普通图标沿用归一化 PPU，穿戴图沿用旧 7 PPU
//    （头盔 / 面罩沿用 8.5 PPU 同图同值）。
// ============================================================================

using System;
using System.Collections.Generic;

namespace CUTarkovWeaponMod.Core.Defs;

/// <summary>可穿戴护具定义：护甲 / 胸挂 / 头盔 / 面罩共用一套字段。</summary>
public sealed class WearableDef
{
    /// <summary>原版 DecayType.NoDecayWhenNotWorn | NoDecayWhenStill。</summary>
    public const byte DecayFlags = 6;

    public string Id { get; init; } = "";
    public string IconFile { get; init; } = "";
    /// <summary>注册期 category：护甲 / 胸挂是 utility，头盔与面罩是 custom。</summary>
    public string Category { get; init; } = "utility";
    public string WearSlotId { get; init; } = "outertorso";
    public string DesiredWearLimb { get; init; } = "UpTorso";
    public int VisualOffset { get; init; } = 5;

    public float Weight { get; init; }
    public int Value { get; init; }
    public int Recognition { get; init; }
    /// <summary>减伤系数；0 表示不提供防护（胸挂）。旧代码全部无条件写 wearableArmor。</summary>
    public float Armor { get; init; }
    public float Isolation { get; init; }
    /// <summary>受击耐久损失倍率；null 表示旧代码不写该字段（胸挂）。</summary>
    public float? HitDurabilityLossMultiplier { get; init; }
    public bool DestroyAtZeroCondition { get; init; } = true;
    /// <summary>1 / 损坏秒数；null 表示不衰减。</summary>
    public float? DecayRatePerSecond { get; init; }
    /// <summary>TK Fast MT：仿 bikehelmet，不调 SetTags()。</summary>
    public bool SkipSetTags { get; init; }
    /// <summary>生成期是否重写 wearableHitDurabilityLossMultiplier（与旧代码逐条对应，见测试）。</summary>
    public bool SpawnWritesHitMultiplier { get; init; }
    /// <summary>生成期是否重写衰减字段（胸挂里只有部分物品这么做）。</summary>
    public bool SpawnWritesDecay { get; init; }
    /// <summary>TK Fast MT / 面罩：生成期把全部 wearable 字段同步到 item.Stats。</summary>
    public bool SpawnSyncsWearableStats { get; init; }
    /// <summary>TK Fast MT：移除 bruisekit 预制体上导致库存拖拽冻结的灯光组件。</summary>
    public bool StripPrefabLights { get; init; }

    /// <summary>
    /// 【世界图标】的旧 PPU；null 表示沿用 WeaponAssets 的归一化 PPU。
    /// v2.1.0 每个 *ItemSystem 手写 Sprite.Create 的 PPU：弹挂甲 / 护甲 / 胸挂 = 6，
    /// 头盔与面罩 = 8.5。归一化后弹挂甲 12x18 的图标会从 2.00x3.00 缩成 1.33x2.00，
    /// 头盔 26x12 的面罩会从 3.06x1.41 缩成 2.00x0.92，故必须以显式值恢复。
    /// 只影响掉在世界里的贴图；穿戴图（WornSprite / MultiWornSprites）另走各自 PPU。
    /// </summary>
    public float? IconPpu { get; init; }

    /// <summary>穿戴图文件；null 表示与普通图标同一张 PNG。</summary>
    public string? WornIconFile { get; init; }
    public float WornOffsetX { get; init; }
    public float WornOffsetY { get; init; }
    /// <summary>额外部位贴图：肢体名 → 文件（同一文件可对应多个肢体）。</summary>
    public IReadOnlyDictionary<string, string> ExtraWornFiles { get; init; } =
        new Dictionary<string, string>();
    public IReadOnlyDictionary<string, (float X, float Y)> ExtraWornOffsets { get; init; } =
        new Dictionary<string, (float, float)>();
    /// <summary>用 1x1 透明占位图占位的肢体（保证 secondaryLimbs 减伤生效但不显示贴图）。</summary>
    public string[] TransparentLimbs { get; init; } = Array.Empty<string>();

    /// <summary>容器参数；Capacity &lt;= 0 表示不是容器。</summary>
    public float ContainerCapacity { get; init; }
    public float ContainerMaxWeightPerItem { get; init; }
    public float ContainerEncumbrance { get; init; }

    /// <summary>弹挂甲：同时占用 outertorso 与 bandolier（由通用双槽位补丁投射）。</summary>
    public bool IsArmoredRig { get; init; }

    public float RotSpeed => (DecayRatePerSecond ?? 0f) * 100f;
    public float DecayMinutes => DecayRatePerSecond is { } r && r > 0f ? 1f / r / 60f : 0f;
    public string WornFile => WornIconFile ?? IconFile;
}

/// <summary>11 个弹挂甲（outertorso + bandolier 双槽位，带容器）。</summary>
public static class ArmoredRigDefs
{
    public static readonly WearableDef[] All =
    {
        new()
        {
            Id = "mbss", IconFile = "equipment/mbss.png", Weight = 1.5f, Value = 35, Recognition = 5,
            Armor = 1.0f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.25f,
            ContainerCapacity = 2f, ContainerMaxWeightPerItem = 1f, ContainerEncumbrance = 0.3f,
            IsArmoredRig = true, SpawnWritesHitMultiplier = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "tv115", IconFile = "equipment/tv115.png", Weight = 1.3f, Value = 37, Recognition = 5,
            Armor = 0.5576f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.2f,
            ContainerCapacity = 2.2f, ContainerMaxWeightPerItem = 1f, ContainerEncumbrance = 0.36f,
            DestroyAtZeroCondition = false, IsArmoredRig = true, SpawnWritesHitMultiplier = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "tv110", IconFile = "equipment/tv110.png", Weight = 3f, Value = 45, Recognition = 5,
            Armor = 1.0202f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.17f,
            ContainerCapacity = 3.2f, ContainerMaxWeightPerItem = 2f, ContainerEncumbrance = 0.4f,
            DestroyAtZeroCondition = false, IsArmoredRig = true, SpawnWritesHitMultiplier = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "sppcv2", IconFile = "equipment/sppcv2.png", WornIconFile = "equipment/sppcv2_up.png",
            WornOffsetY = -0.04f, Weight = 2.7f, Value = 44, Recognition = 5,
            Armor = 0.9531f, Isolation = 0.11f, HitDurabilityLossMultiplier = 0.17f,
            ContainerCapacity = 3f, ContainerMaxWeightPerItem = 2f, ContainerEncumbrance = 0.35f,
            DestroyAtZeroCondition = false, IsArmoredRig = true,
            ExtraWornFiles = new Dictionary<string, string> { ["DownTorso"] = "equipment/sppcv2_down.png" },
            ExtraWornOffsets = new Dictionary<string, (float, float)> { ["DownTorso"] = (0f, 0.04f) },
            IconPpu = 6f,
        },
        new()
        {
            Id = "mk4a", IconFile = "equipment/mk4a.png", WornIconFile = "equipment/mk4a_up.png",
            Weight = 3.7f, Value = 55, Recognition = 6,
            Armor = 0.7857f, Isolation = 0.13f, HitDurabilityLossMultiplier = 0.15f,
            ContainerCapacity = 3.5f, ContainerMaxWeightPerItem = 2f, ContainerEncumbrance = 0.35f,
            DestroyAtZeroCondition = false, IsArmoredRig = true, TransparentLimbs = new[] { "DownTorso" },
            ExtraWornFiles = new Dictionary<string, string>
            {
                ["UpArmF"] = "equipment/mk4a_arm.png", ["UpArmB"] = "equipment/mk4a_arm.png",
            },
            IconPpu = 6f,
        },
        new()
        {
            Id = "sieger", IconFile = "equipment/sieger.png", WornIconFile = "equipment/sieger_up.png",
            Weight = 5.2f, Value = 66, Recognition = 7,
            Armor = 1.1978f, Isolation = 0.13f, HitDurabilityLossMultiplier = 0.13f,
            ContainerCapacity = 5.5f, ContainerMaxWeightPerItem = 2f, ContainerEncumbrance = 0.3f,
            DestroyAtZeroCondition = false, IsArmoredRig = true,
            ExtraWornFiles = new Dictionary<string, string>
            {
                ["DownTorso"] = "equipment/sieger_down.png",
                ["UpArmF"] = "equipment/sieger_arm.png", ["UpArmB"] = "equipment/sieger_arm.png",
            },
            IconPpu = 6f,
        },
        new()
        {
            Id = "6b516", IconFile = "equipment/6b516.png", WornIconFile = "equipment/6b516_up.png",
            Weight = 4f, Value = 26, Recognition = 5,
            Armor = 0.4837f, Isolation = 0.16f, HitDurabilityLossMultiplier = 0.4f,
            ContainerCapacity = 1.3f, ContainerMaxWeightPerItem = 1f, ContainerEncumbrance = 0.60f,
            DestroyAtZeroCondition = false, IsArmoredRig = true, SpawnWritesHitMultiplier = true,
            TransparentLimbs = new[] { "DownTorso" },
            IconPpu = 6f,
        },
        new()
        {
            Id = "ttsk", IconFile = "equipment/ttsk.png", Weight = 3.5f, Value = 70, Recognition = 5,
            Armor = 1.8653f, Isolation = 0.08f, HitDurabilityLossMultiplier = 0.21f,
            ContainerCapacity = 2.5f, ContainerMaxWeightPerItem = 1f, ContainerEncumbrance = 0.5f,
            DestroyAtZeroCondition = false, IsArmoredRig = true, SpawnWritesHitMultiplier = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "avste", IconFile = "equipment/avste.png", Weight = 4.8f, Value = 69, Recognition = 5,
            Armor = 1.8653f, Isolation = 0.08f, HitDurabilityLossMultiplier = 0.24f,
            ContainerCapacity = 2f, ContainerMaxWeightPerItem = 0.75f, ContainerEncumbrance = 0.70f,
            DestroyAtZeroCondition = false, IsArmoredRig = true, SpawnWritesHitMultiplier = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "lv119", IconFile = "equipment/lv119.png", Weight = 4.8f, Value = 74, Recognition = 5,
            Armor = 1.8653f, Isolation = 0.11f, HitDurabilityLossMultiplier = 0.2f,
            ContainerCapacity = 4.4f, ContainerMaxWeightPerItem = 2f, ContainerEncumbrance = 0.34f,
            DestroyAtZeroCondition = false, IsArmoredRig = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "6b45", IconFile = "equipment/6b45.png", Weight = 4.4f, Value = 64, Recognition = 5,
            Armor = 1.2371f, Isolation = 0.11f, HitDurabilityLossMultiplier = 0.19f,
            ContainerCapacity = 4f, ContainerMaxWeightPerItem = 1.7f, ContainerEncumbrance = 0.40f,
            DestroyAtZeroCondition = false, IsArmoredRig = true, SpawnWritesHitMultiplier = true,
            TransparentLimbs = new[] { "DownTorso" },
            IconPpu = 6f,
        },
    };
}

/// <summary>11 个纯护甲（outertorso，无容器）+ 9 个头盔（hat）+ 2 个面罩（eyes）。</summary>
public static class WearableDefs
{
    public static readonly WearableDef[] All =
    {
        // ---- 纯护甲（无容器）----
        new()
        {
            Id = "drd", IconFile = "equipment/drd.png", Weight = 1.5f, Value = 24, Recognition = 4,
            Armor = 0.5576f, Isolation = 0.07f, HitDurabilityLossMultiplier = 0.27f,
            DecayRatePerSecond = 1.0f / 19800.0f,
            IconPpu = 6f,
        },
        new()
        {
            Id = "mfun", IconFile = "equipment/mfun.png", Weight = 1.6f, Value = 24, Recognition = 4,
            Armor = 0.5974f, Isolation = 0.07f, HitDurabilityLossMultiplier = 0.25f,
            DecayRatePerSecond = 1.0f / 19800.0f, SpawnWritesHitMultiplier = true, SpawnWritesDecay = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "paca", IconFile = "equipment/paca.png", Weight = 1.3f, Value = 17, Recognition = 4,
            Armor = 0.3231f, Isolation = 0.07f, HitDurabilityLossMultiplier = 0.3f,
            // PACA 的 DecayRatePerSecond 字段存在但注册与生成都不写衰减，保持原样。
            IconPpu = 6f,
        },
        new()
        {
            Id = "thor", IconFile = "equipment/thor.png", Weight = 2.7f, Value = 36, Recognition = 4,
            Armor = 1.0877f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.15f,
            DestroyAtZeroCondition = false, SpawnWritesHitMultiplier = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "trooper", IconFile = "equipment/Trooper.png", Weight = 3.2f, Value = 37, Recognition = 4,
            Armor = 1.1978f, Isolation = 0.06f, HitDurabilityLossMultiplier = 0.17f,
            DestroyAtZeroCondition = false, SpawnWritesHitMultiplier = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "6b13", IconFile = "equipment/6b13.png", Weight = 3f, Value = 44, Recognition = 4,
            Armor = 1.1978f, Isolation = 0.11f, HitDurabilityLossMultiplier = 0.21f,
            DestroyAtZeroCondition = false, TransparentLimbs = new[] { "DownTorso" },
            IconPpu = 6f,
        },
        new()
        {
            Id = "gzhel_k", IconFile = "equipment/GZHEL_K.png", Weight = 4.7f, Value = 53, Recognition = 5,
            Armor = 1.4155f, Isolation = 0.08f, HitDurabilityLossMultiplier = 0.2f,
            DestroyAtZeroCondition = false, TransparentLimbs = new[] { "DownTorso" },
            IconPpu = 6f,
        },
        new()
        {
            Id = "redut_t5", IconFile = "equipment/RedutT5.png", WornIconFile = "equipment/RedutT5_up.png",
            Weight = 5f, Value = 67, Recognition = 5,
            Armor = 1.2831f, Isolation = 0.17f, HitDurabilityLossMultiplier = 0.15f,
            DestroyAtZeroCondition = false,
            ExtraWornFiles = new Dictionary<string, string>
            {
                ["DownTorso"] = "equipment/RedutT5_down.png",
                ["UpArmF"] = "equipment/RedutT5_arm.png", ["UpArmB"] = "equipment/RedutT5_arm.png",
                ["ThighF"] = "equipment/RedutT5_thigh.png", ["ThighB"] = "equipment/RedutT5_thigh.png",
            },
            IconPpu = 6f,
        },
        new()
        {
            Id = "6b43", IconFile = "equipment/6b43.png", WornIconFile = "equipment/6b43_up.png",
            Weight = 6f, Value = 75, Recognition = 5,
            Armor = 2.3333f, Isolation = 0.22f, HitDurabilityLossMultiplier = 0.14f,
            DestroyAtZeroCondition = false,
            ExtraWornFiles = new Dictionary<string, string>
            {
                ["DownTorso"] = "equipment/6b43_down.png",
                ["UpArmF"] = "equipment/6b43_arm.png", ["UpArmB"] = "equipment/6b43_arm.png",
            },
            IconPpu = 6f,
        },
        new()
        {
            Id = "hpc", IconFile = "equipment/hpc.png", Weight = 2.1f, Value = 50, Recognition = 4,
            Armor = 1.6808f, Isolation = 0.04f, HitDurabilityLossMultiplier = 0.23f,
            DestroyAtZeroCondition = false,
            IconPpu = 6f,
        },
        new()
        {
            Id = "hgrid", IconFile = "equipment/HGrid.png", Weight = 2f, Value = 64, Recognition = 5,
            Armor = 1.8653f, Isolation = 0.08f, HitDurabilityLossMultiplier = 0.35f,
            DestroyAtZeroCondition = false,
            IconPpu = 6f,
        },
        new()
        {
            Id = "slick", IconFile = "equipment/slick.png", Weight = 4.6f, Value = 66, Recognition = 5,
            Armor = 1.8653f, Isolation = 0.08f, HitDurabilityLossMultiplier = 0.21f,
            DestroyAtZeroCondition = false,
            IconPpu = 6f,
        },

        // ---- 头盔（hat / Head / visualOffset 8 / custom，8.5 PPU 同图同值）----
        new()
        {
            Id = "6b47", IconFile = "equipment/6b47.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 0.4f, Value = 38, Recognition = 7,
            Armor = 1.334f, Isolation = 0.11f, HitDurabilityLossMultiplier = 0.4f,
            SpawnWritesHitMultiplier = true,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "calman", IconFile = "equipment/calman.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 0.35f, Value = 40, Recognition = 7,
            Armor = 1.334f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.39f,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "exfil", IconFile = "equipment/exfil.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 0.65f, Value = 46, Recognition = 7,
            Armor = 1.59f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.36f,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "fastmt", IconFile = "equipment/fastmt.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 0.5f, Value = 44, Recognition = 7,
            Armor = 1.596f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.39f,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "ryst", IconFile = "equipment/ryst.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 1.2f, Value = 55, Recognition = 7,
            Armor = 3.381f, Isolation = 0.2f, HitDurabilityLossMultiplier = 0.33f,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "ssh68", IconFile = "equipment/ssh68.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 0.6f, Value = 36, Recognition = 7,
            Armor = 1.247f, Isolation = 0.11f, HitDurabilityLossMultiplier = 0.45f,
            SpawnWritesHitMultiplier = true,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "ulach", IconFile = "equipment/ulach.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 0.55f, Value = 48, Recognition = 7,
            Armor = 1.898f, Isolation = 0.1f, HitDurabilityLossMultiplier = 0.35f,
            SpawnWritesHitMultiplier = true,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "tkfastmt", IconFile = "equipment/tkfastmt.png", Category = "custom", WearSlotId = "hat",
            DesiredWearLimb = "Head", VisualOffset = 8, Weight = 0.8f, Value = 15, Recognition = 6,
            Armor = 1f, Isolation = 0.08f, HitDurabilityLossMultiplier = 0.8f,
            SkipSetTags = true, SpawnSyncsWearableStats = true, StripPrefabLights = true,
            IconPpu = 8.5f,
        },

        // ---- 面罩（eyes / Head / visualOffset 6 / custom）----
        new()
        {
            Id = "fastvisor", IconFile = "equipment/fastvisor.png", Category = "custom", WearSlotId = "eyes",
            DesiredWearLimb = "Head", VisualOffset = 6, Weight = 0.2f, Value = 20, Recognition = 8,
            Armor = 0.0526f, Isolation = 0f, HitDurabilityLossMultiplier = 0.65f,
            SpawnSyncsWearableStats = true,
            IconPpu = 8.5f,
        },
        new()
        {
            Id = "fastvisor2", IconFile = "equipment/fastvisor2.png", Category = "custom", WearSlotId = "eyes",
            DesiredWearLimb = "Head", VisualOffset = 6, Weight = 0.35f, Value = 32, Recognition = 8,
            Armor = 0.0638f, Isolation = 0f, HitDurabilityLossMultiplier = 0.4f,
            SpawnSyncsWearableStats = true,
            IconPpu = 8.5f,
        },
    };
}

/// <summary>8 个胸挂（bandolier，无护甲值，带容器与衰减）。</summary>
public static class ChestRigDefs
{
    public static readonly WearableDef[] All =
    {
        new()
        {
            Id = "blackrock", IconFile = "equipment/BlackRock.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 2f, Value = 41, Recognition = 4, Isolation = 0.04f,
            ContainerCapacity = 4.7f, ContainerMaxWeightPerItem = 1.8f, ContainerEncumbrance = 0.35f,
            DecayRatePerSecond = 1.0f / 25200.0f,
            IconPpu = 6f,
        },
        new()
        {
            Id = "bankrobber", IconFile = "equipment/bankrobber.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 0.6f, Value = 24, Recognition = 3, Isolation = 0.02f,
            ContainerCapacity = 2.5f, ContainerMaxWeightPerItem = 1f, ContainerEncumbrance = 0.54f,
            DecayRatePerSecond = 1.0f / 21600.0f, SpawnWritesDecay = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "commando", IconFile = "equipment/Commando.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 1.5f, Value = 34, Recognition = 5, Isolation = 0.02f,
            ContainerCapacity = 4f, ContainerMaxWeightPerItem = 1.2f, ContainerEncumbrance = 0.45f,
            DecayRatePerSecond = 1.0f / 27000.0f,
            IconPpu = 6f,
        },
        new()
        {
            Id = "idea", IconFile = "equipment/idea.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 0.2f, Value = 16, Recognition = 3, Isolation = 0.02f,
            ContainerCapacity = 2f, ContainerMaxWeightPerItem = 1f, ContainerEncumbrance = 0.60f,
            DecayRatePerSecond = 1.0f / 14400.0f,
            IconPpu = 6f,
        },
        new()
        {
            Id = "lbcr", IconFile = "equipment/LBCR.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 1.6f, Value = 36, Recognition = 5, Isolation = 0.02f,
            ContainerCapacity = 4.2f, ContainerMaxWeightPerItem = 2f, ContainerEncumbrance = 0.40f,
            DecayRatePerSecond = 1.0f / 27000.0f,
            IconPpu = 6f,
        },
        new()
        {
            Id = "type56", IconFile = "equipment/type56.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 0.5f, Value = 27, Recognition = 4, Isolation = 0.03f,
            ContainerCapacity = 3.5f, ContainerMaxWeightPerItem = 1f, ContainerEncumbrance = 0.54f,
            DecayRatePerSecond = 1.0f / 25200.0f, SpawnWritesDecay = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "umka", IconFile = "equipment/umka.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 1.7f, Value = 31, Recognition = 4, Isolation = 0.14f,
            ContainerCapacity = 4f, ContainerMaxWeightPerItem = 1.5f, ContainerEncumbrance = 0.55f,
            DecayRatePerSecond = 1.0f / 21600.0f, SpawnWritesDecay = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "wtchestrig", IconFile = "equipment/WTchestrig.png", WearSlotId = "bandolier",
            VisualOffset = 6, Weight = 0.9f, Value = 27, Recognition = 4, Isolation = 0.02f,
            ContainerCapacity = 3.5f, ContainerMaxWeightPerItem = 1.5f, ContainerEncumbrance = 0.55f,
            DecayRatePerSecond = 1.0f / 23400.0f, SpawnWritesDecay = true,
            IconPpu = 6f,
        },
    };
}

/// <summary>防弹插板定义（配方材料，非可穿戴）。</summary>
public sealed class ArmorPlateDef
{
    public string Id { get; init; } = "";
    public string IconFile { get; init; } = "";
    public float Weight { get; init; }
    public int Value { get; init; }
    public const int Recognition = 2;
    /// <summary>旧 ArmorPlateItemSystem 的固定 32 PPU（64x64 PNG，归一化也是 32，显式记录避免漂移）。</summary>
    public const float IconPpu = 32f;
}

/// <summary>插板表（2 个，原 ArmorPlateItemSystem 一个文件注册两条）。</summary>
public static class ArmorPlateDefs
{
    public static readonly ArmorPlateDef[] All =
    {
        new() { Id = "cheapplate", IconFile = "equipment/cheapplate.png", Weight = 0.5f, Value = 10 },
        new() { Id = "advancedplate", IconFile = "equipment/advancedplate.png", Weight = 0.3f, Value = 22 },
    };
}
