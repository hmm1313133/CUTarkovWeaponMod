using CUTarkovWeaponMod.Core;
using System;
using System.Collections.Generic;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;

using CUTarkovMedicalMod.Framework;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 拦截 Recipes.SetUpRecipes - 在原版配方加载后追加自定义子弹合成配方。
///
/// 合成系统结构（反编译所得）：
/// - Recipes.recipes: 静态 List&lt;Recipe&gt;
/// - Recipe: INT(智力要求), result(RecipeResult), items(List&lt;RecipeItem&gt;), category(RecipeCategory)
/// - RecipeResult: id(物品ID), amount(数量,默认1), resultCondition(默认1)
/// - RecipeItem 两种匹配模式：
///   A) specific=true → 精确匹配 Item.id == specificId
///   B) specific=false → 性质匹配，检查物品 ItemInfo.qualities 列表是否包含 RecipeItem.quality
/// - CraftingQuality: struct { string id, float amount } — 性质ID+强度
///   原版使用的性质ID: heatsource, firestarter, flammable, cutting, hammering,
///   nails, foliage, produce, dressing, rippable, bandage, container, tool 等
/// - RecipeCategory: Materials=0, Tools=1, Medicine=2, Utilities=3, Food=4
///
/// 关键注意事项：
/// - SetUpRecipes 末尾有后处理循环自动为有 specificId 的 RecipeItem 设置 specific=true，
///   但此 Postfix 在循环之后运行，必须手动设置 specific=true
/// - 同种材料需要多个时，必须添加多个 RecipeItem 条目（系统没有"数量"字段）
/// - 液体材料的 minimumCondition 表示需要的液体量（毫升）
/// - 非液体材料的 minimumCondition 表示最低耐久度（0~1 范围）
/// </summary>
[HarmonyPatch(typeof(Recipes), nameof(Recipes.SetUpRecipes))]
public static class RecipePatch
{
    // 一次性守卫：SetUpRecipes 可能被重复进入（读档/场景重载），防止自定义配方被反复追加。
    private static bool _recipesAdded;

    [HarmonyPostfix]
    public static void Postfix()
    {
        try
        {
            var recipes = Recipes.recipes;
            if (recipes == null)
            {
                Plugin.Log.LogWarning("[RecipePatch] Recipes.recipes is null!");
                return;
            }

            // 一次性守卫：移除循环只删 cookednoodles 等隐藏项，其余约 50 条自定义配方
            // 在重复进入 SetUpRecipes（读档/场景重载）时会被反复追加而翻倍。
            // 配方已追加过则整体跳过；首次进入的行为保持不变。
            if (_recipesAdded) return;

            // === 移除被封禁的原版配方 ===
            // 必须在添加自定义配方之前执行，确保索引连续
            // （HasForceBlockOverrides：全局关闭但存在单独强制拦截覆盖时仍需移除）
            if (VanillaBlockPatch.BlockEnabled || VanillaBlockPatch.HasForceBlockOverrides)
            {
                int blockedRecipes = 0;
                for (int i = recipes.Count - 1; i >= 0; i--)
                {
                    var recipe = recipes[i];
                    if (recipe.result != null &&
                        (VanillaBlockPatch.IsBlocked(recipe.result.id) ||
                         VanillaBlockPatch.HiddenFromLootPoolIds.Contains(recipe.result.id)))
                    {
                        recipes.RemoveAt(i);
                        blockedRecipes++;
                    }
                }

                // 重建配方索引（移除后有间隙）
                for (int i = 0; i < recipes.Count; i++)
                {
                    recipes[i].index = i;
                }

                if (blockedRecipes > 0)
                    Plugin.Log.LogInfo($"[RecipePatch] Removed {blockedRecipes} blocked vanilla weapon/ammo/mag/helmet recipes.");
            }

            // === 自定义子弹合成配方 ===
            // category = Materials(0), INT = 9

            // 338ucw: 2废料管+2钛棒+3易燃粉末+30ml生化流体+4弹壳+1热源+锤打工具 → 4发
            AddRecipe(recipes, Ammo338UCWItemSystem.ItemKey, 4,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 2),
                Specific("titaniumrod", 2),
                Specific("flammablepowder", 3),
                Liquid("biochem", 30f),
                Specific("casing", 4),
                ByQuality("heatsource"),
                ByQuality("hammering"));

            // 76239sp: 2废料管+2易燃粉末+10ml生化流体+4弹壳+锤打工具 → 4发
            AddRecipe(recipes, Ammo76239SPItemSystem.ItemKey, 4,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 2),
                Specific("flammablepowder", 2),
                Liquid("biochem", 10f),
                Specific("casing", 4),
                ByQuality("hammering"));

