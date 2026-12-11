// ============================================================================
// Core/Defs —— v3 W2 数据定义层。
// 只依赖 System / System.Collections.Generic，不引用 Unity / 游戏 / CUCoreLib / BepInEx，
// 由 tests/CUTarkovWeaponMod.Tests 通过 <Compile Link> 直接编译同一份生产源码，
// 因此数值核对测试跑的是真实定义而不是副本。
//
// 数值口径（docs/REWRITE_PLAN_V3.md 第六节决定 4）：全部从各 *ItemSystem.cs 的
// EnsureRegisteredInItemTable / ConfigureSpawnedItem 方法体逐字照搬，
// 物品表 Core/WeaponItemSpec.cs 里的推断值（Weight/Value/Recognition/SpawnFrequency）
// 一律不用。注释与代码不一致时以代码为准，差异记进 REWRITE_PLAN_V3.md 附录 A。
// ============================================================================

using System;

namespace CUTarkovWeaponMod.Core.Defs;

/// <summary>食物吃完后的销毁方式（与旧 useAction 逐字对应，不改行为）。</summary>
public enum FoodConsumeKind
{
    /// <summary>扣 condition，归零时在回调内显式归零并 Destroy。</summary>
    ConditionThenDestroy,
    /// <summary>扣 condition，不在回调内销毁（交给原版 destroyAtZeroCondition）。</summary>
    ConditionOnly,
    /// <summary>一次性食物：不碰 condition，直接 Destroy。</summary>
    DestroyImmediately,
}

/// <summary>食物定义：饱食 / 水分 / 心情 / 患病 / 体重、腐坏分钟数、每次食用扣的耐久。</summary>
public sealed class FoodDef
{
    public string Id { get; init; } = "";
    /// <summary>旧 EnsureRegisteredInItemTable 里的英文字面量名称（本地化覆盖前）。</summary>
    public string DisplayName { get; init; } = "";
    public float Weight { get; init; }
    public int Value { get; init; }
    public int Recognition { get; init; }
    public float DecayMinutes { get; init; }
    public bool ScaleWeightWithCondition { get; init; }
    public string IconFile { get; init; } = "";

    /// <summary>
    /// 【世界图标】的旧 PPU；null 表示沿用 WeaponAssets 的归一化 PPU。
    /// v2.1.0 各 *ItemSystem 手写 16（MRE 是 8）；归一化后 15x16 的图标会变成 2 个世界单位。
    /// </summary>
    public float? IconPpu { get; init; }

    public float Nutrition { get; init; }
    /// <summary>Body.Eat 的第二个参数（体重）。</summary>
    public float EatWeight { get; init; }
    /// <summary>加到 body.thirst 上的量（负值 = 更渴），与旧代码符号一致。</summary>
    public float ThirstDelta { get; init; }
    public float HappinessDelta { get; init; }
    public float SicknessDelta { get; init; }
    public string SoundId { get; init; } = "eatCrunch";
    public float ConditionCost { get; init; }
    public FoodConsumeKind Consume { get; init; }
    /// <summary>旧回调里是否有 `if (item.condition &lt;= 0f) return;` 前置判断。</summary>
    public bool RequirePositiveCondition { get; init; }
}

