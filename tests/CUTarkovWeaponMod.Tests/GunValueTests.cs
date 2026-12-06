using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// W2 第四批数值核对：15 把枪 + 2 近战 + Leatherman + 修枪套件。
/// 枪械数值来自各 *ItemSystem.cs 的 const 与 CloneItemInfo；贴图 pivot/PPU 单独锁定，
/// 因为它们决定持枪外观，不能被套用归一化 PPU。
/// </summary>
internal static class GunValueTests
{
    private sealed record GunExpect(
        string Template, string AmmoType, int? FiringMode, int MagCapacity, float KnockBack,
        float AnimalDamage, float StructureDamage, float Loudness, int ShotsPerFire,
        float Spread, float ConditionLoss, float GasTime, float Weight, int Value, int Recognition,
        bool DestroyAtZero, float PivotX, float PivotY, float Ppu);

    public static void Register(TestRunner runner)
    {
        var guns = new Dictionary<string, GunExpect>(StringComparer.OrdinalIgnoreCase)
        {
            ["axmc"] = new("rifle", "Rifle", 0, 10, 18f, 310f, 299f, 6f, 1, 0.05f, 0.7f, 0f, 2.52f, 59, 8, false, 0.30f, 0.5f, 13.2f),
            ["dvl10"] = new("rifle", "Rifle", 0, 10, 12f, 205f, 180f, 4.5f, 1, 0.07f, 0.6f, 0.15f, 2.22f, 46, 8, false, 0.30f, 0.5f, 14f),
            ["akm"] = new("rifle", "Rifle", 2, 30, 4.5f, 120f, 90f, 3f, 1, 0.08f, 0.3f, 0.1f, 2.1f, 45, 7, true, 0.35f, 0.5f, 14f),
            ["deagle"] = new("pistol", "Pistol", null, 7, 20f, 110f, 60f, 5.5f, 1, 0.17f, 0.9f, 0.1f, 1.02f, 21, 5, false, 0.30f, 0.5f, 27f),
            ["glock17"] = new("pistol", "Pistol", null, 17, 5f, 32f, 20f, 2f, 1, 0.15f, 0.7f, 0.1f, 0.78f, 13, 7, false, 0.75f, 0.75f, 27f),
            ["m4a1"] = new("rifle", "Rifle", 2, 30, 3.7f, 90f, 70f, 2.7f, 1, 0.08f, 0.32f, 0.09f, 2.04f, 44, 9, false, 0.30f, 0.5f, 15.5f),
            ["p90"] = new("rifle", "Rifle", 2, 50, 3.1f, 50f, 35f, 1.9f, 1, 0.12f, 0.28f, 0.08f, 1.8f, 42, 10, false, 0.5f, 0.5f, 20f),
            ["ump45"] = new("rifle", "Pistol", 2, 25, 2.8f, 44f, 27f, 2.2f, 1, 0.12f, 0.33f, 0.1f, 1.26f, 35, 7, false, 0.45f, 0.5f, 12f),
            ["rpd"] = new("rifle", "Rifle", 2, 100, 4.8f, 100f, 70f, 3f, 1, 0.15f, 0.36f, 0.1f, 3.6f, 55, 8, false, 0.30f, 0.5f, 10f),
            ["usp"] = new("pistol", "Pistol", null, 12, 3.7f, 40f, 42f, 2.2f, 1, 0.15f, 0.4f, 0.1f, 0.72f, 14, 6, false, 0.30f, 0.5f, 27f),
            ["vss"] = new("rifle", "Rifle", 2, 30, 2.8f, 105f, 88f, 0.32f, 1, 0.07f, 0.5f, 0.08f, 1.8f, 50, 7, false, 0.30f, 0.5f, 14f),
            ["aa12"] = new("rifle", "Shotgun", null, 20, 6f, 41f, 30f, 3.3f, 8, 0.22f, 0.556f, 0.21f, 2.5f, 48, 8, false, 0.45f, 0.5f, 14f),
            ["sks"] = new("rifle", "Rifle", 1, 10, 6f, 150f, 100f, 2.9f, 1, 0.1f, 0.6f, 0.1f, 2.04f, 20, 8, false, 0.30f, 0.5f, 22.5f),
            ["mp133"] = new("shotgun", "Shotgun", null, 4, 14f, 40f, 30f, 4f, 8, 0.18f, 2.0f, 0f, 2.28f, 27, 6, false, 0.35f, 0.5f, 24f),
            ["mp153"] = new("shotgun", "Shotgun", 1, 8, 12f, 41f, 30f, 4f, 8, 0.2f, 1.0f, 0.09f, 2.34f, 37, 6, false, 0.30f, 0.5f, 28f),
        };

        runner.Add("defs/gun: 15 把枪，id 无重复", () =>
        {
            Check.Equal(15, GunDefs.All.Length);
            Check.Equal(guns.Count, GunDefs.All.Length, "expectation coverage");
            Check.Equal(15, GunDefs.All.Select(g => g.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });

        foreach (var kv in guns)
        {
            runner.Add($"defs/gun: {kv.Key} 数值与贴图参数与旧代码一致", () =>
            {
                var def = GunDefs.All.Single(g => g.Id == kv.Key);
                var e = kv.Value;
                Check.Equal(e.Template, def.TemplateId, "template");
                Check.Equal(e.AmmoType, def.AmmoType, "ammoType");
                Check.Equal(e.FiringMode, def.FiringMode, "firingMode");
                Check.Equal(e.MagCapacity, def.MagCapacity, "magCapacity");
                Check.Close(e.KnockBack, def.KnockBack, 0f, "knockBack");
                Check.Close(e.AnimalDamage, def.AnimalDamage, 0f, "animalDamage");
                Check.Close(e.StructureDamage, def.StructureDamage, 0f, "structureDamage");
                Check.Close(e.Loudness, def.Loudness, 0f, "loudness");
                Check.Equal(e.ShotsPerFire, def.ShotsPerFire, "shotsPerFire");
                Check.Close(e.Spread, def.VerticalSpread, 0f, "verticalSpread");
                Check.Close(e.ConditionLoss, def.ConditionLossPerShot, 0f, "conditionLossPerShot");
                Check.Close(e.GasTime, def.DesiredGasTime, 0f, "desiredGasTime");
                Check.Close(e.Weight, def.Weight, 0f, "weight");
                Check.Equal(e.Value, def.Value, "value");
                Check.Equal(e.Recognition, def.Recognition, "recognition");
                Check.Equal(e.DestroyAtZero, def.DestroyAtZeroCondition, "destroyAtZeroCondition");
                Check.Close(e.PivotX, def.PivotX, 0f, "pivotX");
                Check.Close(e.PivotY, def.PivotY, 0f, "pivotY");
                Check.Close(e.Ppu, def.Ppu, 0f, "ppu");
                Check.False(string.IsNullOrEmpty(def.IconFile), "icon required");
                Check.False(string.IsNullOrEmpty(def.FireSound), "fire sound required");
            });
        }

        runner.Add("defs/gun: 特殊行为标记与旧代码一致", () =>
        {
            GunDef Get(string id) => GunDefs.All.Single(g => g.Id == id);
            Check.True(Get("sks").DirectFeed, "SKS uses direct feed");
            Check.Equal(1, GunDefs.All.Count(g => g.DirectFeed), "only SKS is direct feed");
            Check.True(Get("sks").UsesSksAttachmentVisuals, "SKS swaps sprites by attachment");
            foreach (var id in new[] { "sks", "mp133", "mp153" })
                Check.True(Get(id).NoMagIconIsBaseIcon, id + " has no separate no-mag sprite");
            Check.Equal("guns/akm/akm_x47.png", Get("akm").DrumIconFile);
            Check.Equal("guns/m4/m4a1_mag560.png", Get("m4a1").DrumIconFile);
            Check.Equal("axmc", Get("axmc").PreloadSilencedSound);
            Check.Equal("akm", Get("akm").PreloadSilencedSound);
            Check.Equal(3f, Get("vss").BarrelOffsetX, "VSS barrel offset is 3 not 1.5");
            Check.Equal(0f, Get("vss").MuzzleOffsetX, "VSS muzzle offset is zero");
            Check.Equal(1.0f, Get("aa12").BarrelOffsetX, "AA12 barrel offset is 1.0");
            Check.Equal(null, Get("deagle").BarrelOffsetX, "pistols keep the prefab barrel");
            Check.Equal("mr133_open", Get("mp133").RackSound, "mp133 rack sound is spelled mr133");
            Check.Equal("mr153_open", Get("mp153").RackSound, "mp153 rack sound is spelled mr153");
        });

        runner.Add("defs/melee: Red Rebel / M2 Sword 攻击数值与旧代码一致", () =>
        {
            Check.Equal(2, MeleeDefs.All.Length);
            var rr = MeleeDefs.All.Single(m => m.Id == "redrebel");
            Check.Close(37f, rr.Damage, 0f);
            Check.Close(35f, rr.StructuralDamage, 0f);
            Check.Close(4f, rr.Distance, 0f);
            Check.Close(270f, rr.KnockBack, 0f);
            Check.Close(0.95f, rr.StaminaUse, 0f);
            Check.Close(0.0010157895f, rr.ConditionLossPerAttack, 0f);
            Check.Close(12f, rr.CuttingQuality, 0f);
            Check.Close(18f, rr.HammeringQuality, 0f);
            Check.Close(1f, rr.Weight, 0f);
            Check.Equal(40, rr.Value);
            Check.Equal("knife/redrebel.png", rr.IconFile);

            var m2 = MeleeDefs.All.Single(m => m.Id == "m2sword");
            Check.Close(87f, m2.Damage, 0f);
            Check.Close(31f, m2.StructuralDamage, 0f);
            Check.Close(7f, m2.Distance, 0f);
            Check.Close(320f, m2.KnockBack, 0f);
            Check.Close(0.85f, m2.StaminaUse, 0f);
            Check.Close(0.001f, m2.ConditionLossPerAttack, 0f);
            Check.Close(30f, m2.CuttingQuality, 0f);
            Check.Close(12f, m2.HammeringQuality, 0f);
            Check.Close(0.8f, m2.Weight, 0f);
            Check.Equal(33, m2.Value);
            Check.Close(0.25f, m2.PivotY, 0f, "m2sword pivotY differs from redrebel");
        });

        runner.Add("defs/tools: Leatherman 与修枪套件数值一致", () =>
        {
            Check.Close(0.5f, LeathermanDef.Weight, 0f);
            Check.Equal(20, LeathermanDef.Value);
            Check.Equal(5, LeathermanDef.Recognition);
            Check.Equal("leatherman", LeathermanDef.Id);
            Check.Close(4.5f, RepairKitDef.Weight, 0f);
            Check.Equal(52, RepairKitDef.Value);
            Check.Equal(8, RepairKitDef.Recognition);
            Check.Close(0.25f, RepairKitDef.DurabilityPerUse, 0f);
            Check.Equal("weaponrepairkit", RepairKitDef.Id);
        });
    }
}
