using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// W2 第二批（护具）数值核对。期望值逐字抄自已删除的 *ItemSystem.cs：
/// 11 个弹挂甲（子代理逐文件提取）、20 个纯护甲/胸挂 + 9 个头盔 + 2 个面罩
/// （本地结构化提取）、2 个插板（ArmorPlateItemSystem）。
/// 同时锁定「生成期是否覆写 Stats」这类容易在收敛时丢掉的差异。
/// </summary>
internal static class WearableValueTests
{
    private sealed record Expect(
        float Weight, int Value, int Recognition, float Armor, float Isolation,
        float? HitMultiplier, bool DestroyAtZero, string Slot, string Limb, int VisualOffset,
        string Category, float Capacity = 0f, float MaxPerItem = 0f, float Encumbrance = 0f,
        float DecaySeconds = 0f, bool SpawnHit = false, bool SpawnDecay = false,
        bool SpawnSync = false, bool SkipTags = false, bool StripLights = false);

    private static readonly Dictionary<string, Expect> Expected = new(StringComparer.OrdinalIgnoreCase)
    {
        // ---- 弹挂甲 ----
        ["mbss"] = new(1.5f, 35, 5, 1.0f, 0.1f, 0.25f, true, "outertorso", "UpTorso", 5, "utility",
            2f, 1f, 0.3f, SpawnHit: true),
        ["tv115"] = new(1.3f, 37, 5, 0.5576f, 0.1f, 0.2f, false, "outertorso", "UpTorso", 5, "utility",
            2.2f, 1f, 0.36f, SpawnHit: true),
        ["tv110"] = new(3f, 45, 5, 1.0202f, 0.1f, 0.17f, false, "outertorso", "UpTorso", 5, "utility",
            3.2f, 2f, 0.4f, SpawnHit: true),
        ["sppcv2"] = new(2.7f, 44, 5, 0.9531f, 0.11f, 0.17f, false, "outertorso", "UpTorso", 5, "utility",
            3f, 2f, 0.35f),
        ["mk4a"] = new(3.7f, 55, 6, 0.7857f, 0.13f, 0.15f, false, "outertorso", "UpTorso", 5, "utility",
            3.5f, 2f, 0.35f),
        ["sieger"] = new(5.2f, 66, 7, 1.1978f, 0.13f, 0.13f, false, "outertorso", "UpTorso", 5, "utility",
            5.5f, 2f, 0.3f),
        ["6b516"] = new(4f, 26, 5, 0.4837f, 0.16f, 0.4f, false, "outertorso", "UpTorso", 5, "utility",
            1.3f, 1f, 0.60f, SpawnHit: true),
        ["ttsk"] = new(3.5f, 70, 5, 1.8653f, 0.08f, 0.21f, false, "outertorso", "UpTorso", 5, "utility",
            2.5f, 1f, 0.5f, SpawnHit: true),
        ["avste"] = new(4.8f, 69, 5, 1.8653f, 0.08f, 0.24f, false, "outertorso", "UpTorso", 5, "utility",
            2f, 0.75f, 0.70f, SpawnHit: true),
        ["lv119"] = new(4.8f, 74, 5, 1.8653f, 0.11f, 0.2f, false, "outertorso", "UpTorso", 5, "utility",
            4.4f, 2f, 0.34f),
        ["6b45"] = new(4.4f, 64, 5, 1.2371f, 0.11f, 0.19f, false, "outertorso", "UpTorso", 5, "utility",
            4f, 1.7f, 0.40f, SpawnHit: true),

        // ---- 纯护甲 ----
        ["drd"] = new(1.5f, 24, 4, 0.5576f, 0.07f, 0.27f, true, "outertorso", "UpTorso", 5, "utility",
            DecaySeconds: 19800f),
        ["mfun"] = new(1.6f, 24, 4, 0.5974f, 0.07f, 0.25f, true, "outertorso", "UpTorso", 5, "utility",
            DecaySeconds: 19800f, SpawnHit: true, SpawnDecay: true),
        ["paca"] = new(1.3f, 17, 4, 0.3231f, 0.07f, 0.3f, true, "outertorso", "UpTorso", 5, "utility"),
        ["thor"] = new(2.7f, 36, 4, 1.0877f, 0.1f, 0.15f, false, "outertorso", "UpTorso", 5, "utility", SpawnHit: true),
        ["trooper"] = new(3.2f, 37, 4, 1.1978f, 0.06f, 0.17f, false, "outertorso", "UpTorso", 5, "utility", SpawnHit: true),
        ["6b13"] = new(3f, 44, 4, 1.1978f, 0.11f, 0.21f, false, "outertorso", "UpTorso", 5, "utility"),
        ["gzhel_k"] = new(4.7f, 53, 5, 1.4155f, 0.08f, 0.2f, false, "outertorso", "UpTorso", 5, "utility"),
        ["redut_t5"] = new(5f, 67, 5, 1.2831f, 0.17f, 0.15f, false, "outertorso", "UpTorso", 5, "utility"),
        ["6b43"] = new(6f, 75, 5, 2.3333f, 0.22f, 0.14f, false, "outertorso", "UpTorso", 5, "utility"),
        ["hpc"] = new(2.1f, 50, 4, 1.6808f, 0.04f, 0.23f, false, "outertorso", "UpTorso", 5, "utility"),
        ["hgrid"] = new(2f, 64, 5, 1.8653f, 0.08f, 0.35f, false, "outertorso", "UpTorso", 5, "utility"),
        ["slick"] = new(4.6f, 66, 5, 1.8653f, 0.08f, 0.21f, false, "outertorso", "UpTorso", 5, "utility"),

        // ---- 胸挂（bandolier，无护甲，不写受击倍率）----
        ["blackrock"] = new(2f, 41, 4, 0f, 0.04f, null, true, "bandolier", "UpTorso", 6, "utility",
            4.7f, 1.8f, 0.35f, DecaySeconds: 25200f),
        ["bankrobber"] = new(0.6f, 24, 3, 0f, 0.02f, null, true, "bandolier", "UpTorso", 6, "utility",
            2.5f, 1f, 0.54f, DecaySeconds: 21600f, SpawnDecay: true),
        ["commando"] = new(1.5f, 34, 5, 0f, 0.02f, null, true, "bandolier", "UpTorso", 6, "utility",
            4f, 1.2f, 0.45f, DecaySeconds: 27000f),
        ["idea"] = new(0.2f, 16, 3, 0f, 0.02f, null, true, "bandolier", "UpTorso", 6, "utility",
            2f, 1f, 0.60f, DecaySeconds: 14400f),
        ["lbcr"] = new(1.6f, 36, 5, 0f, 0.02f, null, true, "bandolier", "UpTorso", 6, "utility",
            4.2f, 2f, 0.40f, DecaySeconds: 27000f),
        ["type56"] = new(0.5f, 27, 4, 0f, 0.03f, null, true, "bandolier", "UpTorso", 6, "utility",
            3.5f, 1f, 0.54f, DecaySeconds: 25200f, SpawnDecay: true),
        ["umka"] = new(1.7f, 31, 4, 0f, 0.14f, null, true, "bandolier", "UpTorso", 6, "utility",
            4f, 1.5f, 0.55f, DecaySeconds: 21600f, SpawnDecay: true),
        ["wtchestrig"] = new(0.9f, 27, 4, 0f, 0.02f, null, true, "bandolier", "UpTorso", 6, "utility",
            3.5f, 1.5f, 0.55f, DecaySeconds: 23400f, SpawnDecay: true),

        // ---- 头盔 ----
        ["6b47"] = new(0.4f, 38, 7, 1.334f, 0.11f, 0.4f, true, "hat", "Head", 8, "custom", SpawnHit: true),
        ["calman"] = new(0.35f, 40, 7, 1.334f, 0.1f, 0.39f, true, "hat", "Head", 8, "custom"),
        ["exfil"] = new(0.65f, 46, 7, 1.59f, 0.1f, 0.36f, true, "hat", "Head", 8, "custom"),
        ["fastmt"] = new(0.5f, 44, 7, 1.596f, 0.1f, 0.39f, true, "hat", "Head", 8, "custom"),
        ["ryst"] = new(1.2f, 55, 7, 3.381f, 0.2f, 0.33f, true, "hat", "Head", 8, "custom"),
        ["ssh68"] = new(0.6f, 36, 7, 1.247f, 0.11f, 0.45f, true, "hat", "Head", 8, "custom", SpawnHit: true),
        ["ulach"] = new(0.55f, 48, 7, 1.898f, 0.1f, 0.35f, true, "hat", "Head", 8, "custom", SpawnHit: true),
        ["tkfastmt"] = new(0.8f, 15, 6, 1f, 0.08f, 0.8f, true, "hat", "Head", 8, "custom",
            SpawnSync: true, SkipTags: true, StripLights: true),

        // ---- 面罩 ----
        ["fastvisor"] = new(0.2f, 20, 8, 0.0526f, 0f, 0.65f, true, "eyes", "Head", 6, "custom", SpawnSync: true),
        ["fastvisor2"] = new(0.35f, 32, 8, 0.0638f, 0f, 0.4f, true, "eyes", "Head", 6, "custom", SpawnSync: true),
    };

