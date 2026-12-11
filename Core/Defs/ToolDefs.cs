// ============================================================================
// W2 第四批：近战武器与工具（Red Rebel、M2 Sword、Leatherman、修枪套件）。
//
// Red Rebel / M2 Sword 是真正的代码（AttackInfo + 耐久消耗），写成数据 + 通用攻击回调；
// RedRebelJumpPatch（蹬墙跳）保留在 Runtime/Simulation。
// Leatherman 是不可用的工具标签物品；修枪套件保留原有权威守卫与耐久逻辑。
// ============================================================================

using System;

namespace CUTarkovWeaponMod.Core.Defs;

/// <summary>近战武器定义：AttackInfo 数值 + 每次命中扣的耐久。</summary>
public sealed class MeleeDef
{
    public string Id { get; init; } = "";
    public string IconFile { get; init; } = "";
    public float PivotX { get; init; } = 0.30f;
    public float PivotY { get; init; } = 0.5f;
    public float Ppu { get; init; } = 22.5f;

    public float Weight { get; init; }
    public int Value { get; init; }
    public const int Recognition = 5;

    public float Damage { get; init; }
    public float StructuralDamage { get; init; }
    public float AttackCooldownMult { get; init; } = 0.7f;
    public float Distance { get; init; }
    public float KnockBack { get; init; }
    public float Cooldown { get; init; } = 0.3f;
    public float StaminaUse { get; init; }
    public float Volume { get; init; } = 20f;
    public float RotateAmount { get; init; } = 15.5f;
    public float ConditionLossPerAttack { get; init; }

    public float CuttingQuality { get; init; }
    public float HammeringQuality { get; init; }
}

/// <summary>近战表（2 件）。</summary>
public static class MeleeDefs
{
    public static readonly MeleeDef[] All =
    {
        new()
        {
            Id = "redrebel", IconFile = "knife/redrebel.png", PivotX = 0.30f, PivotY = 0.5f, Ppu = 22.5f,
            Weight = 1f, Value = 40,
            Damage = 37f, StructuralDamage = 35f, Distance = 4f, KnockBack = 270f,
            StaminaUse = 0.95f, ConditionLossPerAttack = 0.0010157895f,
            CuttingQuality = 12f, HammeringQuality = 18f,
        },
        new()
        {
            Id = "m2sword", IconFile = "knife/m2sword.png", PivotX = 0.5f, PivotY = 0.25f, Ppu = 22.5f,
            Weight = 0.8f, Value = 33,
            Damage = 87f, StructuralDamage = 31f, Distance = 7f, KnockBack = 320f,
            StaminaUse = 0.85f, ConditionLossPerAttack = 0.001f,
            CuttingQuality = 30f, HammeringQuality = 12f,
        },
    };
}

/// <summary>Leatherman 工具钳（不可用，只提供 tool 标签供配件安装判定）。</summary>
public static class LeathermanDef
{
    public const string Id = "leatherman";
    public const string IconFile = "guns/leatherman/leatherman.png";
    public const float Weight = 0.5f;
    public const int Value = 20;
    public const int Recognition = 5;
    public const float Ppu = 16f;
}

/// <summary>修枪套件。</summary>
public static class RepairKitDef
{
    public const string Id = "weaponrepairkit";
    public const string IconFile = "guns/weaponrepairkit/weaponrepairkit.png";
    public const float Weight = 4.5f;
    public const int Value = 52;
    public const int Recognition = 8;
    public const float DurabilityPerUse = 0.25f;
    public const float Ppu = 20f;
}
