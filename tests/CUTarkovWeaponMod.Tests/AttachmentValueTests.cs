using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Core.Defs;
using CUTarkovWeaponMod.Core.Rules;

namespace CUTarkovWeaponMod.Tests;

/// <summary>W3：89 配件逐项旧值核对及典型组合的规则回归。</summary>
internal static class AttachmentValueTests
{
    private sealed record Expect(float Kb = 1f, float Spread = 1f, float Loudness = 1f,
        float Condition = 1f, float Hip = 1f, float Aim = 0f, string Slots = "", string Owner = "");

    public static void Register(TestRunner runner)
    {
        var expected = new Dictionary<string, Expect>(StringComparer.OrdinalIgnoreCase)
        {
            ["hexagonakm"] = new(0.985f, 1f, 0.35f, 1.10f, Aim: 0.17f, Slots: "Muzzle"),
            ["dynacomp"] = new(0.92f, Aim: 0.02f, Slots: "Muzzle", Owner: "akm"),
            ["dtk1"] = new(0.88f, Aim: 0.03f, Slots: "Muzzle", Owner: "akm"),
            ["rotor43762"] = new(0.97f, Loudness: 0.5f, Condition: 1.15f, Aim: 0.32f, Slots: "Muzzle"),
            ["srvvakm"] = new(0.89f, Aim: 0.04f, Slots: "Muzzle", Owner: "akm"),
            ["dtk4m"] = new(0.924f, 1f, 0.55f, Aim: 0.22f, Slots: "Muzzle", Owner: "akm"),
            ["dtkp"] = new(0.96f, 1f, 0.5f, Aim: 0.11f, Slots: "Muzzle", Owner: "akm"),
            ["rotor43"] = new(0.975f, 1f, 0.60f, 1.12f, Aim: 0.21f, Slots: "Muzzle", Owner: "m4a1"),
            ["nt4"] = new(0.94f, 1f, 0.50f, 1.09f, Aim: 0.35f, Slots: "Muzzle", Owner: "m4a1"),
            ["sakerasr556"] = new(0.915f, 1f, 0.52f, 1.075f, Aim: 0.23f, Slots: "Muzzle", Owner: "m4a1"),
            ["kx3"] = new(0.95f, Condition: 0.95f, Aim: 0.05f, Slots: "Muzzle", Owner: "m4a1"),
            ["vp09"] = new(0.925f, Aim: 0.04f, Slots: "Muzzle", Owner: "m4a1"),
            ["ac858"] = new(0.77f, Aim: 0.02f, Slots: "Muzzle", Owner: "axmc"),
            ["hekate_dt338"] = new(0.95f, Loudness: 0.35f, Aim: 0.12f, Slots: "Muzzle", Owner: "axmc"),
            ["tmb338lm"] = new(0.795f, Aim: 0.02f, Slots: "Muzzle", Owner: "axmc"),
            ["tsm338lm"] = new(0.945f, Loudness: 0.47f, Aim: 0.11f, Slots: "Muzzle", Owner: "axmc"),
            ["axmc_grip"] = new(Aim: -0.33f, Slots: "Grip", Owner: "axmc"),
            ["dvl10_silenced"] = new(0.85f, 0.95f, 0.35f, Aim: -0.12f, Slots: "Muzzle", Owner: "dvl10"),
            ["p90attenuator"] = new(0.90f, Loudness: 0.55f, Aim: 0.10f, Slots: "Muzzle", Owner: "p90"),
            ["ump_oem"] = new(0.93f, Loudness: 0.40f, Aim: 0.05f, Slots: "Muzzle", Owner: "ump45"),
            ["moeakm"] = new(0.99f, Condition: 0.97f, Aim: -0.10f, Slots: "Handguard", Owner: "akm"),
            ["hexagonak_hg"] = new(0.995f, Condition: 0.95f, Aim: -0.15f, Slots: "Handguard", Owner: "akm"),
            ["b10mb19"] = new(0.997f, Condition: 0.95f, Aim: -0.06f, Slots: "Handguard", Owner: "akm"),
            ["wasr"] = new(0.977f, Condition: 1.005f, Aim: -0.09f, Slots: "Handguard", Owner: "akm"),
            ["akml"] = new(Condition: 0.97f, Aim: -0.17f, Slots: "Handguard", Owner: "akm"),
            ["moesl"] = new(0.997f, Aim: -0.07f, Slots: "Handguard", Owner: "m4a1"),
            ["viper"] = new(0.997f, Condition: 0.988f, Aim: -0.05f, Slots: "Handguard", Owner: "m4a1"),
            ["kacris"] = new(Aim: -0.07f, Slots: "Handguard", Owner: "m4a1"),
            ["smrmk16"] = new(Condition: 0.99f, Aim: -0.26f, Slots: "Handguard", Owner: "m4a1"),
            ["adarwood"] = new(Condition: 1.01f, Aim: -0.12f, Slots: "Handguard", Owner: "m4a1"),
            ["lvoa"] = new(Condition: 0.985f, Aim: -0.25f, Slots: "Handguard", Owner: "m4a1"),
            ["m4longbarrel"] = new(0.94f, 0.90f, Aim: 0.21f, Slots: "Barrel", Owner: "m4a1"),
            ["uas_sks"] = new(0.70f, Condition: 0.93f, Hip: 0.94f, Aim: -0.50f, Slots: "Handguard", Owner: "sks"),
            ["tapco_intrafuse"] = new(Condition: 0.98f, Hip: 0.97f, Slots: "Handguard", Owner: "sks"),
            ["hexagon_sks"] = new(0.987f, 1f, 0.35f, Aim: 0.22f, Slots: "Muzzle", Owner: "sks"),
            ["wt0032_1"] = new(Slots: "Muzzle", Owner: "sks"),
            ["sks_mc"] = new(0.90f, Aim: -0.23f, Slots: "Stock", Owner: "sks"),
            ["mtu017"] = new(Slots: "DustCover", Owner: "sks"),
            ["sks_integral_mag"] = new(Slots: "Magazine", Owner: "sks"),
            ["rk3"] = new(0.975f, 0.99f, Aim: -0.25f, Slots: "Grip", Owner: "akm"),
            ["mg47"] = new(0.98f, Slots: "Grip", Owner: "akm"),
            ["ags74"] = new(0.97f, 0.97f, Hip: 0.95f, Aim: -0.15f, Slots: "Grip", Owner: "akm"),
            ["td120001"] = new(0.985f, Aim: -0.09f, Slots: "Grip", Owner: "m4a1"),
            ["starkarrg"] = new(0.98f, Aim: -0.10f, Slots: "Grip", Owner: "m4a1"),
            ["miad"] = new(0.99f, Aim: -0.06f, Slots: "Grip", Owner: "m4a1"),
            ["f1st2pc"] = new(0.98f, 0.99f, Aim: -0.33f, Slots: "Grip", Owner: "m4a1"),
            ["ergo"] = new(0.974f, 0.98f, Hip: 0.95f, Aim: -0.15f, Slots: "Grip", Owner: "m4a1"),
            ["opforaa47"] = new(0.75f, 0.97f, Aim: -0.35f, Slots: "Stock", Owner: "akm"),
            ["kocherga"] = new(0.83f, 0.98f, Aim: -0.25f, Slots: "Stock", Owner: "akm"),
            ["zhukovs"] = new(0.81f, 0.94f, Aim: -0.50f, Slots: "Stock", Owner: "akm"),
            ["cqr47"] = new(0.75f, 0.98f, Aim: -0.60f, Slots: "Stock,Grip", Owner: "akm"),
            ["vipermod1"] = new(1.10f, Aim: -0.42f, Slots: "Stock", Owner: "m4a1"),
            ["ctr"] = new(0.82f, 0.975f, Aim: -0.25f, Slots: "Stock", Owner: "m4a1"),
            ["ds150fde"] = new(0.835f, 0.97f, Aim: -0.22f, Slots: "Stock", Owner: "m4a1"),
            ["acs"] = new(0.75f, Aim: -0.12f, Slots: "Stock", Owner: "m4a1"),
            ["moefg"] = new(0.80f, 0.975f, Aim: -0.23f, Slots: "Stock", Owner: "m4a1"),
            ["moefde"] = new(0.80f, 0.975f, Aim: -0.23f, Slots: "Stock", Owner: "m4a1"),
            ["moesg"] = new(0.80f, 0.975f, Aim: -0.23f, Slots: "Stock", Owner: "m4a1"),
            ["pdc"] = new(Condition: 0.995f, Slots: "DustCover", Owner: "akm"),
            ["shift"] = new(0.98f, Aim: -0.06f, Slots: "Foregrip"),
            ["se5"] = new(0.99f, Hip: 0.965f, Aim: -0.11f, Slots: "Foregrip"),
            ["rk0"] = new(0.983f, Aim: -0.04f, Slots: "Foregrip"),
            ["rk2"] = new(0.955f, Hip: 1.022f, Aim: 0.03f, Slots: "Foregrip"),
            ["b25ur1"] = new(0.963f, Hip: 0.88f, Aim: -0.07f, Slots: "Foregrip"),
            ["cobra"] = new(0.995f, Aim: -0.14f, Slots: "Foregrip"),
            ["p2"] = new(0.99f, Aim: -0.04f, Slots: "Foregrip"),
            ["afg"] = new(0.98f, Hip: 0.965f, Aim: -0.05f, Slots: "Foregrip"),
            ["vipercut"] = new(0.98f, Condition: 0.95f, Aim: -0.03f, Slots: "Slide", Owner: "glock17"),
            ["ps9"] = new(0.995f, Aim: -0.01f, Slots: "Slide", Owner: "glock17"),
            ["um3"] = new(Aim: 0.03f, Slots: "Base", Owner: "glock17"),
            ["awlw"] = new(Slots: "Barrel", Owner: "glock17"),
            ["g3port"] = new(0.90f, Aim: 0.02f, Slots: "Muzzle", Owner: "glock17"),
            ["lw9"] = new(0.88f, Aim: 0.03f, Slots: "Muzzle", Owner: "glock17"),
            ["osprey9"] = new(0.93f, Loudness: 0.40f, Condition: 1.068f, Aim: 0.08f, Slots: "Muzzle", Owner: "glock17"),
            ["srd9"] = new(0.98f, Loudness: 0.70f, Condition: 1.008f, Aim: 0.15f, Slots: "Muzzle", Owner: "glock17"),
            ["mrs"] = new(Spread: 0.90f, Aim: -0.05f, Slots: "Sight"),
            ["acrop1"] = new(Spread: 0.90f, Aim: -0.07f, Slots: "Sight"),
            ["dp"] = new(Spread: 0.88f, Aim: -0.07f, Slots: "Sight"),
            ["eotech553"] = new(Spread: 0.84f, Aim: -0.10f, Slots: "Sight"),
            ["hhs1"] = new(Spread: 0.75f, Aim: 0.14f, Slots: "Sight"),
            ["specterdr"] = new(Spread: 0.75f, Aim: 0.17f, Slots: "Sight"),
            ["monstr2x32"] = new(Spread: 0.85f, Aim: 0.07f, Slots: "Sight"),
            ["ta01nsn"] = new(Spread: 0.72f, Aim: 0.10f, Slots: "Sight"),
            ["razorhd"] = new(Spread: 0.65f, Aim: 0.17f, Slots: "Sight"),
            ["pm2"] = new(Spread: 0.65f, Aim: 0.24f, Slots: "Sight"),
            ["lastac2"] = new(Aim: 0.05f, Slots: "Tactical"),
            ["klesch2u"] = new(Aim: 0.09f, Slots: "Tactical"),
            ["baldrpro"] = new(Aim: 0.06f, Slots: "Tactical"),
            ["tbl"] = new(Aim: 0.03f, Slots: "Tactical"),
        };

        runner.Add("defs/attachment: 89 项、id 唯一、M4 多类与 SKS 内弹仓均覆盖", () =>
        {
            Check.Equal(89, AttachmentDefs.All.Count);
            Check.Equal(expected.Count, AttachmentDefs.All.Count, "expectation coverage");
            Check.Equal(89, AttachmentDefs.All.Select(d => d.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Check.Equal(24, AttachmentDefs.All.Count(d => d.Ownership == "m4a1"), "M4 items");
            Check.True(AttachmentDefs.TryGet("sks_integral_mag", out _), "integral mag exists without old ItemSystem");
        });

        foreach (var kv in expected)
        {
            runner.Add($"defs/attachment: {kv.Key} 旧代码数值一致", () =>
            {
                Check.True(AttachmentDefs.TryGet(kv.Key, out var d), "definition present");
                var e = kv.Value;
                Check.Close(e.Kb, d.KnockBackMult, 0f, "knockBack");
                Check.Close(e.Spread, d.SpreadMult, 0f, "spread");
                Check.Close(e.Loudness, d.LoudnessMult, 0f, "loudness");
                Check.Close(e.Condition, d.ConditionLossMult, 0f, "condition");
                Check.Close(e.Hip, d.HipFireSpreadMult, 0f, "hip fire");
                Check.Close(e.Aim, d.AimTimeDelta, 0f, "aim");
                Check.Equal(e.Slots, string.Join(",", d.Slots), "slots");
                Check.Equal(e.Owner, d.Ownership ?? "", "ownership");
                Check.False(string.IsNullOrEmpty(d.IconFile), "icon required");
                Check.Equal(kv.Key == "lastac2" || kv.Key == "klesch2u" || kv.Key == "baldrpro" || kv.Key == "tbl" ? "flashlight" : "bruisekit", d.TemplateId);
                if (kv.Key != "sks_integral_mag")
                {
                    Check.Close(0.1f, d.Weight, 0f, "weight");
                    Check.Equal(0, d.Value, "value");
                    Check.Equal(5, d.Recognition, "recognition");
                }
            });
        }

        runner.Add("defs/attachment: 注册/生成字段及图标 PPU 的旧差异被保留", () =>
        {
            AttachmentDef Get(string id) => AttachmentDefs.All.Single(d => d.Id == id);
            foreach (var d in AttachmentDefs.All)
            {
                bool powered = d.SmallBattery || AttachmentDefs.PrimarySlot(d.Id) == AttachmentSlot.Sight;
                if (d.Id != "sks_integral_mag") Check.Equal(!powered, d.DestroyAtZeroCondition, d.Id + " destroy");
                if (powered) Check.Equal("attachment", d.SpawnTags, d.Id + " spawn tags");
            }
            foreach (var id in new[] { "mrs", "eotech553", "hhs1", "specterdr", "monstr2x32", "ta01nsn", "razorhd", "pm2" })
                Check.True(Get(id).PdcPrerequisite, id + " old PDC prerequisite");
            Check.False(Get("dp").PdcPrerequisite);
            Check.False(Get("acrop1").PdcPrerequisite);
            Check.Equal(20f, Get("vipercut").SpawnIconPpu);
            Check.Equal(20f, Get("ps9").SpawnIconPpu);
            Check.Equal(20f, Get("um3").SpawnIconPpu);
            Check.Equal(7f, Get("lastac2").SpawnIconPpu);
            Check.Equal("guns/dvl10/dvl10silenced_piece.png", Get("dvl10_silenced").IconFile);
            Check.Equal(13.2f, Get("dvl10_silenced").SpawnIconPpu);
            Check.Equal(11f, Get("opforaa47").RegisteredIconPpu);
            Check.Equal(14f, Get("mrs").RegisteredIconPpu);
        });

        runner.Add("defs/attachment: 88 项图标 PPI 与旧实现逐项一致（审计 M4 / M5）", () =>
        {
            // 期望值逐项抄自 HEAD 的 *ItemSystem.cs（Sprite.Create 的 pixelsPerUnit），
            // 注册图标与世界图标在旧实现里是同一个 Sprite。
            var expected = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
            ["ac858"] = 13.2f,
            ["acrop1"] = 14f,
            ["acs"] = 14f,
            ["adarwood"] = 14f,
            ["afg"] = 14f,
            ["ags74"] = 14f,
            ["akml"] = 14f,
            ["awlw"] = 14f,
            ["axmc_grip"] = 13.2f,
            ["b10mb19"] = 14f,
            ["b25ur1"] = 14f,
            ["baldrpro"] = 7f,
            ["cobra"] = 14f,
            ["cqr47"] = 11f,
            ["ctr"] = 14f,
            ["dp"] = 14f,
            ["ds150fde"] = 14f,
            ["dtk1"] = 14f,
            ["dtk4m"] = 14f,
            ["dtkp"] = 14f,
            ["dvl10_silenced"] = 13.2f,
            ["dynacomp"] = 14f,
            ["eotech553"] = 14f,
            ["ergo"] = 14f,
            ["f1st2pc"] = 14f,
            ["g3port"] = 14f,
            ["hekate_dt338"] = 13.2f,
            ["hexagon_sks"] = 14f,
            ["hexagonak_hg"] = 14f,
            ["hexagonakm"] = 14f,
            ["hhs1"] = 14f,
            ["kacris"] = 14f,
            ["klesch2u"] = 7f,
            ["kocherga"] = 11f,
            ["kx3"] = 14f,
            ["lastac2"] = 7f,
            ["lvoa"] = 14f,
            ["lw9"] = 14f,
            ["m4longbarrel"] = 14f,
            ["mg47"] = 14f,
            ["miad"] = 14f,
            ["moeakm"] = 14f,
            ["moefde"] = 14f,
            ["moefg"] = 14f,
            ["moesg"] = 14f,
            ["moesl"] = 14f,
            ["monstr2x32"] = 14f,
            ["mrs"] = 14f,
            ["mtu017"] = 22.5f,
            ["nt4"] = 14f,
            ["opforaa47"] = 11f,
            ["osprey9"] = 14f,
            ["p2"] = 14f,
            ["p90attenuator"] = 14f,
            ["pdc"] = 14f,
            ["pm2"] = 14f,
            ["ps9"] = 20f,
            ["razorhd"] = 14f,
            ["rk0"] = 14f,
            ["rk2"] = 14f,
            ["rk3"] = 14f,
            ["rotor43"] = 14f,
            ["rotor43762"] = 14f,
            ["sakerasr556"] = 14f,
            ["se5"] = 14f,
            ["shift"] = 14f,
            ["sks_mc"] = 22.5f,
            ["smrmk16"] = 14f,
            ["specterdr"] = 14f,
            ["srd9"] = 14f,
            ["srvvakm"] = 14f,
            ["starkarrg"] = 14f,
            ["ta01nsn"] = 14f,
            ["tapco_intrafuse"] = 22.5f,
            ["tbl"] = 7f,
            ["td120001"] = 14f,
            ["tmb338lm"] = 13.2f,
            ["tsm338lm"] = 13.2f,
            ["uas_sks"] = 22.5f,
            ["um3"] = 20f,
            ["ump_oem"] = 14f,
            ["viper"] = 14f,
            ["vipercut"] = 20f,
            ["vipermod1"] = 14f,
            ["vp09"] = 14f,
            ["wasr"] = 14f,
            ["wt0032_1"] = 14f,
            ["zhukovs"] = 11f,
            };
            Check.Equal(88, expected.Count, "legacy table size");
            foreach (var kv in expected)
            {
                var def = AttachmentDefs.All.SingleOrDefault(d => d.Id == kv.Key);
                Check.True(def != null, kv.Key + " must exist in AttachmentDefs");
                Check.Equal(kv.Value, def!.RegisteredIconPpu ?? -1f, kv.Key + " registered icon PPU");
                Check.Equal(kv.Value, def.SpawnIconPpu, kv.Key + " world icon PPU");
            }
        });

        runner.Add("defs/attachment: 倍镜强度系数 = 标称倍率 / 3（3x 档对齐原版护目镜）", () =>
        {
            // 实机 2026-12-11：倍镜放大太大。强度 = 原版前瞻常量 5 × ZoomFactor，
            // 护目镜（autozoomgoggles）就是常量 5 本身；用户定标 3x 档对齐护目镜，其余按标称倍率等比。
            var nominals = new Dictionary<string, float[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["hhs1"] = new[] { 1f, 3f },
                ["specterdr"] = new[] { 1f, 4f },
                ["monstr2x32"] = new[] { 2f },
                ["ta01nsn"] = new[] { 4f },
                ["razorhd"] = new[] { 1f, 3f, 6f },
                ["pm2"] = new[] { 1f, 3f, 6f, 8f },
            };
            foreach (var kv in nominals)
            {
                Check.True(AttachmentDefs.TryGet(kv.Key, out var def), kv.Key + " must exist");
                Check.Equal(kv.Value.Length, def.ZoomNominals.Length, kv.Key + " nominal count");
                Check.Equal(kv.Value.Length, def.ZoomFactors.Length, kv.Key + " factor count");
                for (int i = 0; i < kv.Value.Length; i++)
                {
                    Check.Close(kv.Value[i], def.ZoomNominals[i], 0f, kv.Key + " nominal");
                    Check.Close(kv.Value[i] / 3f, def.ZoomFactors[i], 0.0001f, kv.Key + " strength factor");
                }
            }
            Check.Close(1f, AttachmentDefs.ZoomFactorFor(3f), 0f, "3x must equal the goggles baseline");
            Check.Close(3f, AttachmentDefs.GogglesBaselineNominal, 0f, "goggles baseline nominal");
            Check.Equal(nominals.Count, AttachmentDefs.All.Count(d => d.ZoomFactors.Length > 0),
                "only the six magnified sights carry zoom factors");
        });

        runner.Add("defs/powered: 4 夜视与 2 耳机的真实注册数值和续航", () =>
        {
            Check.Equal(6, PoweredWearableDefs.All.Length);
            var values = new[]
            {
                ("pvs14", 0.3f, 30, 7, 1f / 600f),
                ("gpnvg18", 0.44f, 35, 7, 1f / 360f),
                ("pvs31a", 0.24f, 55, 9, 1f / 960f),
                ("t7", 0.3f, 39, 7, 1f / 1020f),
                ("tep300", 0.05f, 20, 7, 1f / 1200f),
                ("proflextac", 0.05f, 36, 7, 1f / 1200f),
            };
            foreach (var (id, weight, value, recognition, drain) in values)
            {
                var def = PoweredWearableDefs.All.Single(d => d.Id == id);
                Check.Close(weight, def.Weight, 0f, id + " weight");
                Check.Equal(value, def.Value, id + " value");
                Check.Equal(recognition, def.Recognition, id + " rec");
                Check.Close(drain, def.DrainPerSecond, 0f, id + " drain");
            }
            var tep = PoweredWearableDefs.All.Single(d => d.Id == "tep300");
            Check.Close(0.60f, tep.PoweredHearingProtection, 0f);
            Check.Close(0.50f, tep.UnpoweredHearingProtection, 0f);
            Check.Close(5f, tep.PoweredVolume, 0f);
            Check.Close(-13f, tep.UnpoweredVolume, 0f);
            Check.Close(1.2f, tep.PoweredDistance, 0f);
            Check.Close(0.4f, tep.UnpoweredDistance, 0f);
            var pro = PoweredWearableDefs.All.Single(d => d.Id == "proflextac");
            Check.Close(0.70f, pro.PoweredHearingProtection, 0f);
            Check.Close(0.60f, pro.UnpoweredHearingProtection, 0f);
            Check.Close(5.5f, pro.PoweredVolume, 0f);
            Check.Close(-14f, pro.UnpoweredVolume, 0f);
            Check.Close(1.4f, pro.PoweredDistance, 0f);
            Check.Close(0.25f, pro.UnpoweredDistance, 0f);
            Check.True(PoweredWearableDefs.All.Single(d => d.Id == "t7").Thermal);
            Check.Close(0.994f, PoweredWearableDefs.All.Single(d => d.Id == "pvs31a").ClearRadius, 0f);
            Check.True(PoweredWearableDefs.All.Single(d => d.Id == "pvs14").CompatibleHelmets.Contains("6b47"));
            Check.False(PoweredWearableDefs.All.Single(d => d.Id == "gpnvg18").CompatibleHelmets.Contains("6b47"));
            Check.False(PoweredWearableDefs.All.Single(d => d.Id == "pvs31a").CompatibleHelmets.Contains("6b47"));
        });

        runner.Add("rules/attachment: 典型组合倍率与旧代码一致", () =>
        {
            var combo = new[] { "moeakm", "zhukovs", "rk3", "mrs", "dtk4m" };
            var stats = AttachmentRules.Aggregate(combo);
            Check.Close(0.99f * 0.81f * 0.975f * 0.924f, stats.KnockBack, 0.000001f);
            Check.Close(0.94f * 0.99f * 0.90f, stats.Spread, 0.000001f);
            Check.Close(0.55f, stats.Loudness, 0f);
            Check.Close(0.97f, stats.Condition, 0f);
            var tapco = AttachmentRules.Aggregate(new[] { "tapco_intrafuse" });
            Check.Close(1.26f, tapco.KnockBack, 0f);
            Check.Close(0.98f, tapco.Condition, 0f);
            Check.Close(0.95f * 0.82f, AttachmentRules.Aggregate(new[] { "tapco_intrafuse", "ctr" }).KnockBack, 0f);
            Check.Close(-0.22f, AttachmentRules.AimDelta("tapco_intrafuse", new[] { "ctr" }), 0f);
            Check.Close(0.30f, AttachmentRules.AimDelta("tapco_intrafuse", Array.Empty<string>()), 0f);
            var ax = AttachmentRules.Aggregate(new[] { "tmb338lm", "tsm338lm" });
            Check.Close(0.795f * 0.945f, ax.KnockBack, 0.000001f);
            Check.Close(0.47f, ax.Loudness, 0f);
        });

        runner.Add("rules/attachment: 兼容、顺序与级联回归", () =>
        {
            Check.True(AttachmentRules.CanAttach("m4a1", "hexagonakm", Array.Empty<string>(), false).Allowed);
            Check.True(AttachmentRules.CanAttach("m4a1", "rotor43762", Array.Empty<string>(), false).Allowed);
            Check.True(AttachmentRules.CanAttach("akm", "hexagonakm", Array.Empty<string>(), false).Allowed, "generic hexagon fits AKM");
            Check.True(AttachmentRules.CanAttach("sks", "dtk1", new[] { "wt0032_1" }, false).Allowed);
            Check.False(AttachmentRules.CanAttach("sks", "wt0032_1", new[] { "dtk1" }, false).Allowed);
            Check.True(AttachmentRules.CanAttach("axmc", "tsm338lm", new[] { "tmb338lm" }, false).Allowed);
            Check.False(AttachmentRules.CanAttach("axmc", "tsm338lm", Array.Empty<string>(), false).Allowed);
            Check.False(AttachmentRules.CanAttach("akm", "cqr47", new[] { "rk3" }, false).Allowed);
            Check.False(AttachmentRules.CanAttach("sks", "razorhd", new[] { "uas_sks" }, false).Allowed);
            Check.True(AttachmentRules.CanAttach("sks", "razorhd", new[] { "mtu017" }, false).Allowed);
            Check.False(AttachmentRules.CanAttach("glock17", "mrs", Array.Empty<string>(), false).Allowed);
            Check.True(AttachmentRules.CanAttach("glock17", "mrs", new[] { "um3" }, false).Allowed);
            var barrel = AttachmentRules.CanAttach("m4a1", "m4longbarrel", new[] { "moesl", "shift", "nt4" }, false);
            Check.True(barrel.Allowed);
            Check.True(barrel.DetachBeforeAttach.Contains("moesl") && barrel.DetachBeforeAttach.Contains("nt4"));
            var deps = AttachmentRules.GetDetachDependents("tapco_intrafuse", new[] { "tapco_intrafuse", "ctr", "shift" });
            Check.True(deps.Contains("ctr") && deps.Contains("shift"),
                "old Tapco detaches M4 stock and installed foregrip; actual=" + string.Join(",", deps));
            Check.Equal(2, deps.Count, "each dependent must be detached exactly once");
            Check.True(AttachmentRules.LongBarrelWithoutHandguard("m4a1", new[] { "m4longbarrel" }));
            var axmcGripDependents = AttachmentRules.GetDetachDependents("axmc_grip", new[] { "axmc_grip", "ac858", "tmb338lm" });
            Check.Equal(0, axmcGripDependents.Count,
                "old AXMC grip detaches only itself, without affecting muzzle accessories");
            var tapcoCascade = AttachmentRules.GetDetachDependents("m4longbarrel", new[] { "m4longbarrel", "lvoa", "shift", "nt4" });
            Check.True(tapcoCascade.Contains("shift") && tapcoCascade.Contains("lvoa"),
                "barrel detaches the handguard and its installed foregrip exactly once");
        });

        runner.Add("rules/attachment: 开火效果的伤害、火光与恢复边界不变", () =>
        {
            var plan = AttachmentRules.BuildFirePlan(new[] { "m4longbarrel", "hexagonakm" }, false);
            Check.Close(0.94f * 0.985f, plan.KnockBack, 0f);
            Check.Close(0.90f, plan.Spread, 0f);
            Check.Close(10f, plan.DamageAdd, 0f);
            Check.Close(1.14f - 0.35f, plan.BarrelDelta, 0.00001f);
            Check.True(plan.HideMuzzle);
            Check.True(plan.LegacyBarrelRestoreOverwrite, "preserve old restore overwrite quirk");
            Check.Equal("generic", plan.SilencedSound);
            var dvl = AttachmentRules.BuildFirePlan(new[] { "dvl10_silenced" }, false);
            Check.False(dvl.HideMuzzle, "DVL old branch does not hide muzzle");
            Check.Close(0f, dvl.BarrelDelta, 0f);
            var dtk = AttachmentRules.BuildFirePlan(new[] { "dtk1" }, false);
            Check.True(dtk.HideMuzzle);
            Check.False(dtk.UsesGenericSilencedSound);
            Check.Equal("", dtk.SilencedSound);
        });
    }
}
