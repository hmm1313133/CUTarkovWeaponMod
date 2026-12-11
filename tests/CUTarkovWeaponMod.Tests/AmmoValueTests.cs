using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// W2 第三批数值核对：17 弹匣 + 10 子弹 + 10 弹盒。
/// 期望值逐字抄自 GunMagPatch.cs / AmmoItemSystem.cs / AmmoBoxItemSystem.cs /
/// SKSMagItemSystem.cs / GlockBigStickMagItemSystem.cs / GlockG50MagItemSystem.cs /
/// M4A1Mag560ItemSystem.cs / X47MagItemSystem.cs（已从 git 历史核实）。
/// </summary>
internal static class AmmoValueTests
{
    private sealed record MagExpect(int MaxRounds, string AmmoType, float Weight, int Value, int Recognition, string Icon);
    private sealed record RoundExpect(string AmmoType, float Weight, int Value, string Icon, string Template);
    private sealed record BoxExpect(string AmmoId, int Capacity, string AmmoType, int UnitValue, float UnitWeight, string Icon);

    public static void Register(TestRunner runner)
    {
        var mags = new Dictionary<string, MagExpect>(StringComparer.OrdinalIgnoreCase)
        {
            ["axmc_mag"] = new(10, "Rifle", 0.55f, 20, 7, "guns/ax/axmc_magazine.png"),
            ["dvl10_mag"] = new(10, "Rifle", 0.35f, 17, 7, "guns/dvl10/dvl10_magazine.png"),
            ["akm_mag"] = new(30, "Rifle", 0.4f, 32, 7, "guns/akm/akm_magazine.png"),
            ["deagle_mag"] = new(7, "Pistol", 0.15f, 14, 7, "guns/deagle/deagle_magazine.png"),
            ["glock17_mag"] = new(17, "Pistol", 0.15f, 17, 7, "guns/glock/glock_magazine.png"),
            ["m4a1_mag"] = new(30, "Rifle", 0.4f, 32, 7, "guns/m4/m4a1_magazine.png"),
            ["p90_mag"] = new(50, "Rifle", 0.5f, 55, 7, "guns/p90/p90_magazine.png"),
            ["ump45_mag"] = new(25, "Pistol", 0.15f, 26, 7, "guns/ump45/ump45_magazine.png"),
            ["rpd_mag"] = new(100, "Rifle", 1f, 110, 7, "guns/rpd/rpd_magazine.png"),
            ["usp_mag"] = new(12, "Pistol", 0.15f, 12, 7, "guns/usp/usp_magazine.png"),
            ["vss_mag"] = new(30, "Rifle", 0.4f, 33, 7, "guns/vss/vss_magazine.png"),
            ["aa12_mag"] = new(20, "Shotgun", 1.2f, 25, 7, "guns/aa12/aa12_magazine.png"),
            ["sks_a5_mag"] = new(20, "Rifle", 0.5f, 35, 7, "guns/sks/SKS-A5.png"),
            ["bigstick_mag"] = new(33, "Pistol", 0.3f, 33, 5, "guns/glock/big stick.png"),
            ["g50_mag"] = new(50, "Pistol", 0.5f, 50, 5, "guns/glock/g 50.png"),
            ["mag560"] = new(60, "Rifle", 0.8f, 68, 5, "guns/m4/MAG5-60.png"),
            ["x47mag"] = new(50, "Rifle", 0.65f, 55, 5, "guns/akm/x47.png"),
        };

        runner.Add("defs/ammo: 17 弹匣，id 无重复", () =>
        {
            Check.Equal(17, MagazineDefs.All.Length);
            Check.Equal(mags.Count, MagazineDefs.All.Length, "expectation coverage");
            Check.Equal(17, MagazineDefs.All.Select(m => m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });

        foreach (var kv in mags)
        {
            runner.Add($"defs/magazine: {kv.Key} 容量/口径/数值与旧代码一致", () =>
            {
                var def = MagazineDefs.All.Single(m => m.Id == kv.Key);
                var e = kv.Value;
                Check.Equal(e.MaxRounds, def.MaxRounds, "maxRounds");
                Check.Equal(e.AmmoType, def.AmmoType, "ammoType");
                Check.Close(e.Weight, def.Weight, 0f, "weight");
                Check.Equal(e.Value, def.Value, "value");
                Check.Equal(e.Recognition, def.Recognition, "recognition");
                Check.Equal(e.Icon, def.IconFile, "icon");
                Check.Equal("riflemagazine", def.TemplateId, "template");
                Check.Equal(kv.Key == "usp_mag", def.UseFallbackFields,
                    "usp_mag is the only mag that skipped cloning");
            });
        }

        var rounds = new Dictionary<string, RoundExpect>(StringComparer.OrdinalIgnoreCase)
        {
            ["76251bpz"] = new("Rifle", 0.04f, 1, "ammo/76251bpz.png", "556round"),
            ["76239sp"] = new("Rifle", 0.03f, 1, "ammo/76239sp.png", "556round"),
            ["12g85"] = new("Shotgun", 0.04f, 1, "ammo/12g85.png", "12gauge"),
            ["338ucw"] = new("Rifle", 0.07f, 2, "ammo/338ucw.png", "556round"),
            ["50copper"] = new("Pistol", 0.03f, 2, "ammo/50copper.png", "556round"),
            ["45fmj"] = new("Pistol", 0.02f, 1, "ammo/45fmj.png", "556round"),
            ["919pso"] = new("Pistol", 0.02f, 1, "ammo/919pso.png", "556round"),
            ["55645fmj"] = new("Rifle", 0.04f, 1, "ammo/55645fmj.png", "556round"),
            ["5728sb193"] = new("Rifle", 0.03f, 1, "ammo/5728sb193.png", "556round"),
            ["939sp5"] = new("Rifle", 0.04f, 1, "ammo/939sp5.png", "556round"),
        };

        runner.Add("defs/ammo: 10 子弹，id 无重复", () =>
        {
            Check.Equal(10, AmmoRoundDefs.All.Length);
            Check.Equal(rounds.Count, AmmoRoundDefs.All.Length, "expectation coverage");
            Check.Equal(10, AmmoRoundDefs.All.Select(r => r.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });

        foreach (var kv in rounds)
        {
            runner.Add($"defs/round: {kv.Key} 口径/数值与旧代码一致", () =>
            {
                var def = AmmoRoundDefs.All.Single(r => r.Id == kv.Key);
                var e = kv.Value;
                Check.Equal(e.AmmoType, def.AmmoType, "ammoType");
                Check.Close(e.Weight, def.Weight, 0f, "weight");
                Check.Equal(e.Value, def.Value, "value");
                Check.Equal(e.Icon, def.IconFile, "icon");
                Check.Equal(e.Template, def.TemplateId, "template");
                Check.Equal(8, AmmoRoundDef.Recognition, "recognition");
            });
        }

        var boxes = new Dictionary<string, BoxExpect>(StringComparer.OrdinalIgnoreCase)
        {
            ["box_338ucw"] = new("338ucw", 10, "Rifle", 2, 0.07f, "guns/ammobox/boxof338ucw.png"),
            ["box_76251bpz"] = new("76251bpz", 30, "Rifle", 1, 0.04f, "guns/ammobox/boxof76251bpz.png"),
            ["box_50copper"] = new("50copper", 30, "Pistol", 2, 0.03f, "guns/ammobox/boxof50copper.png"),
            ["box_12g85"] = new("12g85", 30, "Shotgun", 1, 0.04f, "guns/ammobox/boxof12g85.png"),
            ["box_76239sp"] = new("76239sp", 60, "Rifle", 1, 0.03f, "guns/ammobox/boxof76239sp.png"),
            ["box_55645fmj"] = new("55645fmj", 60, "Rifle", 1, 0.04f, "guns/ammobox/boxof54539fmj.png"),
            ["box_939sp5"] = new("939sp5", 60, "Rifle", 1, 0.04f, "guns/ammobox/boxof939sp5.png"),
            ["box_45fmj"] = new("45fmj", 60, "Pistol", 1, 0.02f, "guns/ammobox/boxof45fmj.png"),
            ["box_919pso"] = new("919pso", 60, "Pistol", 1, 0.02f, "guns/ammobox/boxof919pso.png"),
            ["box_5728sb193"] = new("5728sb193", 80, "Rifle", 1, 0.03f, "guns/ammobox/boxof5728sb193.png"),
        };

        runner.Add("defs/ammo: 10 弹盒，id 无重复，与子弹一一对应", () =>
        {
            Check.Equal(10, AmmoBoxDefs.All.Length);
            Check.Equal(boxes.Count, AmmoBoxDefs.All.Length, "expectation coverage");
            Check.Equal(10, AmmoBoxDefs.All.Select(b => b.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            foreach (var box in AmmoBoxDefs.All)
                Check.True(AmmoRoundDefs.All.Any(r => r.Id == box.AmmoItemId),
                    box.Id + " must reference an existing round");
        });

        foreach (var kv in boxes)
        {
            runner.Add($"defs/box: {kv.Key} 容量/价值/重量与旧代码一致", () =>
            {
                var def = AmmoBoxDefs.All.Single(b => b.Id == kv.Key);
                var e = kv.Value;
                Check.Equal(e.AmmoId, def.AmmoItemId, "ammoItemId");
                Check.Equal(e.Capacity, def.Capacity, "capacity");
                Check.Equal(e.AmmoType, def.AmmoType, "ammoType");
                Check.Equal(e.UnitValue, def.UnitValue, "unitValue");
                Check.Close(e.UnitWeight, def.UnitWeight, 0f, "unitWeight");
                Check.Equal(e.Icon, def.IconFile, "icon");
                // 旧公式：value = capacity * unitValue；weight = capacity * unitWeight * 0.7
                Check.Equal(e.Capacity * e.UnitValue, def.Value, "derived value");
                Check.Close(e.Capacity * e.UnitWeight * 0.7f, def.Weight, 0.0001f, "derived weight");
                Check.Equal(4, AmmoBoxDef.Recognition, "recognition");
                // v2.1.0 的 AmmoBoxItemSystem 对全部 box_* 手写 16 PPU：归一化会把弹盒图标
                // 统一到 2 个世界单位，世界图标必须显式钉住旧值。
                Check.Equal(16f, def.IconPpu, "world icon ppu");
            });
        }

        runner.Add("defs/ammo: 查询助手与旧硬编码一致", () =>
        {
            Check.True(AmmoBoxLookup.IsAmmoBox("box_12g85"), "expected true");
            Check.True(AmmoBoxLookup.IsAmmoBox("BOX_338UCW"), "case-insensitive like the old FindBox");
            Check.False(AmmoBoxLookup.IsAmmoBox("12g85"), "rounds are not boxes");
            Check.False(AmmoBoxLookup.IsAmmoBox(""), "empty id");
            Check.Equal("12gauge", AmmoBoxLookup.RoundTemplateId("12g85"));
            Check.Equal("556round", AmmoBoxLookup.RoundTemplateId("338ucw"));
            Check.Equal("556round", AmmoBoxLookup.RoundTemplateId("unknown"), "old switch fallback");
            Check.Equal(20, AmmoBoxLookup.SksA5MagCapacity);
            Check.True(AmmoBoxLookup.TryGetMagCapacity("x47mag", out var cap) && cap == 50, "x47mag capacity");
            Check.True(AmmoBoxLookup.TryGetMagCapacity("rpd_mag", out cap) && cap == 100, "rpd_mag capacity");
            Check.False(AmmoBoxLookup.TryGetMagCapacity("riflemagazine", out _), "vanilla mag returns 0 in old code");
        });
    }
}
