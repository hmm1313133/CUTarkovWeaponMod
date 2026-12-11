using System;
using System.Collections.Generic;
using System.Linq;
using CUTarkovWeaponMod.Core.Defs;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// W2 第一批数值核对：期望值**逐字抄自已删除的 *ItemSystem.cs 方法体**
/// （Alyonka/Tarker/Slickers/Sugar/Peas/Mre/Iskra/Noodles/CookedNoodles/Crackers/Croutons、
/// 11 个背包、3 张钥匙卡），不是从 Core/WeaponItemSpec.cs 的推断值抄。
/// 任何一项漂移都意味着重构改变了玩法数值，必须回退。
/// </summary>
internal static class DefinitionValueTests
{
    private sealed record FoodExpect(
        float Weight, int Value, int Recognition, float DecayMinutes, bool ScaleWeight,
        float Nutrition, float EatWeight, float Thirst, float Happiness, float Sickness,
        string Sound, float Cost, FoodConsumeKind Consume, bool RequirePositive);

    private sealed record PackExpect(
        float Weight, int Value, int Recognition, float Capacity, float MaxPerItem,
        float Encumbrance, float Rippable, float DecaySeconds, bool RegisterDecay);

    public static void Register(TestRunner runner)
    {
        var foods = new Dictionary<string, FoodExpect>(StringComparer.OrdinalIgnoreCase)
        {
            ["alyonka"] = new(0.18f, 7, 4, 150f, true, 5f, 0.13f, -3f, 1.8f, 19f, "eatCrunch", 0.2f, FoodConsumeKind.ConditionThenDestroy, false),
            ["tarker"] = new(0.15f, 8, 4, 0f, true, 6f, 0.12f, -2f, 1.3f, 0f, "eatFlesh", 0.334f, FoodConsumeKind.ConditionThenDestroy, false),
            ["slickers"] = new(0.15f, 5, 4, 240f, true, 7f, 0.15f, -3f, 2f, 22f, "eatCrunch", 0.5f, FoodConsumeKind.ConditionThenDestroy, false),
            ["sugar"] = new(0.5f, 13, 4, 600f, true, 6f, 0.12f, -4f, -0.2f, 2f, "eatCrunch", 0.125f, FoodConsumeKind.ConditionThenDestroy, false),
            ["peas"] = new(0.8f, 8, 4, 900f, true, 6f, 0.02f, 4f, 0.2f, 0f, "eatFlesh", 0.334f, FoodConsumeKind.ConditionOnly, true),
            ["mre"] = new(1f, 23, 4, 0f, true, 20f, 0.2f, 3f, 1.5f, 0f, "eatFlesh", 0.334f, FoodConsumeKind.ConditionOnly, true),
            ["iskra"] = new(0.9f, 27, 4, 0f, true, 23f, 0.25f, 5f, 2f, 0f, "eatFlesh", 0.334f, FoodConsumeKind.ConditionOnly, true),
            ["cookednoodles"] = new(0.7f, 0, 4, 120f, true, 13f, 0.14f, 7f, 1.5f, 0f, "eatFlesh", 0.5f, FoodConsumeKind.ConditionOnly, true),
            ["noodles"] = new(0.3f, 6, 4, 1440f, true, 10f, 0.1f, -5f, 0.2f, 0f, "eatCrunch", 0.5f, FoodConsumeKind.ConditionOnly, true),
            ["crackers"] = new(0.2f, 2, 4, 0f, false, 3f, 0.08f, -1f, 0.5f, 0f, "eatCrunch", 0f, FoodConsumeKind.DestroyImmediately, false),
            ["croutons"] = new(0.2f, 3, 4, 0f, false, 6f, 0.08f, -3f, 1f, 0f, "eatCrunch", 0f, FoodConsumeKind.DestroyImmediately, false),
        };

        runner.Add("defs: 食物 11 项，id 无重复，全部在旧表中有对应条目", () =>
        {
            Check.Equal(11, FoodDefs.All.Length, "food count");
            Check.Equal(foods.Count, FoodDefs.All.Length, "expectation table must cover every food");
            Check.Equal(FoodDefs.All.Length, FoodDefs.All.Select(f => f.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                "duplicate food id");
        });

        foreach (var kv in foods)
        {
            runner.Add($"defs/food: {kv.Key} 数值与旧 ItemSystem 一致", () =>
            {
                var def = FoodDefs.All.Single(f => f.Id == kv.Key);
                var e = kv.Value;
                Check.Close(e.Weight, def.Weight, 0f, "weight");
                Check.Equal(e.Value, def.Value, "value");
                Check.Equal(e.Recognition, def.Recognition, "recognition");
                Check.Close(e.DecayMinutes, def.DecayMinutes, 0f, "decayMinutes");
                Check.Equal(e.ScaleWeight, def.ScaleWeightWithCondition, "scaleWeightWithCondition");
                Check.Close(e.Nutrition, def.Nutrition, 0f, "nutrition");
                Check.Close(e.EatWeight, def.EatWeight, 0f, "eatWeight");
                Check.Close(e.Thirst, def.ThirstDelta, 0f, "thirstDelta");
                Check.Close(e.Happiness, def.HappinessDelta, 0f, "happinessDelta");
                Check.Close(e.Sickness, def.SicknessDelta, 0f, "sicknessDelta");
                Check.Equal(e.Sound, def.SoundId, "sound");
                Check.Close(e.Cost, def.ConditionCost, 0f, "conditionCost");
                Check.Equal(e.Consume, def.Consume, "consume kind");
                Check.Equal(e.RequirePositive, def.RequirePositiveCondition, "requirePositiveCondition");
                Check.False(string.IsNullOrEmpty(def.IconFile), "icon file required");
                // v2.1.0 各食物 ItemSystem 手写 16 PPU（MRE 是 8）：归一化后 15x16 的图标
                // 会变成 2 个世界单位，旧值只有 1 个，世界图标必须显式钉住。
                Check.Equal(def.Id == "mre" ? 8f : 16f, def.IconPpu, "world icon ppu");
            });
        }

        var packs = new Dictionary<string, PackExpect>(StringComparer.OrdinalIgnoreCase)
        {
            ["daypack"] = new(0.5f, 30, 3, 5.5f, 3f, 0.44f, 7f, 21600f, true),
            ["berkut"] = new(0.6f, 30, 3, 5f, 4f, 0.45f, 6f, 21600f, true),
            ["scavpack"] = new(0.9f, 25, 3, 4.8f, 3f, 0.50f, 5f, 18000f, true),
            ["mysteryranch2day"] = new(0.8f, 35, 3, 5f, 4.2f, 0.35f, 7f, 21600f, true),
            ["pilgrim"] = new(1.6f, 40, 3, 7f, 4.5f, 0.40f, 8f, 21600f, true),
            ["ssoattack2"] = new(1.5f, 42, 3, 7.2f, 5.5f, 0.34f, 8f, 28080f, true),
            ["6sh118"] = new(3.0f, 50, 3, 14.2f, 8.5f, 0.30f, 10f, 31680f, true),
            ["6lbt2670"] = new(2.5f, 45, 3, 10.0f, 3.0f, 0.40f, 6f, 25200f, false),
            ["lk3f"] = new(0.6f, 15, 2, 4.4f, 2f, 0.55f, 5f, 14400f, true),
            ["partizan"] = new(0.4f, 35, 3, 5.5f, 3f, 0.64f, 6f, 21600f, true),
            ["readypack"] = new(0.6f, 20, 2, 4.8f, 2.2f, 0.50f, 5f, 16920f, true),
        };

        runner.Add("defs: 背包 11 项，id 无重复", () =>
        {
            Check.Equal(11, BackpackDefs.All.Length, "backpack count");
            Check.Equal(packs.Count, BackpackDefs.All.Length, "expectation table must cover every backpack");
            Check.Equal(BackpackDefs.All.Length, BackpackDefs.All.Select(b => b.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                "duplicate backpack id");
        });

        foreach (var kv in packs)
        {
            runner.Add($"defs/backpack: {kv.Key} 数值与旧 ItemSystem 一致", () =>
            {
                var def = BackpackDefs.All.Single(b => b.Id == kv.Key);
                var e = kv.Value;
                Check.Close(e.Weight, def.Weight, 0f, "weight");
                Check.Equal(e.Value, def.Value, "value");
                Check.Equal(e.Recognition, def.Recognition, "recognition");
                Check.Close(e.Capacity, def.Capacity, 0f, "capacity");
                Check.Close(e.MaxPerItem, def.MaxWeightPerItem, 0f, "maxWeightPerItem");
                Check.Close(e.Encumbrance, def.EncumbranceMultiplier, 0f, "encumberanceMult");
                Check.Close(e.Rippable, def.RippableAmount, 0f, "rippable");
                Check.Close(1f / e.DecaySeconds, def.DecayRatePerSecond, 0f, "decayRatePerSecond");
                Check.Close(e.DecaySeconds / 60f, def.DecayMinutes, 0.001f, "decayMinutes");
                Check.Close(100f / e.DecaySeconds, def.RotSpeed, 0.0001f, "rotSpeed");
                Check.Equal(e.RegisterDecay, def.RegisterDecay, "registerDecay");
                Check.False(string.IsNullOrEmpty(def.IconFile), "icon file required");
                // v2.1.0 各背包 ItemSystem 手写 6 PPU（穿戴图 7）：24x24 的图在归一化下只有 2.00x2.00，
                // 旧值是 4.00x4.00，所以世界图标必须显式钉住。
                Check.Equal(6f, def.IconPpu, "world icon ppu");
            });
        }

        runner.Add("defs/backpack: 共享字段与旧代码一致（back/UpTorso/offset4/保温0.02/受击0/decay 2|4）", () =>
        {
            Check.Equal("back", BackpackDef.SlotId);
            Check.Equal("UpTorso", BackpackDef.WearLimb);
            Check.Equal(4, BackpackDef.VisualOffset);
            Check.Close(0.02f, BackpackDef.Isolation, 0f);
            Check.Close(0f, BackpackDef.HitDurabilityLossMultiplier, 0f,
                "文件头注释写的 5~8 是 RippableAmount，不是受击耐久倍率（附录 A）");
            Check.Equal((byte)6, BackpackDef.DecayFlags, "NoDecayWhenNotWorn(2) | NoDecayWhenStill(4)");
            Check.True(BackpackDefs.All.Single(b => b.Id == "6lbt2670").CopyMedkitTagRestriction,
                "6lbt2670 must keep the medkit tagRestriction copy");
            Check.Equal(1, BackpackDefs.All.Count(b => b.CopyMedkitTagRestriction), "only 6lbt2670 copies medkit tags");
        });

        runner.Add("defs/keycard: 3 张卡数值与旧 ItemSystem 一致", () =>
        {
            Check.Equal(3, KeycardDefs.All.Length);
            Check.Close(0.05f, KeycardDef.Weight, 0f);
            Check.Equal(100, KeycardDef.Value);
            Check.Equal(5, KeycardDef.Recognition);
            var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { "bluearea_keycard", "redarea_keycard", "weaponroom_keycard" };
            Check.True(expected.SetEquals(KeycardDefs.All.Select(c => c.Id)), "keycard ids");
            foreach (var card in KeycardDefs.All)
            {
                Check.False(string.IsNullOrEmpty(card.IconFile), card.Id + " icon");
                Check.False(string.IsNullOrEmpty(card.FallbackName), card.Id + " fallback name");
                Check.False(string.IsNullOrEmpty(card.FallbackDescription), card.Id + " fallback description");
            }

            // v2.1.0 各钥匙卡 ItemSystem 手写的世界图标 PPU：bluearea 18、weaponroom 18、
            // redarea 14。18x18 的 PNG 在归一化下变成 2.00x2.00（实机反馈的「过大」），
            // 显式值对应 1.00x1.00。
            var cardPpu = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                ["bluearea_keycard"] = 18f,
                ["weaponroom_keycard"] = 18f,
                ["redarea_keycard"] = 14f,
            };
            foreach (var card in KeycardDefs.All)
                Check.Equal(cardPpu[card.Id], card.IconPpu, card.Id + " world icon ppu");
        });
    }
}
