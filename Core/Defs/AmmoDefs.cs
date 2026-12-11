// ============================================================================
// W2 第三批：弹药数据定义（弹匣 17 + 子弹 10 + 弹盒 10 = 37 项）。
//
// 数值逐字照搬 GunMagPatch.cs / AmmoItemSystem.cs / AmmoBoxItemSystem.cs /
// SKSMagItemSystem.cs / GlockBigStickMagItemSystem.cs / GlockG50MagItemSystem.cs /
// M4A1Mag560ItemSystem.cs / X47MagItemSystem.cs 的方法体。
//
// 与食物/护具不同，这批旧代码是「克隆原版 ItemInfo 再改字段」：
// category 与 slotRotation 来自运行时原版模板（riflemagazine / 556round / 12gauge /
// boxof12gauge），Awake 时原版表还没建，所以注册拆成两步：
//   Awake：注册完整数值 + useAction + 图标 + 频率（WeaponDefinitionRegistrar）；
//   Item.SetupItems：补齐 category / slotRotation / rotSpeed / tags（弹盒）等模板字段
//     （Runtime/Simulation/AmmoTemplateFields）。
// 旧 fallback 分支（category=custom、slotRotation=-90）保留在模板缺失时。
//
// 装匣白名单 / 口径检查 / 卸弹音效留在 Framework/GunMagPatch.cs（GunLoadMagPatch /
// GunUnloadMagPatch / GunMagSoundHelper），属于 W4 的联机修复范围，本批不动。
// ============================================================================

using System;
using System.Collections.Generic;

namespace CUTarkovWeaponMod.Core.Defs;

/// <summary>原版 GunScript.AmmoType 的字符串形式（数据层不引用游戏枚举）。</summary>
public static class AmmoTypes
{
    public const string Rifle = "Rifle";
    public const string Pistol = "Pistol";
    public const string Shotgun = "Shotgun";
}

/// <summary>弹匣定义。全部 usable=true、tags=belttool、combineable、destroyAtZeroCondition=true。</summary>
public sealed class MagazineDef
{
    public string Id { get; init; } = "";
    public int MaxRounds { get; init; }
    public string AmmoType { get; init; } = AmmoTypes.Rifle;
    public float Weight { get; init; }
    public int Value { get; init; }
    public int Recognition { get; init; }
    public string IconFile { get; init; } = "";
    /// <summary>克隆源模板（除 usp_mag 外都是 riflemagazine）。</summary>
    public string TemplateId { get; init; } = "riflemagazine";
    /// <summary>usp_mag 是唯一不克隆模板、直接用 fallback 字段的弹匣。</summary>
    public bool UseFallbackFields { get; init; }
}