            // 76251bpz: 3废料管+3废料板+3易燃粉末+10ml生化流体+4弹壳+锤打工具 → 4发
            AddRecipe(recipes, Ammo76251BPZItemSystem.ItemKey, 4,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 3),
                Specific("scrappanel", 3),
                Specific("flammablepowder", 3),
                Liquid("biochem", 10f),
                Specific("casing", 4),
                ByQuality("hammering"));

            // 12g85 鹿弹: 1废料管+2废料板+1塑料块+2易燃粉末+5ml生化流体+4弹壳+锤打工具 → 4发
            AddRecipe(recipes, Ammo12g85ItemSystem.ItemKey, 4,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 1),
                Specific("scrappanel", 2),
                Specific("plasticchunk", 1),
                Specific("flammablepowder", 2),
                Liquid("biochem", 5f),
                Specific("casing", 4),
                ByQuality("hammering"));

            // 5728sb193: 1加工铜+4废料管+2易燃粉末+5ml生化流体+5弹壳+锤打工具 → 5发
            AddRecipe(recipes, Ammo5728SB193ItemSystem.ItemKey, 5,
                Recipes.RecipeCategory.Materials,
                Specific("processedcopper", 1),
                Specific("scraptube", 4),
                Specific("flammablepowder", 2),
                Liquid("biochem", 5f),
                Specific("casing", 5),
                ByQuality("hammering"));

            // 50copper: 1加工铜+1废料管+1废料板+2易燃粉末+5ml生化流体+5弹壳+锤打工具 → 5发
            AddRecipe(recipes, Ammo50CopperItemSystem.ItemKey, 5,
                Recipes.RecipeCategory.Materials,
                Specific("processedcopper", 1),
                Specific("scraptube", 1),
                Specific("scrappanel", 1),
                Specific("flammablepowder", 2),
                Liquid("biochem", 5f),
                Specific("casing", 5),
                ByQuality("hammering"));

            // 919pso: 1废料管+1废料板+2易燃粉末+15ml生化流体+7弹壳+锤打工具 → 7发
            AddRecipe(recipes, Ammo919PSOItemSystem.ItemKey, 7,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 1),
                Specific("scrappanel", 1),
                Specific("flammablepowder", 2),
                Liquid("biochem", 15f),
                Specific("casing", 7),
                ByQuality("hammering"));

            // 45fmj: 与919pso相同配方 → 7发
            AddRecipe(recipes, Ammo45FMJItemSystem.ItemKey, 7,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 1),
                Specific("scrappanel", 1),
                Specific("flammablepowder", 2),
                Liquid("biochem", 15f),
                Specific("casing", 7),
                ByQuality("hammering"));

            // 55645fmj: 2废料管+1废料板+1塑料块+2易燃粉末+20ml生化流体+5弹壳+锤打工具 → 5发
            AddRecipe(recipes, Ammo55645FMJItemSystem.ItemKey, 5,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 2),
                Specific("scrappanel", 1),
                Specific("plasticchunk", 1),
                Specific("flammablepowder", 2),
                Liquid("biochem", 20f),
                Specific("casing", 5),
                ByQuality("hammering"));

            // 939sp5: 4废料管+3废料板+2钉子+3易燃粉末+20ml生化流体+2锤打+1切割 -> 6发
            AddRecipe(recipes, Ammo939SP5ItemSystem.ItemKey, 6,
                Recipes.RecipeCategory.Materials,
                Specific("scraptube", 4),
                Specific("scrappanel", 3),
                Specific("nails", 2),
                Specific("flammablepowder", 3),
                Liquid("biochem", 20f),
                ByQuality("hammering"),
                ByQuality("hammering"),
                ByQuality("cutting"));

            // === 自定义弹匣合成配方 ===
            // 所有弹匣统一配方：3废料板+1弹匣基座+10ml生化流体+切割工具+锤打工具 → 1个

            AddRecipe(recipes, AXMCMagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 4),
                Specific("magazinebase", 2),
                Liquid("biochem", 15f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, DVL10MagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 3),
                Specific("magazinebase", 1),
                Liquid("biochem", 15f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, AKMMagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 4),
                Specific("magazinebase", 1),
                Liquid("biochem", 15f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, SksA5MagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 4),
                Specific("magazinebase", 1),
                Liquid("biochem", 15f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, DeagleMagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 3),
                Specific("magazinebase", 1),
                Liquid("biochem", 10f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, Glock17MagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 3),
                Specific("magazinebase", 1),
                Liquid("biochem", 10f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, M4A1MagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 4),
                Specific("magazinebase", 1),
                Liquid("biochem", 15f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, P90MagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 5),
                Specific("magazinebase", 3),
                Specific("wood", 1),
                Liquid("biochem", 10f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            AddRecipe(recipes, UMP45MagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 3),
                Specific("magazinebase", 1),
                Liquid("biochem", 10f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            // rpd_mag: 5废料板+1废料管+3弹匣基座+20ml生化流体+切割+锤打 → 1个RPD弹链盒
            AddRecipe(recipes, RPDMagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 5),
                Specific("scraptube", 1),
                Specific("magazinebase", 3),
                Liquid("biochem", 20f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            // usp_mag: 3废料板+1弹匣基座+10ml生化流体+切割+锤打 → 1个USP弹匣
            AddRecipe(recipes, USPMagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 3),
                Specific("magazinebase", 1),
                Liquid("biochem", 10f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            // vss_mag: 4废料板+1弹匣基座+15ml生化流体+切割+锤打 -> 1个VSS弹匣（同AKM弹匣配方）
            AddRecipe(recipes, VSSMagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 4),
                Specific("magazinebase", 1),
                Liquid("biochem", 15f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            // aa12_mag: 5废料板+1废料管+3弹匣基座+20ml生化流体+切割+锤打 → 1个AA-12弹鼓
            AddRecipe(recipes, AA12MagItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities,
                Specific("scrappanel", 5),
                Specific("scraptube", 1),
                Specific("magazinebase", 3),
                Liquid("biochem", 20f),
                ByQuality("cutting"),
                ByQuality("hammering"));

            // === 自定义插板合成配方 ===
            // category = Utilities(3)

            // 普通插板: 3废料板+1塑料+20ml生化流体+热源+锤打 -> 1个 (INT=8)
            AddArmorRecipe(recipes, ArmorPlateItemSystem.CheapPlateKey, 8,
                Specific("scrappanel", 3),
                Specific("plasticchunk", 1),
                Liquid("biochem", 20f),
                ByQuality("heatsource"),
                ByQuality("hammering"));

            // 高级插板: 2钛板+2塑料+1废料板+20ml生化流体+热源+锤打 -> 1个 (INT=10)
            AddArmorRecipe(recipes, ArmorPlateItemSystem.AdvancedPlateKey, 10,
                Specific("titaniumsheet", 2),
                Specific("plasticchunk", 2),
                Specific("scrappanel", 1),
                Liquid("biochem", 20f),
                ByQuality("heatsource"),
                ByQuality("hammering"));

            // === 食物配方 ===
            // 煮熟的方便面：90%+耐久方便面 + 2热源 + 100ml水 -> 1个，INT=5
            AddRecipe(recipes, CookedNoodlesItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Food,
                5, // INT = 5
                // 方便面（90%+耐久，消耗）
                new[] { new RecipeItem(0f) { specific = true, specificId = NoodlesItemSystem.ItemKey, minimumCondition = 0.9f, destroyItem = true } },
                // 2× 热源（不消耗）
                ByQuality("heatsource"),
                ByQuality("heatsource"),
                // 100ml 水（消耗）
                Liquid("water", 100f));

            // === 液体配方 ===
            // 注册糖水液体
            if (!Liquids.Registry.ContainsKey("sugarwater"))
            {
                Liquids.Registry["sugarwater"] = new LiquidType
                {
                    localeName = "sugarwater",
                    color = new Color(1f, 0.95f, 0.7f, 1f),
                    valuePerLiter = 10f,
                    onDrink = (ml, body) =>
                    {
                        float scale = ml * 0.01f;
                        body.Eat(3f * scale, 0.02f * scale);
                        body.thirst += 7f * scale;
                        body.happiness += 0.6f * scale;
                    },
                };
                Plugin.Log.LogInfo("[RecipePatch] Registered 'sugarwater' liquid.");
            }

            // 糖水配方：一包糖（10%+耐久）+ 100ml水 -> 100ml糖水，INT=5
            var sugarWaterRecipe = new Recipe
            {
                INT = 5,
                result = new RecipeResult
                {
                    id = "sugarwater",
                    isLiquid = true,
                    resultCondition = 100f, // 100ml
                    amount = 1,
                },
                items = new List<RecipeItem>
                {
                    // 一包糖（10%+耐久，不消耗由配方系统处理，Postfix 手动减 10%）
                    new RecipeItem(0f) { specific = true, specificId = SugarItemSystem.ItemKey, minimumCondition = 0.1f, destroyItem = false },
                    new RecipeItem(0f) { specific = true, specificId = "water", isLiquid = true, minimumCondition = 100f, destroyItem = true },
                },
                category = Recipes.RecipeCategory.Food,
            };
            sugarWaterRecipe.index = recipes.Count;
            recipes.Add(sugarWaterRecipe);
            RegisterOfficial(sugarWaterRecipe, "sugarwater");
            Plugin.Log.LogInfo("[RecipePatch] Added sugarwater liquid recipe.");

            Plugin.Log.LogInfo("[RecipePatch] Added 10 custom ammo recipes + 11 magazine recipes + 2 plate recipes + 1 food recipe + 1 liquid recipe.");

            // === Scav背包合成配方（与原版 bigpack 相同配方）===
            // 2绳+1木板+5帆布+3线+切割工具 → 1个，INT=13，Utilities
            AddRecipe(recipes, ScavPackItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities, 13,
                Specific("rope", 2),
                Specific("woodpanel", 1),
                Specific("canvas", 5),
                Specific("string", 3),
                ByQuality("cutting"));

            // TK Fast MT 头盔仿制品：2废料板 + 1废料管 + 3细绳 + 15ml生化流体 + 3捶打属性
            AddRecipe(recipes, TkFastMtItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Utilities, 11,
                Specific("scrappanel", 2),
                Specific("scraptube", 1),
                Specific("string", 3),
                Liquid("biochem", 15f),
                ByQuality("hammering"),
                ByQuality("hammering"),
                ByQuality("hammering"));

            // Leatherman 多功能工具钳：2废料管 + 1废料板 + 2细绳 + 2钉子性质 + 3切割性质 + 2捶打性质 → 1个，INT=12, Tools(1)
            AddRecipe(recipes, LeathermanItemSystem.ItemKey, 1,
                Recipes.RecipeCategory.Tools, 12,
                Specific("scraptube", 2),
                Specific("scrappanel", 1),
                Specific("string", 2),
                ByQuality("nails"),
                ByQuality("nails"),
                ByQuality("cutting"),
                ByQuality("cutting"),
                ByQuality("cutting"),
                ByQuality("hammering"),
                ByQuality("hammering"));

            Plugin.Log.LogInfo("[RecipePatch] Added 1 backpack recipe (scavpack) + 1 helmet recipe (tkfastmt) + 1 tool recipe (leatherman).");

            // === 护甲修复配方 ===
            // isRepair=true: 材料匹配时不忽略产物自身ID（允许用损坏的护甲作为材料）
            // resultCondition=1f: 修复后耐久满值
            // 材料需要：1个损坏的护甲（condition>0 不要求，任意耐久均可）+ 插板
            // 所有修理配方统一 INT=7

            // TV115、MBSS: 2普通插板
            AddRepairRecipe(recipes, TV115ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.CheapPlateKey, 2));
            AddRepairRecipe(recipes, MBSSItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.CheapPlateKey, 2));

            // MK4A、Thor、6B13: 1普通+1高级
            AddRepairRecipe(recipes, MK4AItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.CheapPlateKey, 1),
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 1));
            AddRepairRecipe(recipes, ThorItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.CheapPlateKey, 1),
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 1));
            AddRepairRecipe(recipes, SixB13ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.CheapPlateKey, 1),
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 1));

            // SPPCV2、6B45、TV110、Trooper、SiegeR: 2高级
            AddRepairRecipe(recipes, SPPCV2ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2));
            AddRepairRecipe(recipes, SixB45ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2));
            AddRepairRecipe(recipes, TV110ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2));
            AddRepairRecipe(recipes, TrooperItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2));
            AddRepairRecipe(recipes, SiegeRItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2));

            // RedutT5: 4普通+2高级
            AddRepairRecipe(recipes, RedutT5ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.CheapPlateKey, 4),
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2));

            // GzhelK、HPC: 2高级+1普通
            AddRepairRecipe(recipes, GzhelKItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2),
                Specific(ArmorPlateItemSystem.CheapPlateKey, 1));
            AddRepairRecipe(recipes, HPCItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 2),
                Specific(ArmorPlateItemSystem.CheapPlateKey, 1));

            // AVSTE、TTSK、LV119、Slick、HGrid: 3高级+2普通
            AddRepairRecipe(recipes, AVSTEItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 3),
                Specific(ArmorPlateItemSystem.CheapPlateKey, 2));
            AddRepairRecipe(recipes, TTSKItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 3),
                Specific(ArmorPlateItemSystem.CheapPlateKey, 2));
            AddRepairRecipe(recipes, LV119ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 3),
                Specific(ArmorPlateItemSystem.CheapPlateKey, 2));
            AddRepairRecipe(recipes, SlickItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 3),
                Specific(ArmorPlateItemSystem.CheapPlateKey, 2));
            AddRepairRecipe(recipes, HGridItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 3),
                Specific(ArmorPlateItemSystem.CheapPlateKey, 2));

            // 6B43: 5高级
            AddRepairRecipe(recipes, SixB43ItemSystem.ItemKey, 7,
                Specific(ArmorPlateItemSystem.AdvancedPlateKey, 5));

            Plugin.Log.LogInfo("[RecipePatch] Added 19 armor repair recipes.");

            _recipesAdded = true; // 全部自定义配方追加完成；重复进入 SetUpRecipes 不再追加

            // 注入自定义弹药名称到 Language.main 字典
            LocalePatch.InjectCustomEntries();
            InjectLiquidTranslations();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[RecipePatch] Failed to add recipes: {ex}");
        }
    }

    // === 合成配方翻译注入 ===

    private static bool _recipeI18nInjected = false;

    public static void InjectLiquidTranslations()
    {
        try
        {
            var lang = Locale.currentLang;
            if (lang == null || lang.other == null || lang.main == null) return;

            // 已注入过则直接返回（本方法由 Plugin.Update 每帧调用，必须一次性完成）
            if (_recipeI18nInjected) return;
            _recipeI18nInjected = true;

            // 糖水液体名称/描述
            var swName = WeaponLocalization.Tr("sugarwater.name");
            var swDesc = WeaponLocalization.Tr("sugarwater.desc");
            if (swName == "sugarwater.name") swName = "Sugar Water";
            if (swDesc == "sugarwater.desc") swDesc = "Sweet sugar water, soothing and energizing.";
            lang.other["sugarwater"] = swName;
            lang.other["sugarwaterdsc"] = swDesc;

            // 物品：Locale.GetItem(id) -> Language.main["id"]（名称，无后缀）
            //        Locale.GetItem(id + "dsc") -> Language.main["iddsc"]（描述）
            InjectItem(lang, "cookednoodles");
            InjectItem(lang, "noodles");
            InjectItem(lang, "sugar");
            InjectItem(lang, "tkfastmt");

            // 游戏设置翻译：Locale.GetOther("gameset" + name) -> Language.other
            lang.other["gamesetnvgkey"] = WeaponLocalization.Tr("gamesetnvgkey") == "gamesetnvgkey" ? "Night Vision Toggle" : WeaponLocalization.Tr("gamesetnvgkey");
            lang.other["gamesetnvgkeydsc"] = WeaponLocalization.Tr("gamesetnvgkeydsc") == "gamesetnvgkeydsc" ? "Key to toggle night vision on/off" : WeaponLocalization.Tr("gamesetnvgkeydsc");

            Plugin.Log.LogInfo("[RecipePatch] Recipe translations injected.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[RecipePatch] Recipe translation injection failed: {ex}");
        }
    }

    private static void InjectItem(Language lang, string itemId)
    {
        var name = WeaponLocalization.Tr(itemId + ".name");
        var desc = WeaponLocalization.Tr(itemId + ".desc");
        if (name != itemId + ".name") lang.main[itemId] = name;
        if (desc != itemId + ".desc") lang.main[itemId + "dsc"] = desc;
    }

    // === 材料定义辅助方法 ===

    /// <summary>精确匹配指定物品ID，合成后消耗。数量>1时生成多个条目。</summary>
    private static RecipeItem[] Specific(string itemId, int count)
    {
        var items = new RecipeItem[count];
        for (int i = 0; i < count; i++)
        {
            items[i] = new RecipeItem(0f)
            {
                specific = true,
                specificId = itemId,
                minimumCondition = 0f,
                destroyItem = true,
            };
        }
        return items;
    }

    /// <summary>液体材料：精确匹配液体ID，minimumCondition=需要量(ml)，合成后消耗。</summary>
    private static RecipeItem[] Liquid(string liquidId, float amount)
    {
        return new[]
        {
            new RecipeItem(0f)
            {
                specific = true,
                specificId = liquidId,
                isLiquid = true,
                minimumCondition = amount,
                destroyItem = true,
            },
        };
    }

    /// <summary>性质匹配：任何带有指定 CraftingQuality 性质的物品都可以，合成后不消耗（工具类）。</summary>
    private static RecipeItem[] ByQuality(string qualityId)
    {
        return new[]
        {
            new RecipeItem(0f)
            {
                specific = false,
                quality = new CraftingQuality(qualityId, 1f),
                minimumCondition = 0f,
                destroyItem = false,
            },
        };
    }

    // === 配方添加 ===

    /// <summary>
    /// 添加弹药合成配方。
    /// materials 参数是 RecipeItem[] 数组（每个数组可含多个条目），会被展平为一个 List。
    /// </summary>
    private static void AddRecipe(List<Recipe> recipes, string ammoId, int resultAmount,
        Recipes.RecipeCategory category, params RecipeItem[][] materials)
        => AddRecipe(recipes, ammoId, resultAmount, category, 9, materials);

    private static void AddRecipe(List<Recipe> recipes, string ammoId, int resultAmount,
        Recipes.RecipeCategory category, int intReq, params RecipeItem[][] materials)
    {
        var allItems = new List<RecipeItem>();
        foreach (var group in materials)
        {
            allItems.AddRange(group);
        }

        var recipe = new Recipe
        {
            INT = intReq,
            result = new RecipeResult
            {
                id = ammoId,
                amount = resultAmount,
                resultCondition = 1f,
            },
            items = allItems,
            category = category,
        };

        // SetUpRecipes 后处理循环会为每个 Recipe 设置 index = 列表位置，
        // Postfix 在循环之后运行，需手动设置 index
        recipe.index = recipes.Count;
        recipes.Add(recipe);
        RegisterOfficial(recipe, ammoId);
        Plugin.Log.LogInfo($"[RecipePatch] Added recipe: -> {resultAmount}x {ammoId} (index={recipe.index}, items={allItems.Count})");
    }

    /// <summary>
    /// 添加护甲合成配方。
    /// category = Utilities(3), INT 由参数指定。
    /// </summary>
    private static void AddArmorRecipe(List<Recipe> recipes, string armorId, int intReq, params RecipeItem[][] materials)
    {
        var allItems = new List<RecipeItem>();
        foreach (var group in materials)
        {
            allItems.AddRange(group);
        }

        var recipe = new Recipe
        {
            INT = intReq,
            result = new RecipeResult
            {
                id = armorId,
                amount = 1,
                resultCondition = 1f,
            },
            items = allItems,
            category = Recipes.RecipeCategory.Materials,
        };

        recipe.index = recipes.Count;
        recipes.Add(recipe);
        RegisterOfficial(recipe, armorId);
        Plugin.Log.LogInfo($"[RecipePatch] Added armor recipe: -> 1x {armorId} (index={recipe.index}, INT={intReq}, items={allItems.Count})");
    }

    /// <summary>
    /// 添加护甲修复配方。
    /// isRepair=true 使材料匹配时不忽略产物自身ID（允许用损坏的护甲作为材料）。
    /// 材料列表自动追加1个产物自身（任意耐久），合成后消耗。
    /// category = Utilities(3), resultCondition = 1f（修复到满耐久）。
    /// </summary>
    private static void AddRepairRecipe(List<Recipe> recipes, string armorId, int intReq, params RecipeItem[][] materials)
    {
        var allItems = new List<RecipeItem>();
        // 被修复的护甲本身（任意耐久，合成后消耗）
        allItems.Add(new RecipeItem(0f)
        {
            specific = true,
            specificId = armorId,
            minimumCondition = 0f,
            destroyItem = true,
            ignoredId = "", // 修复配方不忽略产物自身
        });
        foreach (var group in materials)
        {
            allItems.AddRange(group);
        }

        var recipe = new Recipe
        {
            INT = intReq,
            result = new RecipeResult
            {
                id = armorId,
                amount = 1,
                resultCondition = 1f,
            },
            items = allItems,
            category = Recipes.RecipeCategory.Materials,
            isRepair = true,
        };

        recipe.index = recipes.Count;
        recipes.Add(recipe);
        RegisterOfficial(recipe, armorId);
        Plugin.Log.LogInfo($"[RecipePatch] Added repair recipe: -> 1x {armorId} (index={recipe.index}, INT={intReq}, items={allItems.Count})");
    }

    /// <summary>
    /// P1 配方链路：把配方增量注册到 CUCoreLib 官方 RecipeRegistry，让官方接管
    /// owner 归属、ContentReload 清理/替换与联机配方索引同步。
    ///
    /// 原 recipes.Add 保留为兜底 —— 已核对 InjectSingleRecipe（RecipeRegistry.cs:100-129）
    /// 会按 BuildRecipeKey 对 Recipes.recipes 里已存在的配方去重，不会重复注入；
    /// Register 本身无 ContentReloadSession.AssertNotActive（:34-66），
    /// NormalizeRecipeIngredients（:226-245）只做无害规范化。
    /// 逐项 try/catch：单次失败不影响其余约 50 条配方。
    /// 实机安全网：Plugin.Settings.EnableOfficialRecipes 关闭后回到纯 Postfix 路径。
    /// </summary>
    private static void RegisterOfficial(Recipe recipe, string resultId)
    {
        if (Plugin.Settings != null && !Plugin.Settings.EnableOfficialRecipes.Value) return;
        try { RecipeRegistry.Register(recipe); }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning(
                $"[RecipePatch] RecipeRegistry.Register for '{resultId}' failed: {ex.Message}");
        }
    }
}
