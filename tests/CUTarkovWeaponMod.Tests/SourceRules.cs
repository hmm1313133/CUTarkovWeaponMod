using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// 源码静态规则断言：把医疗 mod v0.5.0 重构 / 实机日志与武器 mod v2.1.0 已修项固化成回归用例。
/// 每条规则都对应一次真实故障，逐条对照见 tests/README.md。
/// 「全库禁止」类断言统一用 SourceIndex.CodeOnly 去掉 // 行注释，避免历史说明文字误伤
/// （例如 WeaponTemplateFactory.cs 里解释「没有 &lt;Stats&gt;k__BackingField」的注释）。
/// 对 csproj 则先用 StripXmlComments 去掉 &lt;!-- ... --&gt; 说明性注释。
/// </summary>
internal static class SourceRules
{
    // 「真正空的」catch：catch 与 { 之间允许空白 / /* */ 注释 / 可选异常筛选；
    // { } 内只允许空白或 /* */ 注释（含注释也算空，因为没有任何处理语句）。
    // CodeOnly 已去掉 // 行注释，故这里只需额外容忍 /* */ 块注释，避免漏判注释型空 catch，
    // 也避免把「{} 里有真实语句」的 catch 误报成空。
    private const string EmptyCatchPattern =
        @"\bcatch\b(?:\s*\([^)]*\))?\s*(?:(?:/\*[\s\S]*?\*/)\s*)*\{\s*(?:(?:/\*[\s\S]*?\*/)\s*)*\}";

    public static void Register(TestRunner runner, SourceIndex src)
    {
        // ============================================================ 基础 / 仓库定位
        runner.Add("source tree: 生产源码可定位且数量合理（>= 100）", () =>
            Check.True(src.Count >= 100,
                $"only {src.Count} .cs files; repo root or exclusion rules may be wrong " +
                "(v3 W2 has migrated 119 items into Core/Defs, so the count drops by design)"));


        // ============================================================ Plugin.cs 启动链路
        // 医疗 v0.4.5：HarmonyX 2.9 的 PatchAll() 无逐类 try/catch，一个补丁类抛异常会中断
        // 后续全部安装（36 个补丁失效）。v0.5.0 起改为 PatchAllIsolated + Run(stage, action)。
        runner.Add("plugin: 禁止裸 harmony.PatchAll()，必须 PatchAllIsolated + Run( 阶段化", () =>
        {
            var s = SourceIndex.CodeOnly(src.Read("Plugin.cs"));
            Check.DoesNotMatch(s, @"\.PatchAll\s*\(\s*\)",
                "a naked PatchAll() aborts all later patches on HarmonyX 2.9 (medical v0.4.5: 36 patches lost)");
            Check.Contains(s, "PatchAllIsolated", "per-class patch isolation must stay");
            Check.Matches(s, @"\bRun\s*\(", "Run(stage, action) phased startup must stay");
        });

        // ============================================================ 确定性断供（医疗 v0.5.0 P0/P1）
        // 新版 v1.0.2 的 Item.Stats 是计算属性，不再有 <Stats>k__BackingField；
        // 旧反射残留必然 NPE / 静默失效（CHANGELOG_v0.5.0「确定性新版断供」）。
        runner.Add("全库禁止: <Stats>k__BackingField 反射残留", () =>
        {
            foreach (var kv in src.All)
                Check.DoesNotContain(SourceIndex.CodeOnly(kv.Value), "<Stats>k__BackingField", kv.Key);
        });

        // Together-CasualtiesMP 5.5.5 下 KrokoshaCasualtiesMP.* 是不存在的死类型；
        // v0.5.0 已删除依赖它的整条 MP 兼容链。
        runner.Add("全库禁止: 已删除的 KrokoshaCasualtiesMP 死类型", () =>
        {
            foreach (var kv in src.All)
                Check.DoesNotContain(SourceIndex.CodeOnly(kv.Value), "KrokoshaCasualtiesMP", kv.Key);
        });

        // 医疗 v0.5.0 修订记录 C：OrganBurdenRules / ProstheticGuard 两处空 catch 补 LogDebug，
        // 全库不再有空 catch。空 catch 会吞掉异常让整条链路静默半失效。
        runner.Add("全库禁止: 吞掉异常的空 catch {}（含仅注释的）", () =>
        {
            var offenders = new List<string>();
            foreach (var kv in src.All)
                if (Regex.IsMatch(SourceIndex.CodeOnly(kv.Value), EmptyCatchPattern, RegexOptions.Singleline))
                    offenders.Add(kv.Key);
            Check.True(offenders.Count == 0,
                $"{offenders.Count} file(s) still swallow exceptions: {string.Join(", ", offenders)}; " +
                "add at least a LogDebug or rethrow (medical v0.5.0 AUDIT 修订记录 C)");
        });

        // ============================================================ Keycard SetTags
        // 医疗双端日志：[HasTag] actualTags is null 刷屏 ×646，根因是 WeaponMod 的 keycard
        // 注册 ItemInfo 时漏调 SetTags()（v1.0.2 的 SetTags 才是 tags.Split(',')）。
        runner.Add("keycard: 三张钥匙卡已迁移到 Core/Defs，注册器必须调 SetTags()", () =>
        {
            foreach (var f in new[]
                     {
                         "Framework/BlueAreaKeycardItemSystem.cs",
                         "Framework/WeaponRoomKeycardItemSystem.cs",
                         "Framework/RedAreaKeycardItemSystem.cs",
                     })
                Check.False(src.HasProjectFile(f), f + " migrated to Core/Defs and must be deleted");
            Check.Contains(src.ReadProjectFile("Core/WeaponDefinitionRegistrar.cs"), "info.SetTags()",
                "SetTags() is mandatory: v1.0.2 HasTag reads actualTags (medical log x646)");
            Check.False(src.HasProjectFile("Framework/LeathermanItemSystem.cs"), "leatherman migrated in W2 batch 4");
        });

        // ============================================================ Core 自包含
        // P2 起 Core 收敛为自带实现：不得再 using 医疗程序集、不得直接引用 Plugin.Log，
        // 统一走 Core/WeaponLog（主代理 Plugin.cs 未定稿时的空安全日志入口）。
        runner.Add("core: Core/*.cs 不得引用 CUTarkovMedicalMod / Plugin.Log（必须用 WeaponLog）", () =>
        {
            foreach (var kv in src.All.Where(k => k.Key.StartsWith("Core/", StringComparison.OrdinalIgnoreCase)))
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                Check.DoesNotContain(code, "using CUTarkovMedicalMod", kv.Key);
                Check.DoesNotContain(code, "CUTarkovMedicalMod.", kv.Key);
                Check.DoesNotContain(code, "Plugin.Log", kv.Key);
            }
            Check.True(src.All.Any(k => k.Key.StartsWith("Core/", StringComparison.OrdinalIgnoreCase) &&
                                       k.Value.Contains("WeaponLog.", StringComparison.Ordinal)),
                "Core must actually log through WeaponLog");
        });