/// <summary>17 个弹匣。</summary>
public static class MagazineDefs
{
    public static readonly MagazineDef[] All =
    {
        new() { Id = "axmc_mag", MaxRounds = 10, AmmoType = AmmoTypes.Rifle, Weight = 0.55f, Value = 20, Recognition = 7, IconFile = "guns/ax/axmc_magazine.png" },
        new() { Id = "dvl10_mag", MaxRounds = 10, AmmoType = AmmoTypes.Rifle, Weight = 0.35f, Value = 17, Recognition = 7, IconFile = "guns/dvl10/dvl10_magazine.png" },
        new() { Id = "akm_mag", MaxRounds = 30, AmmoType = AmmoTypes.Rifle, Weight = 0.4f, Value = 32, Recognition = 7, IconFile = "guns/akm/akm_magazine.png" },
        new() { Id = "deagle_mag", MaxRounds = 7, AmmoType = AmmoTypes.Pistol, Weight = 0.15f, Value = 14, Recognition = 7, IconFile = "guns/deagle/deagle_magazine.png" },
        new() { Id = "glock17_mag", MaxRounds = 17, AmmoType = AmmoTypes.Pistol, Weight = 0.15f, Value = 17, Recognition = 7, IconFile = "guns/glock/glock_magazine.png" },
        new() { Id = "m4a1_mag", MaxRounds = 30, AmmoType = AmmoTypes.Rifle, Weight = 0.4f, Value = 32, Recognition = 7, IconFile = "guns/m4/m4a1_magazine.png" },
        new() { Id = "p90_mag", MaxRounds = 50, AmmoType = AmmoTypes.Rifle, Weight = 0.5f, Value = 55, Recognition = 7, IconFile = "guns/p90/p90_magazine.png" },
        new() { Id = "ump45_mag", MaxRounds = 25, AmmoType = AmmoTypes.Pistol, Weight = 0.15f, Value = 26, Recognition = 7, IconFile = "guns/ump45/ump45_magazine.png" },
        new() { Id = "rpd_mag", MaxRounds = 100, AmmoType = AmmoTypes.Rifle, Weight = 1f, Value = 110, Recognition = 7, IconFile = "guns/rpd/rpd_magazine.png" },
        new() { Id = "usp_mag", MaxRounds = 12, AmmoType = AmmoTypes.Pistol, Weight = 0.15f, Value = 12, Recognition = 7, IconFile = "guns/usp/usp_magazine.png", UseFallbackFields = true },
        new() { Id = "vss_mag", MaxRounds = 30, AmmoType = AmmoTypes.Rifle, Weight = 0.4f, Value = 33, Recognition = 7, IconFile = "guns/vss/vss_magazine.png" },
        new() { Id = "aa12_mag", MaxRounds = 20, AmmoType = AmmoTypes.Shotgun, Weight = 1.2f, Value = 25, Recognition = 7, IconFile = "guns/aa12/aa12_magazine.png" },
        new() { Id = "sks_a5_mag", MaxRounds = 20, AmmoType = AmmoTypes.Rifle, Weight = 0.5f, Value = 35, Recognition = 7, IconFile = "guns/sks/SKS-A5.png" },
        new() { Id = "bigstick_mag", MaxRounds = 33, AmmoType = AmmoTypes.Pistol, Weight = 0.3f, Value = 33, Recognition = 5, IconFile = "guns/glock/big stick.png" },
        new() { Id = "g50_mag", MaxRounds = 50, AmmoType = AmmoTypes.Pistol, Weight = 0.5f, Value = 50, Recognition = 5, IconFile = "guns/glock/g 50.png" },
        new() { Id = "mag560", MaxRounds = 60, AmmoType = AmmoTypes.Rifle, Weight = 0.8f, Value = 68, Recognition = 5, IconFile = "guns/m4/MAG5-60.png" },
        new() { Id = "x47mag", MaxRounds = 50, AmmoType = AmmoTypes.Rifle, Weight = 0.65f, Value = 55, Recognition = 5, IconFile = "guns/akm/x47.png" },
    };
}

/// <summary>单发子弹定义。全部 usable=true、tags=bullet、combineable、maxRounds=rounds=1。</summary>
public sealed class AmmoRoundDef
{
    public string Id { get; init; } = "";
    public string AmmoType { get; init; } = AmmoTypes.Rifle;
    public float Weight { get; init; }
    public int Value { get; init; }
    public string IconFile { get; init; } = "";
    /// <summary>12g85 用 12gauge 模板，其余用 556round。</summary>
    public string TemplateId { get; init; } = "556round";
    public const int Recognition = 8;
}

/// <summary>10 种子弹。</summary>
public static class AmmoRoundDefs
{
    public static readonly AmmoRoundDef[] All =
    {
        new() { Id = "76251bpz", AmmoType = AmmoTypes.Rifle, Weight = 0.04f, Value = 1, IconFile = "ammo/76251bpz.png" },
        new() { Id = "76239sp", AmmoType = AmmoTypes.Rifle, Weight = 0.03f, Value = 1, IconFile = "ammo/76239sp.png" },
        new() { Id = "12g85", AmmoType = AmmoTypes.Shotgun, Weight = 0.04f, Value = 1, IconFile = "ammo/12g85.png", TemplateId = "12gauge" },
        new() { Id = "338ucw", AmmoType = AmmoTypes.Rifle, Weight = 0.07f, Value = 2, IconFile = "ammo/338ucw.png" },
        new() { Id = "50copper", AmmoType = AmmoTypes.Pistol, Weight = 0.03f, Value = 2, IconFile = "ammo/50copper.png" },
        new() { Id = "45fmj", AmmoType = AmmoTypes.Pistol, Weight = 0.02f, Value = 1, IconFile = "ammo/45fmj.png" },
        new() { Id = "919pso", AmmoType = AmmoTypes.Pistol, Weight = 0.02f, Value = 1, IconFile = "ammo/919pso.png" },
        new() { Id = "55645fmj", AmmoType = AmmoTypes.Rifle, Weight = 0.04f, Value = 1, IconFile = "ammo/55645fmj.png" },
        new() { Id = "5728sb193", AmmoType = AmmoTypes.Rifle, Weight = 0.03f, Value = 1, IconFile = "ammo/5728sb193.png" },
        new() { Id = "939sp5", AmmoType = AmmoTypes.Rifle, Weight = 0.04f, Value = 1, IconFile = "ammo/939sp5.png" },
    };
}