/// <summary>食物表（11 个，与 v2.1.0 数量一致）。</summary>
public static class FoodDefs
{
    public static readonly FoodDef[] All =
    {
        new()
        {
            Id = "alyonka", DisplayName = "Alyonka Chocolate Bar",
            Weight = 0.18f, Value = 7, Recognition = 4, DecayMinutes = 150f,
            ScaleWeightWithCondition = true, IconFile = "foods/alyonka.png",
            Nutrition = 5f, EatWeight = 0.13f, ThirstDelta = -3f, HappinessDelta = 1.8f,
            SicknessDelta = 19f, SoundId = "eatCrunch", ConditionCost = 0.2f,
            Consume = FoodConsumeKind.ConditionThenDestroy,
            IconPpu = 16f,
        },
        new()
        {
            Id = "tarker", DisplayName = "Tarker Beef Jerky",
            Weight = 0.15f, Value = 8, Recognition = 4, DecayMinutes = 0f,
            ScaleWeightWithCondition = true, IconFile = "foods/tarker.png",
            Nutrition = 6f, EatWeight = 0.12f, ThirstDelta = -2f, HappinessDelta = 1.3f,
            SicknessDelta = 0f, SoundId = "eatFlesh", ConditionCost = 0.334f,
            Consume = FoodConsumeKind.ConditionThenDestroy,
            IconPpu = 16f,
        },
        new()
        {
            Id = "slickers", DisplayName = "Slickers Energy Bar",
            Weight = 0.15f, Value = 5, Recognition = 4, DecayMinutes = 240f,
            ScaleWeightWithCondition = true, IconFile = "foods/slickers.png",
            Nutrition = 7f, EatWeight = 0.15f, ThirstDelta = -3f, HappinessDelta = 2f,
            SicknessDelta = 22f, SoundId = "eatCrunch", ConditionCost = 0.5f,
            Consume = FoodConsumeKind.ConditionThenDestroy,
            IconPpu = 16f,
        },
        new()
        {
            Id = "sugar", DisplayName = "Pack of Sugar",
            Weight = 0.5f, Value = 13, Recognition = 4, DecayMinutes = 600f,
            ScaleWeightWithCondition = true, IconFile = "foods/sugar.png",
            Nutrition = 6f, EatWeight = 0.12f, ThirstDelta = -4f, HappinessDelta = -0.2f,
            SicknessDelta = 2f, SoundId = "eatCrunch", ConditionCost = 0.125f,
            Consume = FoodConsumeKind.ConditionThenDestroy,
            IconPpu = 16f,
        },
        new()
        {
            Id = "peas", DisplayName = "Canned Peas",
            Weight = 0.8f, Value = 8, Recognition = 4, DecayMinutes = 900f,
            ScaleWeightWithCondition = true, IconFile = "foods/peas.png",
            Nutrition = 6f, EatWeight = 0.02f, ThirstDelta = 4f, HappinessDelta = 0.2f,
            SicknessDelta = 0f, SoundId = "eatFlesh", ConditionCost = 0.334f,
            Consume = FoodConsumeKind.ConditionOnly, RequirePositiveCondition = true,
            IconPpu = 16f,
        },
        new()
        {
            Id = "mre", DisplayName = "MRE Field Ration",
            Weight = 1f, Value = 23, Recognition = 4, DecayMinutes = 0f,
            ScaleWeightWithCondition = true, IconFile = "foods/mre.png",
            Nutrition = 20f, EatWeight = 0.2f, ThirstDelta = 3f, HappinessDelta = 1.5f,
            SicknessDelta = 0f, SoundId = "eatFlesh", ConditionCost = 0.334f,
            Consume = FoodConsumeKind.ConditionOnly, RequirePositiveCondition = true,
            IconPpu = 8f,
        },
        new()
        {
            Id = "iskra", DisplayName = "Iskra Field Ration",
            Weight = 0.9f, Value = 27, Recognition = 4, DecayMinutes = 0f,
            ScaleWeightWithCondition = true, IconFile = "foods/iskra.png",
            Nutrition = 23f, EatWeight = 0.25f, ThirstDelta = 5f, HappinessDelta = 2f,
            SicknessDelta = 0f, SoundId = "eatFlesh", ConditionCost = 0.334f,
            Consume = FoodConsumeKind.ConditionOnly, RequirePositiveCondition = true,
            IconPpu = 16f,
        },
        new()
        {
            Id = "cookednoodles", DisplayName = "Cooked Noodles",
            Weight = 0.7f, Value = 0, Recognition = 4, DecayMinutes = 120f,
            ScaleWeightWithCondition = true, IconFile = "foods/cookednoodles.png",
            Nutrition = 13f, EatWeight = 0.14f, ThirstDelta = 7f, HappinessDelta = 1.5f,
            SicknessDelta = 0f, SoundId = "eatFlesh", ConditionCost = 0.5f,
            Consume = FoodConsumeKind.ConditionOnly, RequirePositiveCondition = true,
            IconPpu = 16f,
        },
        new()
        {
            Id = "noodles", DisplayName = "Instant Noodles",
            Weight = 0.3f, Value = 6, Recognition = 4, DecayMinutes = 1440f,
            ScaleWeightWithCondition = true, IconFile = "foods/noodles.png",
            Nutrition = 10f, EatWeight = 0.1f, ThirstDelta = -5f, HappinessDelta = 0.2f,
            SicknessDelta = 0f, SoundId = "eatCrunch", ConditionCost = 0.5f,
            Consume = FoodConsumeKind.ConditionOnly, RequirePositiveCondition = true,
            IconPpu = 16f,
        },
        new()
        {
            Id = "crackers", DisplayName = "Military Crackers",
            Weight = 0.2f, Value = 2, Recognition = 4, DecayMinutes = 0f,
            ScaleWeightWithCondition = false, IconFile = "foods/crackers.png",
            Nutrition = 3f, EatWeight = 0.08f, ThirstDelta = -1f, HappinessDelta = 0.5f,
            SicknessDelta = 0f, SoundId = "eatCrunch", ConditionCost = 0f,
            Consume = FoodConsumeKind.DestroyImmediately,
            IconPpu = 16f,
        },
        new()
        {
            Id = "croutons", DisplayName = "Rye Croutons",
            Weight = 0.2f, Value = 3, Recognition = 4, DecayMinutes = 0f,
            ScaleWeightWithCondition = false, IconFile = "foods/croutons.png",
            Nutrition = 6f, EatWeight = 0.08f, ThirstDelta = -3f, HappinessDelta = 1f,
            SicknessDelta = 0f, SoundId = "eatCrunch", ConditionCost = 0f,
            Consume = FoodConsumeKind.DestroyImmediately,
            IconPpu = 16f,
        },
    };
}