        // ============================================================ 联机协议 / 常量
        // v3 W0：Core/WeaponSync.cs（SyncEnvelope v3）从未被调用，已删除；实际同步走 Framework/WeaponMpSync。
        runner.Add("sync: 无调用方的 WeaponSync 通道已删除，不再有第二套传输层", () =>
        {
            Check.False(src.HasProjectFile("Core/WeaponSync.cs"), "dead SyncEnvelope channel removed");
            foreach (var kv in src.All)
                Check.DoesNotContain(SourceIndex.CodeOnly(kv.Value), "WeaponSync.", kv.Key);
        });

        runner.Add("ids: WeaponIds 全局前缀必须是 cutarkovweapon", () =>
            Check.Matches(src.Read("Core/WeaponIds.cs"), @"Prefix\s*=\s*""cutarkovweapon"""));

        // ============================================================ 版本号一致性
        // v0.5.0：Plugin.ModVersion 与 .csproj <Version> 必须一致（当时均为 0.5.0）。
        runner.Add("version: Plugin.ModVersion 与 csproj <Version> 一致（当前 3.0.0）", () =>
        {
            var plugin = src.Read("Plugin.cs");
            var mv = Regex.Match(plugin, @"\bModVersion\s*=\s*""([^""]+)""");
            Check.True(mv.Success, "Plugin.cs ModVersion constant not found");
            var csproj = SourceIndex.StripXmlComments(src.ReadProjectFile("CUTarkovWeaponMod.csproj"));
            var cv = Regex.Match(csproj, @"<Version>\s*([^<]+?)\s*</Version>");
            Check.True(cv.Success, "CUTarkovWeaponMod.csproj <Version> not found");
            Check.Equal(mv.Groups[1].Value.Trim(), cv.Groups[1].Value.Trim(),
                "ModVersion vs csproj <Version> must not drift");
            Check.Equal("3.0.0", mv.Groups[1].Value.Trim(), "current release is 3.0.0");
        });

        // ============================================================ 项目引用形态
        // CUCoreLib 1.1 编译期直接引用真实 DLL；不得再挂已删除的 CUCoreLibRef 桩项目 /
        // TKF_medical 旧程序集。说明性 XML 注释里提到「不再依赖 CUCoreLibRef」不算残留。
        runner.Add("csproj: 无 TKF_medical / CUCoreLibRef 残留，必须含 <Reference Include=\"CUCoreLib\">", () =>
        {
            var csproj = SourceIndex.StripXmlComments(src.ReadProjectFile("CUTarkovWeaponMod.csproj"));
            Check.DoesNotContain(csproj, "TKF_medical", "stale medical assembly reference");
            Check.DoesNotContain(csproj, "CUCoreLibRef", "stale CUCoreLibRef stub project");
            Check.Contains(csproj, "<Reference Include=\"CUCoreLib\">",
                "must reference the real CUCoreLib.dll like medical v0.5.0");
        });

        // ============================================================ 存档重配置
        // 依赖收敛后读档直接调自带 WeaponItemRegistration.ConfigureWeaponItem（自带
        // WeaponGrantRequest），不再反射医疗 mod 的 ConfigureCustomItem —— 后者会因
        // 参数类型不匹配在运行时抛 ArgumentException 被 catch 吞掉，导致枪械不重配。
        runner.Add("save: 读档必须直接调自带 ConfigureWeaponItem，禁用医疗反射", () =>
        {
            var s = src.Read("Integration/WeaponItemSaveProvider.cs");
            Check.Contains(s, "WeaponItemRegistration.ConfigureWeaponItem(",
                "restore must reconfigure the gun through the self-owned configurer");
            Check.Contains(s, "new WeaponGrantRequest(item.id",
                "restore must pass a self-owned grant request");
            Check.DoesNotContain(s, "typeof(ConsoleSpawnPatch)",
                "medical reflection path would throw on type mismatch and silently skip reconfiguration");
        });

        // ============================================================ 三个地堡幂等
        // StructureRegistry.RegisterFromJson 首行有 ContentReloadSession.AssertNotActive，
        // Plugin.cs 与 WeaponCUCoreLibMode 各调一次 Register()，重复调用会重复注册；
        // 必须有 _registered 守卫（医疗 v0.5.0 注册隔离）。
        runner.Add("bunker: 三个地堡 Register() 必须含 _registered 幂等守卫", () =>
        {
            foreach (var f in new[]
                     {
                         "Framework/WeaponCacheBunker.cs",
                         "Framework/BlueAreaBunker.cs",
                         "Framework/RedAreaBunker.cs",
                     })
            {
                var s = src.Read(f);
                Check.Contains(s, "_registered", f);
                Check.Matches(s, @"if\s*\(\s*_registered\s*\)\s*return\s*;", f);
            }
        });

        // ============================================================ 集成初始化分段隔离
        // CUCoreLib 1.1 的 SaveRegistry.RegisterItemProvider / MultiplayerApi 首行都有
        // ContentReloadSession.AssertNotActive；任一抛异常会跳过后面全部注册。
        // 每个调用各自 try/catch（对应医疗 Core/MedicalDiagnostics 分段隔离）。
        runner.Add("integration: WeaponCUCoreLibMode.Initialize() 分段 try/catch（>= 3 个 catch）", () =>
        {
            var s = src.Read("Integration/WeaponCUCoreLibMode.cs");
            var init = SourceIndex.Slice(s, "public void Initialize(", "public void OnItemsSetup(");
            int catches = Regex.Matches(init, @"\bcatch\s*\(").Count;
            Check.True(catches >= 3,
                $"Initialize() needs segmented try/catch (>=3 catch blocks), found {catches}");
        });

        // ============================================================ 物品放大 / 图标 PPU
        // 医疗 v0.5.0 日志驱动修复：把旧 worldSizeMultiplier 写进 CustomItemInfo.SpriteScale
        // 会让物品/背包图标/碰撞体一起放大 2.5~3.25 倍。武器侧一律禁止 SpriteScale 赋值。
        runner.Add("全库禁止: SpriteScale = 赋值（医疗 v0.5.0 物品放大事故）", () =>
        {
            foreach (var kv in src.All)
                Check.DoesNotMatch(SourceIndex.CodeOnly(kv.Value), @"SpriteScale\s*=", kv.Key);
        });