    private static IEnumerable<WearableDef> AllWearables =>
        ArmoredRigDefs.All.Concat(WearableDefs.All).Concat(ChestRigDefs.All);

    public static void Register(TestRunner runner)
    {
        runner.Add("defs/wearable: 41 项可穿戴定义 + 2 插板 = 42 物品，id 无重复", () =>
        {
            Check.Equal(11, ArmoredRigDefs.All.Length, "armored rigs");
            Check.Equal(22, WearableDefs.All.Length, "12 armor + 8 helmet + 2 visor");
            Check.Equal(8, ChestRigDefs.All.Length, "chest rigs");
            var all = AllWearables.ToList();
            Check.Equal(41, all.Count, "total wearables (31 armor/rig + 8 helmet + 2 visor)");
            Check.Equal(all.Count, all.Select(d => d.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                "duplicate wearable id");
            Check.Equal(Expected.Count, all.Count, "expectation table must cover every wearable");
        });

        foreach (var kv in Expected)
        {
            runner.Add($"defs/wearable: {kv.Key} 数值与旧 ItemSystem 一致", () =>
            {
                var def = AllWearables.Single(d => d.Id == kv.Key);
                var e = kv.Value;
                Check.Close(e.Weight, def.Weight, 0f, "weight");
                Check.Equal(e.Value, def.Value, "value");
                Check.Equal(e.Recognition, def.Recognition, "recognition");
                Check.Close(e.Armor, def.Armor, 0f, "wearableArmor");
                Check.Close(e.Isolation, def.Isolation, 0f, "isolation");
                Check.Equal(e.HitMultiplier, def.HitDurabilityLossMultiplier, "hitDurabilityLossMultiplier");
                Check.Equal(e.DestroyAtZero, def.DestroyAtZeroCondition, "destroyAtZeroCondition");
                Check.Equal(e.Slot, def.WearSlotId, "wearSlotId");
                Check.Equal(e.Limb, def.DesiredWearLimb, "desiredWearLimb");
                Check.Equal(e.VisualOffset, def.VisualOffset, "visualOffset");
                Check.Equal(e.Category, def.Category, "category");
                Check.Close(e.Capacity, def.ContainerCapacity, 0f, "container capacity");
                if (e.Capacity > 0f)
                {
                    Check.Close(e.MaxPerItem, def.ContainerMaxWeightPerItem, 0f, "container maxWeightPerItem");
                    Check.Close(e.Encumbrance, def.ContainerEncumbrance, 0f, "container encumbrance");
                }

                if (e.DecaySeconds > 0f)
                {
                    Check.Close(1f / e.DecaySeconds, def.DecayRatePerSecond ?? 0f, 0f, "decayRatePerSecond");
                    Check.Close(e.DecaySeconds / 60f, def.DecayMinutes, 0.001f, "decayMinutes");
                }
                else Check.False(def.DecayRatePerSecond.HasValue, "must not decay");

                Check.Equal(e.SpawnHit, def.SpawnWritesHitMultiplier, "spawnWritesHitMultiplier");
                Check.Equal(e.SpawnDecay, def.SpawnWritesDecay, "spawnWritesDecay");
                Check.Equal(e.SpawnSync, def.SpawnSyncsWearableStats, "spawnSyncsWearableStats");
                Check.Equal(e.SkipTags, def.SkipSetTags, "skipSetTags");
                Check.Equal(e.StripLights, def.StripPrefabLights, "stripPrefabLights");
                Check.False(string.IsNullOrEmpty(def.IconFile), "icon file required");
            });
        }

        runner.Add("defs/wearable: 11 个弹挂甲标记 IsArmoredRig，胸挂不算弹挂甲", () =>
        {
            Check.True(ArmoredRigDefs.All.All(d => d.IsArmoredRig), "all rigs flagged");
            Check.True(ArmoredRigDefs.All.All(d => d.ContainerCapacity > 0f), "all rigs are containers");
            Check.True(ChestRigDefs.All.All(d => !d.IsArmoredRig), "chest rigs are not armored rigs");
            Check.True(ChestRigDefs.All.All(d => d.WearSlotId == "bandolier"), "chest rigs use bandolier");
            var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "6b45", "6b516", "avste", "lv119", "mbss", "mk4a", "sieger", "sppcv2", "ttsk", "tv110", "tv115",
            };
            Check.True(expected.SetEquals(ArmoredRigDefs.All.Select(d => d.Id)),
                "rig set must match ArmoredRigWearPatch.ArmoredRigIds");
        });

        runner.Add("defs/wearable: 多部位贴图与透明占位与旧实现一致", () =>
        {
            WearableDef Get(string id) => AllWearables.Single(d => d.Id == id);
            Check.Equal((0f, -0.04f), (Get("sppcv2").WornOffsetX, Get("sppcv2").WornOffsetY), "sppcv2 worn offset");
            Check.Equal((0f, 0.04f), Get("sppcv2").ExtraWornOffsets["DownTorso"], "sppcv2 down offset");
            foreach (var id in new[] { "gzhel_k", "6b13", "mk4a", "6b45", "6b516" })
                Check.Equal("DownTorso", string.Join(",", Get(id).TransparentLimbs), id + " transparent DownTorso");
            Check.Equal(5, AllWearables.Count(d => d.TransparentLimbs.Length > 0), "five transparent placeholders");
            Check.Equal("DownTorso,ThighB,ThighF,UpArmB,UpArmF",
                string.Join(",", Get("redut_t5").ExtraWornFiles.Keys.OrderBy(x => x, StringComparer.Ordinal)),
                "redut_t5 covers thighs");
            Check.Equal("equipment/mk4a_arm.png", Get("mk4a").ExtraWornFiles["UpArmF"], "mk4a arm sprite");
            Check.Equal("equipment/mk4a_arm.png", Get("mk4a").ExtraWornFiles["UpArmB"], "mk4a arm sprite shared");
            // 6b516 的 6b516_down.png 在旧代码里没有任何调用点，必须用透明占位而不是该文件。
            Check.False(Get("6b516").ExtraWornFiles.ContainsKey("DownTorso"),
                "6b516_down.png was dead code; the placeholder is what actually shipped");
        });

        runner.Add("defs/wearable: 世界图标 PPU 逐项照抄 v2.1.0（头盔/面罩 8.5、护具 6、插板 32）", () =>
        {
            // v2.1.0 各 *ItemSystem 手写 Sprite.Create 的 PPU：头盔与面罩 8.5，
            // 弹挂甲 / 护甲 / 胸挂 6，插板 32（64x64 PNG）。
            // 归一化 PPU 会把 12x18 的弹挂甲从 2.00x3.00 缩成 1.33x2.00（实机反馈的「太小」），
            // 把 26x12 的面罩从 3.06x1.41 缩成 2.00x0.92，所以必须显式写死而不是归一化。
            foreach (var id in new[] { "6b47", "calman", "exfil", "fastmt", "ryst", "ssh68", "ulach", "tkfastmt", "fastvisor", "fastvisor2" })
                Check.Equal(8.5f, AllWearables.Single(d => d.Id == id).IconPpu, id + " icon ppu");
            foreach (var def in AllWearables.Where(d => d.Category == "utility"))
                Check.Equal(6f, def.IconPpu, def.Id + " icon ppu");
            Check.Equal(31, AllWearables.Count(d => d.IconPpu == 6f), "31 rig/armor/chest-rig at 6 ppu");
            Check.Equal(10, AllWearables.Count(d => d.IconPpu == 8.5f), "8 helmets + 2 visors at 8.5 ppu");
            Check.Equal(41, AllWearables.Count(d => d.IconPpu.HasValue), "every wearable pins its world-icon ppu");
            Check.Equal(32f, ArmorPlateDef.IconPpu, "armor plates keep their 32 ppu (64x64)");
        });

        runner.Add("icons: 注册器与生成配置都优先用 Def 上的显式世界图标 PPU", () =>
        {
            // 数据层只保证 Def 上有值；这里再钉住两条消费链路，
            // 避免以后又退回 WeaponAssets.GetIcon 的归一化 PPU。
            var index = new SourceIndex(RepoLayout.FindRoot());
            var registrar = SourceIndex.CodeOnly(index.Read("Core/WeaponDefinitionRegistrar.cs"));
            Check.Contains(registrar, "WeaponAssets.ResolveWorldPpu(entry)",
                "registrar must prefer the explicit world-icon ppu");
            Check.Contains(registrar, "\"world\"",
                "explicit world icons need their own sprite cache variant");
            var runtime = SourceIndex.CodeOnly(index.Read("Runtime/Simulation/ItemDefinitionConfiguration.cs"));
            Check.Contains(runtime, "WeaponAssets.GetWorldIcon(entry)",
                "spawned items must use the same world-icon ppu as the registry");
            // ResolveWorldPpu 必须覆盖每一种带显式 IconPpu 的 Def，漏掉一类就会退回归一化 PPU。
            var assets = SourceIndex.CodeOnly(index.Read("Core/WeaponAssets.cs"));
            foreach (var branch in new[] { "entry.WearableDef", "entry.ArmorPlate", "entry.Backpack",
                         "entry.Keycard", "entry.Food", "entry.AmmoBox" })
                Check.Contains(assets, branch, "ResolveWorldPpu must read " + branch);
        });

        runner.Add("defs/plate: 两块插板数值与 ArmorPlateItemSystem 一致", () =>
        {
            Check.Equal(2, ArmorPlateDefs.All.Length);
            var cheap = ArmorPlateDefs.All.Single(p => p.Id == "cheapplate");
            var adv = ArmorPlateDefs.All.Single(p => p.Id == "advancedplate");
            Check.Close(0.5f, cheap.Weight, 0f);
            Check.Equal(10, cheap.Value);
            Check.Close(0.3f, adv.Weight, 0f);
            Check.Equal(22, adv.Value);
            Check.Equal(2, ArmorPlateDef.Recognition);
            Check.Equal("equipment/cheapplate.png", cheap.IconFile);
            Check.Equal("equipment/advancedplate.png", adv.IconFile);
        });
    }
}