/// <summary>
/// 背包定义。11 个背包共享同一套结构：back 槽位、UpTorso、visualOffset 4、
/// 保温 0.02、受击耐久倍率 0（文件头注释把它写成 RippableAmount，见附录 A）、
/// tags=rippable、NoDecayWhenNotWorn|NoDecayWhenStill。
/// </summary>
public sealed class BackpackDef
{
    /// <summary>原版 ItemInfo.DecayType 的两个标志位（NoDecayWhenNotWorn=2 | NoDecayWhenStill=4）。</summary>
    public const byte DecayFlags = 6;
    public const float Isolation = 0.02f;
    public const float HitDurabilityLossMultiplier = 0f;
    public const int VisualOffset = 4;
    public const string SlotId = "back";
    public const string WearLimb = "UpTorso";

    public string Id { get; init; } = "";
    public float Weight { get; init; }
    public int Value { get; init; }
    public int Recognition { get; init; }
    public float Capacity { get; init; }
    public float MaxWeightPerItem { get; init; }
    /// <summary>直接写进 Container.encumberanceMult 的乘数（0.44 = 减免 56%）。</summary>
    public float EncumbranceMultiplier { get; init; }
    public float RippableAmount { get; init; }
    /// <summary>1 / 损坏秒数；rotSpeed = 本值 * 100，decayMinutes = 1 / 本值 / 60。</summary>
    public float DecayRatePerSecond { get; init; }
    public string IconFile { get; init; } = "";

    /// <summary>
    /// 【世界图标】的旧 PPU；null 表示沿用 WeaponAssets 的归一化 PPU。
    /// v2.1.0 各 *ItemSystem 手写 6（穿戴图是 7）；归一化后 24x24 的背包会从 4.00x4.00 缩成 2.00x2.00。
    /// </summary>
    public float? IconPpu { get; init; }

    /// <summary>
    /// 旧 EnsureRegisteredInItemTable 是否写衰减字段。6lbt2670 是唯一的例外：
    /// 注册时不写、只在 ConfigureSpawnedItem 里写，迁移后保持这个差异。
    /// </summary>
    public bool RegisterDecay { get; init; } = true;
    /// <summary>6lbt2670 专属：从原版 medkit 预制体复制 tagRestriction（静态无法枚举标签）。</summary>
    public bool CopyMedkitTagRestriction { get; init; }

    public float RotSpeed => DecayRatePerSecond * 100f;
    public float DecayMinutes => 1f / DecayRatePerSecond / 60f;
}