        // 医疗 v0.5.0 修订记录 B：图标像素尺寸不统一导致部分物品特别大；
        // 修复是 Core/MedicalAssets.cs 读 PNG IHDR 反算 PPU。武器侧对应 WeaponAssets.cs。
        runner.Add("icons: Core/WeaponAssets.cs 必须调 WeaponIconSizing.ResolvePpu", () =>
            Check.Contains(src.Read("Core/WeaponAssets.cs"), "WeaponIconSizing.ResolvePpu"));

        // 纯逻辑 Link 编译的前提：这两个文件只能 using System，不能碰引擎程序集。
        runner.Add("pure: 两个 Link 纯逻辑文件不依赖 Unity / CUCoreLib / BepInEx", () =>
        {
            foreach (var f in new[] { "Core/WeaponIconSizing.cs", "Core/WeaponLootMath.cs" })
            {
                var s = src.Read(f);
                Check.DoesNotContain(s, "using UnityEngine", f);
                Check.DoesNotContain(s, "using CUCoreLib", f);
                Check.DoesNotContain(s, "using BepInEx", f);
            }
        });

        // ============================================================ 可选：物品总表去重
        // 另一子代理正在生成 Core/WeaponItemSpec.cs（脚本生成的大数据表）。
        // 该文件暂时不存在时直接跳过，绝不因缺文件让测试失败；存在时识别 ItemKey 定义并检查重复。
        runner.Add("spec(条件式): WeaponItemSpec.cs 若已生成则 WeaponItems id 无重复", () =>
        {
            if (!src.HasProjectFile("Core/WeaponItemSpec.cs")) return; // 尚未生成 → 跳过
            var code = SourceIndex.CodeOnly(src.ReadProjectFile("Core/WeaponItemSpec.cs"));
            var ids = Regex.Matches(code, @"\bItemKey\s*=\s*""([^""]+)""")
                           .Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (ids.Count < 2) return; // 格式不同 / 识别不到时跳过，避免误报
            var dup = ids.GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Check.True(dup.Count == 0, "duplicate item id in WeaponItems.All: " + string.Join(", ", dup));
        });