/// <summary>弹药盒定义：价值 = 容量 × 单发价值，重量 = 容量 × 单发重量 × 0.7。</summary>
public sealed class AmmoBoxDef
{
    public string Id { get; init; } = "";
    public string AmmoItemId { get; init; } = "";
    public int Capacity { get; init; }
    public string AmmoType { get; init; } = AmmoTypes.Rifle;
    public int UnitValue { get; init; }
    public float UnitWeight { get; init; }
    public string IconFile { get; init; } = "";
    /// <summary>
    /// 世界图标 PPU：v2.1.0 的 AmmoBoxItemSystem 对全部 box_* 手写 16（pivot 0.5/0.5）。
    /// 归一化会把弹盒图标统一到 2 个世界单位，与旧值不一致，必须显式钉住。
    /// </summary>
    public float? IconPpu { get; init; } = 16f;
    public const string TemplateId = "boxof12gauge";
    public const int Recognition = 4;

    public int Value => Capacity * UnitValue;
    public float Weight => Capacity * UnitWeight * 0.7f;
}

/// <summary>10 个弹药盒。</summary>
public static class AmmoBoxDefs
{
    public static readonly AmmoBoxDef[] All =
    {
        new() { Id = "box_338ucw", AmmoItemId = "338ucw", Capacity = 10, AmmoType = AmmoTypes.Rifle, UnitValue = 2, UnitWeight = 0.07f, IconFile = "guns/ammobox/boxof338ucw.png" },
        new() { Id = "box_76251bpz", AmmoItemId = "76251bpz", Capacity = 30, AmmoType = AmmoTypes.Rifle, UnitValue = 1, UnitWeight = 0.04f, IconFile = "guns/ammobox/boxof76251bpz.png" },
        new() { Id = "box_50copper", AmmoItemId = "50copper", Capacity = 30, AmmoType = AmmoTypes.Pistol, UnitValue = 2, UnitWeight = 0.03f, IconFile = "guns/ammobox/boxof50copper.png" },
        new() { Id = "box_12g85", AmmoItemId = "12g85", Capacity = 30, AmmoType = AmmoTypes.Shotgun, UnitValue = 1, UnitWeight = 0.04f, IconFile = "guns/ammobox/boxof12g85.png" },
        new() { Id = "box_76239sp", AmmoItemId = "76239sp", Capacity = 60, AmmoType = AmmoTypes.Rifle, UnitValue = 1, UnitWeight = 0.03f, IconFile = "guns/ammobox/boxof76239sp.png" },
        // box_55645fmj 的图标文件名是 boxof54539fmj.png（旧代码与物品表一致，保留这个拼写）。
        new() { Id = "box_55645fmj", AmmoItemId = "55645fmj", Capacity = 60, AmmoType = AmmoTypes.Rifle, UnitValue = 1, UnitWeight = 0.04f, IconFile = "guns/ammobox/boxof54539fmj.png" },
        new() { Id = "box_939sp5", AmmoItemId = "939sp5", Capacity = 60, AmmoType = AmmoTypes.Rifle, UnitValue = 1, UnitWeight = 0.04f, IconFile = "guns/ammobox/boxof939sp5.png" },
        new() { Id = "box_45fmj", AmmoItemId = "45fmj", Capacity = 60, AmmoType = AmmoTypes.Pistol, UnitValue = 1, UnitWeight = 0.02f, IconFile = "guns/ammobox/boxof45fmj.png" },
        new() { Id = "box_919pso", AmmoItemId = "919pso", Capacity = 60, AmmoType = AmmoTypes.Pistol, UnitValue = 1, UnitWeight = 0.02f, IconFile = "guns/ammobox/boxof919pso.png" },
        new() { Id = "box_5728sb193", AmmoItemId = "5728sb193", Capacity = 80, AmmoType = AmmoTypes.Rifle, UnitValue = 1, UnitWeight = 0.03f, IconFile = "guns/ammobox/boxof5728sb193.png" },
    };
}