/// <summary>背包表（11 个）。</summary>
public static class BackpackDefs
{
    public static readonly BackpackDef[] All =
    {
        new()
        {
            Id = "daypack", Weight = 0.5f, Value = 30, Recognition = 3,
            Capacity = 5.5f, MaxWeightPerItem = 3f, EncumbranceMultiplier = 0.44f,
            RippableAmount = 7f, DecayRatePerSecond = 1.0f / 21600.0f,
            IconFile = "equipment/daypack.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "berkut", Weight = 0.6f, Value = 30, Recognition = 3,
            Capacity = 5f, MaxWeightPerItem = 4f, EncumbranceMultiplier = 0.45f,
            RippableAmount = 6f, DecayRatePerSecond = 1.0f / 21600.0f,
            IconFile = "equipment/berkut.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "scavpack", Weight = 0.9f, Value = 25, Recognition = 3,
            Capacity = 4.8f, MaxWeightPerItem = 3f, EncumbranceMultiplier = 0.50f,
            RippableAmount = 5f, DecayRatePerSecond = 1.0f / 18000.0f,
            IconFile = "equipment/scavpack.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "mysteryranch2day", Weight = 0.8f, Value = 35, Recognition = 3,
            Capacity = 5f, MaxWeightPerItem = 4.2f, EncumbranceMultiplier = 0.35f,
            RippableAmount = 7f, DecayRatePerSecond = 1.0f / 21600.0f,
            IconFile = "equipment/mysteryranch2day.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "pilgrim", Weight = 1.6f, Value = 40, Recognition = 3,
            Capacity = 7f, MaxWeightPerItem = 4.5f, EncumbranceMultiplier = 0.40f,
            RippableAmount = 8f, DecayRatePerSecond = 1.0f / 21600.0f,
            IconFile = "equipment/pilgrim.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "ssoattack2", Weight = 1.5f, Value = 42, Recognition = 3,
            Capacity = 7.2f, MaxWeightPerItem = 5.5f, EncumbranceMultiplier = 0.34f,
            RippableAmount = 8f, DecayRatePerSecond = 1.0f / 28080.0f,
            IconFile = "equipment/ssoattack2.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "6sh118", Weight = 3.0f, Value = 50, Recognition = 3,
            Capacity = 14.2f, MaxWeightPerItem = 8.5f, EncumbranceMultiplier = 0.30f,
            RippableAmount = 10f, DecayRatePerSecond = 1.0f / 31680.0f,
            IconFile = "equipment/6sh118.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "6lbt2670", Weight = 2.5f, Value = 45, Recognition = 3,
            Capacity = 10.0f, MaxWeightPerItem = 3.0f, EncumbranceMultiplier = 0.40f,
            RippableAmount = 6f, DecayRatePerSecond = 1.0f / 25200.0f,
            IconFile = "equipment/6lbt2670.png",
            RegisterDecay = false, CopyMedkitTagRestriction = true,
            IconPpu = 6f,
        },
        new()
        {
            Id = "lk3f", Weight = 0.6f, Value = 15, Recognition = 2,
            Capacity = 4.4f, MaxWeightPerItem = 2f, EncumbranceMultiplier = 0.55f,
            RippableAmount = 5f, DecayRatePerSecond = 1.0f / 14400.0f,
            IconFile = "equipment/lk3f.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "partizan", Weight = 0.4f, Value = 35, Recognition = 3,
            Capacity = 5.5f, MaxWeightPerItem = 3f, EncumbranceMultiplier = 0.64f,
            RippableAmount = 6f, DecayRatePerSecond = 1.0f / 21600.0f,
            IconFile = "equipment/partizan.png",
            IconPpu = 6f,
        },
        new()
        {
            Id = "readypack", Weight = 0.6f, Value = 20, Recognition = 2,
            Capacity = 4.8f, MaxWeightPerItem = 2.2f, EncumbranceMultiplier = 0.50f,
            RippableAmount = 5f, DecayRatePerSecond = 1.0f / 16920.0f,
            IconFile = "equipment/readypack.png",
            IconPpu = 6f,
        },
    };
}

/// <summary>钥匙卡定义（3 张，数值完全相同；读卡器扣耐久仍在各地堡文件里）。</summary>
public sealed class KeycardDef
{
    public string Id { get; init; } = "";
    public string IconFile { get; init; } = "";

    /// <summary>
    /// 【世界图标】的旧 PPU；null 表示沿用 WeaponAssets 的归一化 PPU。
    /// v2.1.0 各 *ItemSystem 手写 18 / 18 / 14；归一化后 18x18 的卡会变成 2.00x2.00（偏大）。
    /// </summary>
    public float? IconPpu { get; init; }

    /// <summary>WModLoc.Tr 的中文回退文本（Lang 缺失时与 v2.1.0 显示一致）。</summary>
    public string FallbackName { get; init; } = "";
    public string FallbackDescription { get; init; } = "";

    public const float Weight = 0.05f;
    public const int Value = 100;
    public const int Recognition = 5;
}

/// <summary>钥匙卡表。</summary>
public static class KeycardDefs
{
    public static readonly KeycardDef[] All =
    {
        new()
        {
            Id = "weaponroom_keycard", IconFile = "guns/card_weaponroom.png",
            FallbackName = "Terragroup-武器室房卡【武器室】",
            FallbackDescription = "Terragroup的武器室房卡，使用此卡可解锁Labs武器室。\n\n<color=#4fc3f7>每次使用损耗 2% 耐久</color>",
            IconPpu = 18f,
        },
        new()
        {
            Id = "bluearea_keycard", IconFile = "guns/blueareacard.png",
            FallbackName = "Terragroup-Blue Area钥匙卡【Blue Area】",
            FallbackDescription = "Terragroup的Blue Area钥匙卡，使用此卡可解锁Labs的Blue Area。\n\n<color=#4fc3f7>每次使用损耗 2% 耐久</color>",
            IconPpu = 18f,
        },
        new()
        {
            Id = "redarea_keycard", IconFile = "guns/redareacard.png",
            FallbackName = "Terragroup-Red Area钥匙卡【Red Area】",
            FallbackDescription = "Terragroup的Red Area钥匙卡，使用此卡可解锁Labs的Red Area。\n\n<color=#4fc3f7>可使用 10 次</color>",
            IconPpu = 14f,
        },
    };
}