        // ============================================================ 注册链路回归锁（实机修复后）
        // 2026-11-29 实机日志确认：Awake 提前注册的最小 CustomItemInfo 会被 CUCoreLib 的
        // ItemRegistryPatches.InjectItems 写进 Item.GlobalItems，抢在 219 个 EnsureRegistered
        // 之前，使其 ContainsKey 守卫全部空转 —— 枪械变普通物品、不能装弹匣、按钮消失。
        // Awake 注册仍保留（图标查询 + CustomItemInfo 语义），但 SetupItems Postfix 必须
        // 历史要求是先清掉空壳、重建 ItemInfo，再由 OnItemsSetup 用真实数值重新注册。
        // W3 最终状态改为 Awake 一次注册完整 CustomItemInfo，禁止删除重建和任何手写 GlobalItems 赋值。
        runner.Add("registrar: W3 后 219 项全部 Awake 一次注册，旧注册链已删除", () =>
        {
            var plugin = SourceIndex.CodeOnly(src.Read("Plugin.cs"));
            Check.Contains(plugin, "WeaponDefinitionRegistrar.RegisterAll()",
                "all 219 items register full CustomItemInfo in Awake");
            Check.DoesNotContain(plugin, "WeaponRegistrar.RegisterAll()",
                "minimal-id pre-registration must stay removed after the final batch");
            var postfix = SourceIndex.CodeOnly(src.Read("Framework/WeaponItemRegistration.cs"));
            Check.DoesNotContain(postfix, "Item.GlobalItems.Remove(",
                "complete Awake registrations must not be purged or rebuilt");
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                Check.DoesNotMatch(code, @"Item\.GlobalItems\s*\[[^\]]+\]\s*=",
                    kv.Key + ": W3 forbids hand-written global item registration, including dead M4 ItemSystem files");
                Check.DoesNotMatch(code, @"Item\.GlobalItems\.(Remove|Clear|Add)\s*\(",
                    kv.Key + ": W3 forbids deleting, clearing or rebuilding registered item definitions");
            }
            foreach (var f in new[]
                     {
                         "Framework/M4GripItemSystem.cs",
                         "Framework/M4MuzzleItemSystem.cs",
                         "Framework/M4StockItemSystem.cs",
                     })
                Check.False(src.HasProjectFile(f), f + ": all 16 M4 multi-class items migrated to AttachmentDefs");
            var s = SourceIndex.CodeOnly(src.Read("Integration/WeaponCUCoreLibMode.cs"));
            Check.DoesNotContain(s, "WeaponItemDefs.IsMigrated(itemId)",
                "no per-batch reflection-copy path remains after W3");
            Check.Contains(s, "AmmoTemplateFields.Apply()", "clone-only ammo fields remain template-derived");
            Check.Contains(s, "GunTemplateFields.Apply()", "gun useAction remains template-derived");
            Check.Contains(s, "CustomInstantiate.GetOrCreateTemplate(id)",
                "one template per item is prepared after the global item table exists");
            Check.DoesNotContain(s, "alreadyRegistered.Contains",
                "differential-skip guard would lose real gameplay values");
            Check.DoesNotContain(s, "GetRegisteredItemIds",
                "differential replay snapshot must not gate the Postfix registration path");
        });

        // ============================================================ P1 本地化链路收敛
        // 依赖收敛后 WeaponLocalization 用自带 DefaultTranslate（读插件目录 Lang/{lang}.json），
        // 不再注入医疗 I18n.Tr；全库禁止任何 I18n. 引用，官方 LocaleRegistry 仍负责覆盖文案。
        runner.Add("localization: 自带 Lang 读取 + 官方 LocaleRegistry，全库禁止医疗 I18n 引用", () =>
        {
            var offenders = new List<string>();
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                if (Regex.IsMatch(code, @"(?<![\w.])I18n\.")) offenders.Add(kv.Key);
            }
            Check.True(offenders.Count == 0,
                $"{offenders.Count} file(s) still reference medical I18n: " + string.Join(", ", offenders));
            var loc = src.Read("Core/WeaponLocalization.cs");
            Check.Contains(loc, "DefaultTranslate", "self-owned Lang fallback must exist");
            Check.Contains(loc, "CurrentLanguage", "self-owned language detection must exist");
            Check.Contains(loc, "CaptureInfo", "self-owned info capture must replace medical ItemI18nRegistry");
            Check.Contains(loc, "LocaleRegistry.Register", "official LocaleRegistry path must stay wired");
            Check.Contains(src.Read("Core/WeaponDefinitionRegistrar.cs"), "WeaponLocalization.RegisterSafe",
                "Awake definition registration must publish translated names to LocaleRegistry");
        });

        // ============================================================ 键位 id 单一事实来源 + Config 逐项隔离
        // ModOptionsRegistry.Register 首行是 ContentReloadSession.AssertNotActive
        // （反编译 ModOptionsRegistry.cs:27-29），单个失败不应让整个 Config 构造失败。
        runner.Add("config: 5 个键位 id 收敛到 WeaponIds 且 ModOptionsRegistry 逐项隔离", () =>
        {
            var ids = src.Read("Core/WeaponIds.cs");
            foreach (var k in new[] { "NvgKey", "GunsmithKey", "TacticalDeviceKey", "CheckAmmoKey", "ScopeZoomKey" })
                Check.Contains(ids, "const string " + k, "WeaponIds must own keybind id " + k);
            foreach (var f in new[]
                     {
                         "Framework/NvgKeybindPatch.cs", "Framework/GunsmithKeybindPatch.cs",
                         "Framework/TacticalDeviceKeybindPatch.cs", "Framework/GunHotkeysKeybindPatch.cs",
                         "Framework/ScopeZoomKeybindPatch.cs",
                     })
                Check.Contains(src.Read(f), "WeaponIds.", f + " must read keybind id from WeaponIds");
            var cfg = SourceIndex.CodeOnly(src.Read("Core/WeaponConfig.cs"));
            Check.Contains(cfg, "TryRegister(", "ModOptionsRegistry.Register must be isolated per option");
            Check.Matches(cfg, @"catch\s*\(\s*Exception", "each option registration must be try/catch isolated");
        });

        // ============================================================ P1 配方链路接入官方 RecipeRegistry
        // 保留旧 recipes.Add 兜底 + 逐项隔离 + 实机可回退开关。
        runner.Add("recipes: 官方 RecipeRegistry 接入 + 保留 recipes.Add 数据源（禁用回退开关）", () =>
        {
            var s = SourceIndex.CodeOnly(src.Read("Framework/RecipePatch.cs"));
            Check.Contains(s, "RecipeRegistry.Register(", "official RecipeRegistry path must be wired");
            Check.Contains(s, "recipes.Add(", "recipe data source must stay present");
            Check.Contains(s, "RegisterOfficial(", "each recipe must go through the isolated helper");
            Check.DoesNotContain(s, "EnableOfficialRecipes", "legacy fallback switch must stay removed");
            Check.DoesNotContain(src.Read("Core/WeaponConfig.cs"), "EnableOfficialRecipes",
                "Config must not reintroduce the legacy fallback switch");
        });

        // ============================================================ 依赖收敛 + 旧路径移除
        // 用户要求「不用保留旧路径」：KrokMpHelper 调用直接换成自带 Core/WeaponExecution，
        // 两个「关掉官方注册、退回旧 Postfix」的开关也一并删除，不再双轨。
        runner.Add("deps: 权威判定收敛到 Core/WeaponExecution，禁用医疗门面与回退开关", () =>
        {
            foreach (var kv in src.All)
            {
                if (!kv.Key.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) continue;
                var code = SourceIndex.CodeOnly(kv.Value);
                Check.DoesNotContain(code, "KrokMpHelper.", kv.Key + " must use WeaponExecution instead");
                Check.DoesNotContain(code, "EnableOfficialRegistration", kv.Key + " must not keep the legacy switch");
                Check.DoesNotContain(code, "EnableOfficialRecipes", kv.Key + " must not keep the legacy switch");
            }
            var exec = src.Read("Core/WeaponExecution.cs");
            Check.Contains(exec, "ShouldSpawnLoot", "WeaponExecution must own the loot authority rule");
            Check.Contains(exec, "IsServer", "WeaponExecution must expose the official server flag");
        });

        // ============================================================ 实机自检指令
        // 静态验证覆盖不到的运行时事实，靠游戏内输入 weapondiag 触发只读自检并落盘。
        runner.Add("diag: 游戏内 weapondiag 指令注册 / 9 组只读自检 / 落盘报告", () =>
        {
            var s = src.Read("Framework/WeaponDiagCommand.cs");
            Check.Contains(s, "ConsoleCommandRegistry.Register(", "diag command must be registered via official registry");
            Check.Contains(s, "File.WriteAllText(", "diag must persist a report file");
            Check.Contains(s, "catch (Exception ex)", "each group must be try/catch isolated");
            foreach (var g in new[]
                     {
                         "items", "icons", "recipes", "keybinds", "localize",
                         "multiplayer", "save", "bunkers", "startup",
                     })
                Check.Contains(s, "case \"" + g + "\"", "diag must cover group " + g);
            Check.Contains(src.Read("Integration/WeaponCUCoreLibMode.cs"), "WeaponDiagCommand.Register()",
                "diag command must be wired into Initialize()");

            // 自检必须只读：不得改变游戏状态。
            var code = SourceIndex.CodeOnly(s);
            Check.DoesNotContain(code, "Settings.settings.Add", "diag must not mutate Settings");
            Check.DoesNotContain(code, "recipes.Add(", "diag must not add recipes");
            Check.DoesNotContain(code, "RegisterAll()", "diag must not re-run item registration");
        });

        // ============================================================ 交互触发指令（有副作用）
        runner.Add("test: 游戏内 weapontest 交互触发 / 9 组 / 弹药预装 / 枪械状态只读 / 上限 / 落盘", () =>
        {
            var s = src.Read("Framework/WeaponTestCommand.cs");
            Check.Contains(s, "ConsoleCommandRegistry.Register(", "test command must be registered via official registry");
            Check.Contains(s, "File.WriteAllText(", "test must persist a report file");
            Check.Contains(s, "catch (Exception ex)", "each case must be try/catch isolated");
            Check.Contains(s, "MaxBatchSpawn = 20", "batch spawn must be bounded");
            Check.Contains(s, "WARNING", "side effects must be declared in log/help");
            foreach (var c in new[]
                     {
                         "spawn", "spawnall", "sync", "attach", "ammo", "gun",
                         "save", "keybinds", "bunkers",
                     })
                Check.Contains(s, "case \"" + c + "\"", "weapontest must cover case " + c);
            Check.Contains(s, "ammo.rounds = ammo.maxRounds",
                "ammo case must preload the console-spawned empty magazine so load/fire can be verified");
            Check.Contains(s, "FindObjectsOfType<GunScript>",
                "gun case must inspect real GunScript state (hasMag / roundsInMag / sprites)");
            Check.DoesNotContain(s, "gs.hasMag =", "gun state dump must stay read-only");
            Check.Contains(src.Read("Integration/WeaponCUCoreLibMode.cs"), "WeaponTestCommand.Register()",
                "test command must be wired into Initialize()");
            foreach (var api in new[]
                     {
                         "WeaponPrefabs.TrySpawnNearPlayer", "ReportBunkerBox", "CanSync(",
                         "ReportAttachInstall", "Capture(", "Restore(", "Tick()",
                     })
                Check.Contains(s, api, "weapontest must actually trigger " + api);
        });

        // ============================================================ 2026-11-29 日志遗留四项修复
        runner.Add("cleanup: 图标全覆盖 / 官方 AssetLoader 兜底 / 键位幂等 / 本地化别名 key", () =>
        {
            // WeaponItemSpec.cs 是被索引排除的大数据表，必须走 ReadProjectFile。
            var spec = src.ReadProjectFile("Core/WeaponItemSpec.cs");
            Check.DoesNotContain(spec, "IconFile = \"\"", "all 219 specs must reference an icon file");
            Check.Contains(spec, "equipment/advancedplate.png", "advancedplate icon must be wired");
            Check.Contains(spec, "equipment/cheapplate.png", "cheapplate icon must be wired");
            var registrar = SourceIndex.CodeOnly(src.Read("Core/WeaponDefinitionRegistrar.cs"));
            Check.Contains(registrar, "WeaponAssets.GetIcon(entry.IconFile)",
                "every migrated item must still go through the official AssetLoader fallback");
            var helper = src.Read("Framework/ModOptionKeybindHelper.cs");
            Check.Contains(helper, "_officialRegistered",
                "ModOptionsRegistry.Register must be idempotent across Settings-not-ready retries");
            var locKeys = SourceIndex.CodeOnly(src.Read("Core/LocalizationKeys.cs"));
            Check.Contains(locKeys, "\"foregrip_\"", "alias prefixes must live in one shared place");
            Check.Contains(locKeys, "\"handguard_\"", "alias prefixes must live in one shared place");
            var registrarForLoc = SourceIndex.CodeOnly(src.Read("Core/WeaponDefinitionRegistrar.cs"));
            Check.Contains(registrarForLoc, "WeaponLocalization.TryTrItem(id, \".name\")",
                "registration must resolve alias keys, or foregrip_*/handguard_* items show raw keys");
            var diag = src.Read("Framework/WeaponDiagCommand.cs");
            Check.Contains(diag, "LocalizationKeys.Candidates",
                "weapondiag must use the same alias order as registration");
        });

        // ============================================================ 依赖收敛边界
        // 医疗 mod 保持不动，全库只允许 7 个生成链边界文件继续引用 CUTarkovMedicalMod.Framework；
        // 219 个 ItemSystem 的发放请求已换成自带 Core/WeaponGrantRequest。
        runner.Add("deps: 医疗命名空间只允许出现在 7 个 ConsoleSpawnPatch 生成链边界文件", () =>
        {
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Framework/CustomSpawnPatch.cs",
                "Framework/GuardLoadout.cs",
                "Framework/RecipeSpawnPatch.cs",
                "Framework/WeaponItemRegistration.cs",
                "Framework/WeaponTemplateFactory.cs",
                "Framework/WeaponTestCommand.cs",
                "Integration/WeaponCUCoreLibMode.cs",
            };
            var offenders = new List<string>();
            foreach (var kv in src.All)
            {
                if (Regex.IsMatch(kv.Value, @"(?m)^using CUTarkovMedicalMod") && !allowed.Contains(kv.Key))
                    offenders.Add(kv.Key);
            }
            Check.True(offenders.Count == 0,
                "medical namespace leaked outside spawn-chain boundary: " + string.Join(", ", offenders));
            Check.Contains(src.ReadProjectFile("Core/WeaponGrantRequest.cs"), "class WeaponGrantRequest",
                "self-owned grant request type must exist");
            var medicalRequestUsers = new List<string>();
            foreach (var kv in src.All)
            {
                if (SourceIndex.CodeOnly(kv.Value).Contains("MedicalGrantRequest"))
                    medicalRequestUsers.Add(kv.Key);
            }
            Check.True(medicalRequestUsers.Count == 0,
                "medical grant request leaked back into production code: " + string.Join(", ", medicalRequestUsers));
        });

        runner.Add("deps: v3 W1 不再引用医疗 mod（无 ProjectReference、无硬依赖、无医疗命名空间）", () =>
        {
            var csproj = SourceIndex.StripXmlComments(src.ReadProjectFile("CUTarkovWeaponMod.csproj"));
            Check.DoesNotContain(csproj, "CUTarkovMedicalMod.csproj", "no ProjectReference to the medical mod");
            var plugin = SourceIndex.CodeOnly(src.Read("Plugin.cs"));
            Check.DoesNotMatch(plugin, @"tarkovmedicalmod"",\s*BepInDependency\.DependencyFlags\.HardDependency",
                "medical mod must not be a hard dependency");
            var offenders = new List<string>();
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                if (Regex.IsMatch(code, @"(?m)^using CUTarkovMedicalMod") || code.Contains("ConsoleSpawnPatch.") ||
                    code.Contains("MedicalGrantRequest"))
                    offenders.Add(kv.Key);
            }
            Check.True(offenders.Count == 0, "medical mod types still referenced: " + string.Join(", ", offenders));
            Check.Contains(src.ReadProjectFile("Core/WeaponGrantRequest.cs"), "class WeaponGrantRequest",
                "self-owned grant request type must exist");
            var prefabs = SourceIndex.CodeOnly(src.Read("Framework/WeaponPrefabs.cs"));
            Check.Contains(prefabs, "WeaponItems.TryGet(itemId, out var spec)", "prefab mapping comes from the item table");
            var fallback = SourceIndex.CodeOnly(src.Read("Framework/WeaponSpawnFallbackPatch.cs"));
            Check.Contains(fallback, "[HarmonyPatch(typeof(Utils), nameof(Utils.Create)", "self-owned Utils.Create fallback");
            Check.Contains(fallback, "[HarmonyPatch(typeof(ConsoleScript), nameof(ConsoleScript.RegisterSpawnEntities))]",
                "self-owned spawn autofill");
            var bunker = SourceIndex.CodeOnly(src.Read("Framework/BlueAreaBunker.cs"));
            Check.Contains(bunker, "Chainloader.PluginInfos.ContainsKey(BlueAreaBunker.MedicalModGuid)",
                "medical drops only when the medical mod is installed");
        });

        runner.Add("w0: 警告视为错误已开启，死代码已删除", () =>
        {
            var csproj = SourceIndex.StripXmlComments(src.ReadProjectFile("CUTarkovWeaponMod.csproj"));
            Check.Contains(csproj, "<TreatWarningsAsErrors>true</TreatWarningsAsErrors>");
            foreach (var f in new[] { "Core/WeaponSync.cs", "Core/WeaponStateSerializer.cs", "Core/WeaponUseAttribute.cs", "Core/WeaponMoodles.cs" })
                Check.False(src.HasProjectFile(f), f + " deleted");
            var all = string.Join("\n", src.All.Select(kv => SourceIndex.CodeOnly(kv.Value)));
            foreach (var sym in new[] { "TickDecay(", "ReportConsumeItem", "ServerConsumeItem", "[WeaponUse(", "IWeaponEffectController" })
                Check.DoesNotContain(all, sym, "dead symbol " + sym);
            foreach (var kv in src.All)
                Check.DoesNotMatch(SourceIndex.CodeOnly(kv.Value), @"#pragma warning disable CS86\d\d", kv.Key + ": no nullable suppressions");
        });

        // ============================================================ v3 分层结构性断言
        // docs/REWRITE_PLAN_V3.md 第三节 / W0 完成标准。随 W2 第一批落地：
        // Core/Defs 与 Core/Rules 是纯数据/纯逻辑，测试工程直接 Link 编译；
        // 模拟层不得直接做表现；Together 内部只允许出现在 Runtime/Compat。
        runner.Add("arch: Core/Defs、Core/Rules 不引用引擎 / 游戏 / CUCoreLib / BepInEx", () =>
        {
            var files = src.All.Where(k => k.Key.StartsWith("Core/Defs/", StringComparison.OrdinalIgnoreCase) ||
                                           k.Key.StartsWith("Core/Rules/", StringComparison.OrdinalIgnoreCase)).ToList();
            Check.True(files.Count > 0, "Core/Defs must exist from W2 batch 1 on");
            foreach (var kv in files)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                foreach (var banned in new[] { "using UnityEngine", "using BepInEx", "using CUCoreLib", "using HarmonyLib" })
                    Check.DoesNotContain(code, banned, kv.Key);
                // 原版类型（Item/Body/GunScript 等）不得以字段/参数形式进入纯数据层。
                Check.DoesNotMatch(code, @"\b(Item|Body|GunScript|Sprite|GameObject)\s+\w+", kv.Key);
            }
        });

        runner.Add("arch: Runtime/Simulation 不做表现（音效 / 贴图 / UI 只允许本机表现层）", () =>
        {
            // 食物音效是 v2.1.0 既有行为（主机权威回调内播放），W4 才统一搬到表现层；
            // 本批只允许 FoodUse 这一处既有 Sound.Play，其余模拟文件不得新增。
            var allowedSound = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Runtime/Simulation/FoodUse.cs",
            };
            foreach (var kv in src.All.Where(k => k.Key.StartsWith("Runtime/Simulation/", StringComparison.OrdinalIgnoreCase)))
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                if (!allowedSound.Contains(kv.Key))
                    Check.DoesNotContain(code, "Sound.Play(", kv.Key + " must not play sounds in the simulation layer");
                Check.DoesNotContain(code, "Sprite.Create(", kv.Key + " must not build sprites in the simulation layer");
                Check.DoesNotContain(code, "PlayerCamera.main", kv.Key + " must not touch the local camera in the simulation layer");
            }
        });

        runner.Add("arch: Together 内部只允许出现在 Runtime/Compat（W4 已收拢）", () =>
        {
            // W4 已把两处反射收拢进 Runtime/Compat；这里继续锁定「不得再新增 Together 反射文件」。
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Plugin.cs",
            };
            var offenders = new List<string>();
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                // Runtime/Compat/ 是 Together 内部的唯一合法位置（W4 起全部收拢到这里）。
                if (code.Contains("CasualtiesMP") && !allowed.Contains(kv.Key) &&
                    !kv.Key.StartsWith("Runtime/Compat/", StringComparison.OrdinalIgnoreCase))
                    offenders.Add(kv.Key);
            }
            Check.True(offenders.Count == 0,
                "new Together internals outside Compat: " + string.Join(", ", offenders));
        });

        runner.Add("arch: 已迁移物品的旧 ItemSystem 文件必须删除，注册只发生一次", () =>
        {
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                if (kv.Key.StartsWith("Runtime/", StringComparison.OrdinalIgnoreCase) ||
                    kv.Key.StartsWith("Core/Defs/", StringComparison.OrdinalIgnoreCase)) continue;
                // 旧的三段式注册不得作用于已迁移 id。
                Check.DoesNotMatch(code, @"Item\.GlobalItems\[\s*""(alyonka|tarker|slickers|sugar|peas|mre|iskra|noodles|cookednoodles|crackers|croutons|daypack|berkut|scavpack|mysteryranch2day|pilgrim|ssoattack2|6sh118|6lbt2670|lk3f|partizan|readypack|bluearea_keycard|redarea_keycard|weaponroom_keycard)""\s*\]\s*=",
                    kv.Key + ": migrated ids must not be written into GlobalItems by hand");
            }
            var defs = src.ReadProjectFile("Core/Defs/ItemDefs.cs");
            Check.Contains(defs, "public static class FoodDefs");
            Check.Contains(defs, "public static class BackpackDefs");
            Check.Contains(defs, "public static class KeycardDefs");
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                if (kv.Key.Equals("Core/WeaponItemSpec.cs", StringComparison.OrdinalIgnoreCase)) continue;
                Check.DoesNotMatch(code, @"\b[A-Z][A-Za-z0-9_]*ItemSystem\.(ItemKey|[A-Za-z])",
                    kv.Key + ": deleted ItemSystem types must not remain in production code");
            }
            Check.DoesNotContain(src.ReadProjectFile("Plugin.cs"), "WeaponRegistrar.RegisterAll()");
            var cache = src.ReadProjectFile("Framework/WeaponCacheBunker.cs");
            Check.Contains(cache, "WeaponItemKind.Attachment", "all 89 attachment ids must remain in the bunker pool");
            Check.Contains(cache, "\"leatherman\", \"weaponrepairkit\"", "both tools must remain in the bunker pool");
            Check.Contains(cache, "\"x47mag\", \"mag560\", \"bigstick_mag\", \"g50_mag\"",
                "all four extended magazines must remain in the bunker pool");
        });

        // ============================================================ 多人客机 worldgen 权威守卫
        // 2026-11-29 主客机双端日志 + 卸载对照：客机在 FinishWorldGeneration / Item.SetupItems /
        // Item.Start 三条 worldgen 钩子上执行主机专属的造物 / 注册 / 销毁，破坏 Together 的
        // rejoin baseline 与 seed 重放，卡在 WorldMP 等待循环（BodyTeleportPacket NB 无限重发），
        // 最终被主机超时踢线。单机 / 主机 / 专用服务器 IsClientOnly=false，行为不变。
        runner.Add("mp: 三条 worldgen 钩子必须有 IsClientOnly 守卫（客机进世界回归锁）", () =>
        {
            var keycard = SourceIndex.CodeOnly(src.Read("Framework/KeycardStartGrantPatch.cs"));
            Check.Contains(keycard, "if (WeaponExecution.IsClientOnly) return;",
                "FinishWorldGeneration Postfix must not create keycards on pure clients");
            var vanilla = SourceIndex.CodeOnly(src.Read("Framework/VanillaBlockPatch.cs"));
            Check.Contains(vanilla, "if (WeaponExecution.IsClientOnly) return;",
                "Item.Start block patch must not destroy world items on pure clients");
            var wccm = SourceIndex.CodeOnly(src.Read("Integration/WeaponCUCoreLibMode.cs"));
            Check.Contains(wccm, "if (WeaponExecution.IsClientOnly) return;",
                "OnItemsSetup must skip template instantiation on pure clients");
            var registrar = SourceIndex.CodeOnly(src.Read("Core/WeaponDefinitionRegistrar.cs"));
            Check.Contains(registrar, "if (WeaponExecution.IsClientOnly)",
                "pure clients must skip loot-frequency registration");
            Check.Contains(registrar, "LootTuning.TryRegisterWithFrequency",
                "host/server loot frequency registration must stay intact");
            Check.Contains(registrar, "ItemRegistry.Register(entry.Id, info, icon);",
                "client must keep icon/name lookup registration for synced custom items");
        });

        // ============================================================ 实机 2026-12-11 回归锁
        // 装匣补丁在 v3 W2（f300391）丢了类上的 HarmonyPatch 特性，整条装匣链路变成死代码：
        // currentMagId 永不写入 → Glock 弹鼓不显示贴图、卸匣掉默认 17 发弹匣。
        runner.Add("regression: 装匣补丁必须带 HarmonyPatch / 倍镜与客机电量必须接回", () =>
        {
            var mag = SourceIndex.CodeOnly(src.Read("Framework/GunMagPatch.cs"));
            Check.Contains(mag, "[HarmonyPatch(typeof(GunScript), nameof(GunScript.LoadMag))]",
                "GunLoadMagPatch lost its class-level HarmonyPatch attribute in v3 W2: the whole load chain is dead code");

            var mp = SourceIndex.CodeOnly(src.Read("Framework/WeaponMpSync.cs"));
            Check.Contains(mp, "SyncOpticController(gun, holder.attachmentIds)",
                "client broadcast paths must attach the optic controller, or clients cannot switch zoom");
            Check.Contains(mp, "ServerPoweredDrain(msg)",
                "client battery drain must be applied on the authority (local drain is overwritten by host sync)");
            Check.Contains(mp, "\"pd\" => stateOk,",
                "drain reports must be acknowledged, or clients log a rejected transaction every second");
            Check.Contains(mp, "ServerMagState(msg)",
                "client magazine state must reach the authority (host full state would otherwise wipe it)");

            var optic = SourceIndex.CodeOnly(src.Read("Runtime/Presentation/OpticControllers.cs"));
            Check.Contains(optic, "if (target > 0f)",
                "vanilla HandleVariables decays zoomTime every frame; the controller must re-apply while zoomed");
        });

        // ============================================================ 手枪继承激光清理
        // 实机 2026-12-11：Glock17 / USP / Deagle 带原版红色激光。旧 Framework/GunPrefabCleanup
        // 写了清理逻辑但全库零调用方，W6 按「零引用即旧代码」删掉后问题回归；
        // 这里锁死「清理类必须存在、且必须被配置路径调用」，防止它再次退化成死代码。
        runner.Add("laser: 手枪必须清理继承的原版激光子物体（清理类必须有调用方）", () =>
        {
            Check.True(src.Has("Runtime/Presentation/InheritedLaserCleanup.cs"),
                "InheritedLaserCleanup.cs must exist: mod pistols inherit a vanilla red laser child");
            var cfg = SourceIndex.CodeOnly(src.Read("Runtime/Simulation/GunConfiguration.cs"));
            Check.Contains(cfg, "InheritedLaserCleanup.Remove(",
                "GunConfiguration must clean inherited decorations for pistol-template guns");
            var refresh = SourceIndex.CodeOnly(src.Read("Runtime/Presentation/GunSpriteRefreshPatch.cs"));
            Check.Contains(refresh, "InheritedLaserCleanup.Remove(",
                "Item.Start refresh must also clean inherited decorations (MP-created items)");
            Check.False(src.Has("Framework/GunPrefabCleanup.cs"),
                "the dead GunPrefabCleanup implementation must stay deleted");
        });

        // ============================================================ v3 W4 联机分层
        runner.Add("w4: 单一传输 / 表现只在本机 / 装卸与掉落按角色", () =>
        {
            // 1) 旧传输与 KrokMP 死代码已删除
            Check.False(src.Has("Framework/TogetherMpTransport.cs"), "legacy transport file must be deleted");
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                Check.DoesNotContain(code, "SuppressLocalInventoryDrop", kv.Key + ": dead KrokMP helper must be gone");
                Check.DoesNotContain(code, "MultiplayerApi.RegisterServerHandler", kv.Key + ": second transport must be gone");
            }

            // 2) 配件装卸：单一路径 + 表现只在本机 + 开火效果按持枪 Body
            var suppressor = SourceIndex.CodeOnly(src.Read("Framework/SuppressorSystem.cs"));
            Check.Contains(suppressor, "InvocationRules.Context ctx", "attach/detach must take a role context");
            Check.Contains(suppressor, "if (ctx.PlaysPresentation) Sound.Play(\"combine\"", "attach sound only for the local operator");
            Check.Contains(suppressor, "if (ctx.PlaysPresentation) Sound.Play(\"drop\"", "detach sound only for the local operator");
            Check.Contains(suppressor, "if (ctx.DestroysItems)", "only the authority destroys attachment mirrors");
            Check.Contains(suppressor, "TogetherGunTracker.GetHolderBody(gun)", "fire effects must use the holder body");
            Check.Contains(suppressor, "IsLocallyHeldGun", "trigger block must only apply to the locally held gun");

            // 3) 主机代客机执行走 Authority 角色；装匣校验读规则表
            var mp = SourceIndex.CodeOnly(src.Read("Framework/WeaponMpSync.cs"));
            Check.Contains(mp, "Invocation.ForRemoteOperator()", "server handlers must use the authority role");
            Check.Contains(mp, "MagazineRules.IsAllowedMagazine", "server load must validate against the rules table");
            Check.Contains(mp, "MagazinePresentation.Muted", "host must not play magazine sounds for clients");

            // 4) Together 接管 CombineItems 之后的装匣补齐
            var combine = SourceIndex.CodeOnly(src.Read("Runtime/Compat/MagazineCombinePatch.cs"));
            Check.Contains(combine, "MagazineRules.ValidateLoad", "combine patch must validate magazines");
            Check.Contains(combine, "gun.magCapacity = __state.MaxRounds", "combine patch must restore mag capacity");
            Check.Contains(combine, "holder.currentMagId = __state.MagId", "combine patch must record the magazine id");

            // 4b) 开火发射源必须收敛成一个（实机 2026-12-08：单机主机局双弹道 / 双倍伤害）
            var ownership = SourceIndex.CodeOnly(src.Read("Runtime/Compat/GunFireOwnershipPatch.cs"));
            Check.Contains(ownership, "EnsureSingleFireSource", "fire must be unified before the vanilla Fire body runs");
            var tracker = SourceIndex.CodeOnly(src.Read("Runtime/Compat/TogetherGunTracker.cs"));
            Check.Contains(tracker, "gun.shotsPerFire = 0;", "tracker hand-off must keep the vanilla fire count at zero");

            // 5) 地堡与守卫掉落只在权威端执行
            var guard = SourceIndex.CodeOnly(src.Read("Framework/GuardLoadout.cs"));
            Check.Contains(guard, "!WeaponExecution.IsAuthority", "guard drops must be authority-only");
            foreach (var f in new[] { "Framework/BlueAreaBunker.cs", "Framework/RedAreaBunker.cs" })
                Check.Contains(SourceIndex.CodeOnly(src.Read(f)), "ExecuteAuthoritative",
                    f + " must expose an authoritative entry point");
            Check.Contains(SourceIndex.CodeOnly(src.Read("Framework/BunkerUseAuthority.cs")),
                "internal static bool TryExecute", "host-side bunker execution entry must exist");
        });

        // ============================================================ v3 W5 存档补齐
        // 2026-12-09：存档 key 换成 cutarkovweapon.item.v3（v2.1 的 cutarkovweapon.runtime 不再注册）；
        // 掉落记录从进程级实例 id 静态集合改为世界状态 Runtime/Simulation/WorldDropLedger。
        // 原版 SaveSystem 只存身上的物品、读档会重新随机生成整张世界，因此不注册世界存档 provider。
        runner.Add("w5: 存档换新 key / 全量 schema / 掉落记录改为世界状态 / 不注册世界 provider", () =>
        {
            var mode = SourceIndex.CodeOnly(src.Read("Integration/WeaponCUCoreLibMode.cs"));
            Check.Contains(mode, "SaveRegistry.RegisterItemProvider(\"cutarkovweapon.item.v3\"",
                "v3 save key must be the registered one");
            foreach (var kv in src.All)
            {
                var code = SourceIndex.CodeOnly(kv.Value);
                Check.DoesNotContain(code, "cutarkovweapon.runtime",
                    kv.Key + ": the v2.1 save key must never be registered or read again");
                Check.DoesNotContain(code, "RegisterWorldProvider",
                    kv.Key + ": the vanilla save does not persist world items, so no world provider");
            }

            // 新 key 的 payload 全量写入（空值也落盘），Restore 整体覆盖（审计 R22）。
            var provider = SourceIndex.CodeOnly(src.Read("Integration/WeaponItemSaveProvider.cs"));
            foreach (var field in new[]
                     {
                         "currentMagId", "attachments", "noBattery",
                         "lasTacCharge", "kleschCharge", "baldrCharge", "tblCharge",
                     })
                Check.Contains(provider, "data[\"" + field + "\"]",
                    "v3 schema must write '" + field + "' unconditionally (empty values included)");
            Check.Contains(provider, "holder.noBatteryAttachments.Clear();",
                "restore must overwrite the no-battery set instead of merging into it");
            Check.Contains(provider, "WeaponItemRegistration.ConfigureWeaponItem(",
                "restore must still reconfigure the gun through the self-owned configurer");

            Check.True(src.Has("Runtime/Simulation/WorldDropLedger.cs"),
                "world-scoped drop ledger must exist");
            var ledger = SourceIndex.CodeOnly(src.Read("Runtime/Simulation/WorldDropLedger.cs"));
            Check.Contains(ledger, "BeginWorld", "the ledger must be invalidatable per world");
            Check.DoesNotContain(ledger, "GetInstanceID",
                "the ledger must not key on process-level instance ids");

            var spawn = SourceIndex.CodeOnly(src.Read("Framework/CustomSpawnPatch.cs"));
            Check.Contains(spawn, "nameof(WorldGeneration.InstantiateWorld)",
                "a new world must invalidate the previous world's drop records");
            Check.Contains(spawn, "WorldDropLedger.BeginWorld()", "world entry must reset the ledger");
            Check.Contains(spawn, "WorldDropLedger.TryMark(", "drop sites must be marked in world state");
            foreach (var dead in new[]
                     {
                         "_processedContainers", "_processedMedcrates", "MaxProcessedInstanceTrack",
                         "MedcrateCalls", "MedcrateSkippedDup",
                     })
                Check.DoesNotContain(spawn, dead,
                    "instance-id static drop sets and dead medcrate counters must stay removed");
        });
    }
}
