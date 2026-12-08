// ============================================================================
// WeaponDiagCommand.cs —— 游戏内实机自检指令
//
// 静态验证（编译 / 静态回归 / 真实程序集契约）覆盖不到的运行时事实，改由游戏内
// 输入指令触发：物品注册、图标、配方、键位、翻译、多人状态、存档 provider、
// 地堡注册、启动 issues。结果同时打到 BepInEx 日志与游戏控制台，并落盘报告文件。
//
// 所有检查只读：只调用 getter / 查询 / 图标加载（AssetLoader 带缓存），
// 不生成物品、不修改设置、不发联机消息、不改动地堡。
// 每组独立 try/catch，一组异常不影响其余组，异常本身也记进报告。
// ============================================================================
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CUCoreLib.Networking;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Runtime.Compat;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 用法（游戏内控制台）：
///   weapondiag                     跑全部组
///   weapondiag all                 同上
///   weapondiag items|icons|recipes|keybinds|localize|multiplayer|save|bunkers|startup
///   weapondiag help                列出用法
///
/// 注册方式：CUCoreLib ConsoleCommandRegistry（与 VanillaCommand 一致）。
/// 日志：每行 "[组] key=value"，BepInEx 前缀 [WeaponDiag]；
/// 游戏控制台只输出摘要与报告文件绝对路径，避免 219 条明细刷屏。
/// </summary>
public static class WeaponDiagCommand
{
    public const string CommandName = "weapondiag";

    private static readonly string[] Groups =
    {
        "all", "items", "icons", "recipes", "keybinds", "localize",
        "multiplayer", "save", "bunkers", "startup", "help",
    };

    private static ConsoleScript? _cachedConsole;
    private static MethodInfo? _logMethod;
    private static StringBuilder _report = new();
    private static string _currentGroup = "all";
    private static int _failures;

    /// <summary>注册命令（在 WeaponCUCoreLibMode.Initialize 里调用一次）。</summary>
    public static void Register()
    {
        var autofill = new Dictionary<int, List<string>> { { 0, Groups.ToList() } };
        ConsoleCommandRegistry.Register(
            CommandName,
            "In-game self-diagnostics: weapondiag [all|items|icons|recipes|keybinds|localize|multiplayer|save|bunkers|startup|help]",
            Execute,
            autofill,
            ("group", string.Join(" / ", Groups)));
        Plugin.Log.LogInfo($"[WeaponDiag] Registered '{CommandName}' console command. " +
                           "Type 'weapondiag' in the in-game console after the world loads.");
    }

    /// <summary>指令入口。args[0] 是命令名本身（与 VanillaCommand 一致），args[1] 起是参数。</summary>
    private static void Execute(string[] args)
    {
        var group = args != null && args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "all";
        if (group == "help" || group == "?")
        {
            PrintHelp();
            return;
        }
        if (!Groups.Contains(group))
        {
            ConsoleLine($"Unknown group '{group}'. Type 'weapondiag help'.");
            return;
        }

        Begin(group);
        var checks = group == "all"
            ? Groups.Where(g => g != "all" && g != "help").ToArray()
            : new[] { group };

        foreach (var g in checks)
        {
            try
            {
                switch (g)
                {
                    case "items": CheckItems(); break;
                    case "icons": CheckIcons(); break;
                    case "recipes": CheckRecipes(); break;
                    case "keybinds": CheckKeybinds(); break;
                    case "localize": CheckLocalize(); break;
                    case "multiplayer": CheckMultiplayer(); break;
                    case "save": CheckSave(); break;
                    case "bunkers": CheckBunkers(); break;
                    case "startup": CheckStartup(); break;
                }
            }
            catch (Exception ex)
            {
                Line(g, "exception", ex.GetType().Name + ": " + ex.Message);
                _failures++;
            }
        }

        var path = End();
        ConsoleLine($"[WeaponDiag] group={group}, checks={checks.Length}, failures={_failures}.");
        ConsoleLine($"[WeaponDiag] report: {path}");
    }

    // ---------------------------------------------------------------- 分组 1：物品表 / 注册

    private static void CheckItems()
    {
        const string g = "items";
        var specs = WeaponItems.All;
        Line(g, "spec.count", specs.Count);

        var registered = new HashSet<string>(
            ItemRegistry.GetRegisteredItemIds() ?? Enumerable.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
        Line(g, "registry.totalIds", registered.Count);

        int hitReg = 0, hitInfo = 0, hitCustom = 0;
        var missing = new List<string>();
        foreach (var s in specs)
        {
            if (registered.Contains(s.Id)) hitReg++;
            else missing.Add(s.Id);
            if (ItemRegistry.TryGetItemInfo(s.Id, out var info) && info != null) hitInfo++;
            if (ItemRegistry.TryGetCustomInfo(s.Id, out var custom) && custom != null) hitCustom++;
        }
        Line(g, "spec.inRegisteredIds", hitReg);
        Line(g, "spec.tryGetItemInfo", hitInfo);
        Line(g, "spec.tryGetCustomInfo", hitCustom);
        Line(g, "spec.missingInRegistry", missing.Count);
        DumpList(g, "missing", missing);

        // 内容校验：「id 存在」不等于「可用」。2026-11-29 实机回归的根因正是
        // Item.GlobalItems 里被注入了只有 ID 的空壳 ItemInfo（无 useAction /
        // tags=gun / usableWithLMB=false），枪因此被当普通物品、不能装弹匣。
        if (Item.GlobalItems != null)
        {
            int withUseAction = 0, withGunTag = 0, lmbUsable = 0, customShells = 0;
            foreach (var spec in specs)
            {
                if (!Item.GlobalItems.TryGetValue(spec.Id, out var gi) || gi == null) continue;
                if (gi.useAction != null) withUseAction++;
                if (!string.IsNullOrEmpty(gi.tags) && gi.tags.Contains("gun")) withGunTag++;
                if (gi.usableWithLMB) lmbUsable++;
                if (gi.GetType().Name.Contains("CustomItemInfo")) customShells++;
            }
            Line(g, "globalItems.count", Item.GlobalItems.Count);
            Line(g, "globalItems.withUseAction", withUseAction);
            Line(g, "globalItems.withGunTag", withGunTag);
            Line(g, "globalItems.usableWithLMB", lmbUsable);
            Line(g, "globalItems.customInfoShells", customShells);

            const string sampleId = "akm";
            if (Item.GlobalItems.TryGetValue(sampleId, out var sample) && sample != null)
            {
                Line(g, "sample.akm.type", sample.GetType().Name);
                Line(g, "sample.akm.useAction",
                    sample.useAction == null ? "NULL" : sample.useAction.GetType().Name);
                Line(g, "sample.akm.tags", sample.tags ?? "<null>");
                Line(g, "sample.akm.usableWithLMB", sample.usableWithLMB);
                Line(g, "sample.akm.autoAttack", sample.autoAttack);
                Line(g, "sample.akm.category", sample.category ?? "<null>");
                if (sample.useAction == null) _failures++;
            }
            if (withGunTag == 0) _failures++;
        }
    }

    // ---------------------------------------------------------------- 分组 2：图标（触发真实 AssetLoader 链路）

    private static void CheckIcons()
    {
        const string g = "icons";
        var specs = WeaponItems.All;
        int emptyFile = 0, loaded = 0, failed = 0, officialHit = 0;
        var failedIds = new List<string>();
        var officialMiss = new List<string>();

        foreach (var s in specs)
        {
            if (string.IsNullOrWhiteSpace(s.IconFile))
            {
                emptyFile++;
            }
            else
            {
                // 触发真实图标链路：AssetLoader.LoadSpriteFromPluginFolder + PPU 反算 + 缓存。
                var sprite = WeaponAssets.GetIcon(s.IconFile);
                if (sprite != null) loaded++;
                else { failed++; failedIds.Add(s.Id + " -> " + s.IconFile); }
            }
            // 官方 ItemRegistry 是否能按 id 取到图标（对应 "No item icon was found"）。
            if (ItemRegistry.TryGetIcon(s.Id, out var icon) && icon != null) officialHit++;
            else officialMiss.Add(s.Id);
        }

        Line(g, "spec.count", specs.Count);
        Line(g, "iconFile.empty", emptyFile);
        Line(g, "assetLoader.loaded", loaded);
        Line(g, "assetLoader.failed", failed);
        Line(g, "itemRegistry.tryGetIcon.hit", officialHit);
        Line(g, "itemRegistry.tryGetIcon.miss", officialMiss.Count);
        DumpList(g, "icon.failed", failedIds);
        DumpList(g, "itemRegistry.miss", officialMiss);
        if (failed > 0 || officialMiss.Count > 0) _failures++;
    }

    // ---------------------------------------------------------------- 分组 3：配方

    private static void CheckRecipes()
    {
        const string g = "recipes";
        var ids = new HashSet<string>(WeaponItems.Ids, StringComparer.OrdinalIgnoreCase);
        var recipes = Recipes.recipes;
        Line(g, "recipes.total", recipes?.Count ?? -1);

        if (recipes != null)
        {
            var ours = recipes
                .Where(r => r != null && r.result != null && ids.Contains(r.result.id ?? ""))
                .ToList();
            Line(g, "recipes.customInGame", ours.Count);

            var dup = ours
                .GroupBy(r => (r.result.id ?? "") + "|repair=" + r.isRepair)
                .Where(gr => gr.Count() > 1)
                .Select(gr => gr.Key + " x" + gr.Count())
                .ToList();
            Line(g, "recipes.duplicateKeys", dup.Count);
            DumpList(g, "recipe.dup", dup);
            if (dup.Count > 0) _failures++;
        }

        DumpStaticField(g, typeof(RecipeRegistry), "RegisteredRecipes", "official.registered");
    }

    // ---------------------------------------------------------------- 分组 4：键位（触发真实 CurrentKey 读取）

    private static void CheckKeybinds()
    {
        const string g = "keybinds";
        var ids = new[]
        {
            WeaponIds.NvgKey, WeaponIds.GunsmithKey, WeaponIds.TacticalDeviceKey,
            WeaponIds.CheckAmmoKey, WeaponIds.ScopeZoomKey,
        };
        var settings = Settings.settings;
        Line(g, "settings.null", settings == null);
        foreach (var id in ids)
        {
            var found = settings?.FirstOrDefault(s => s != null && s.name == id);
            var kb = found as SettingKeybind;
            Line(g, "key." + id, kb == null ? "MISSING" : kb.value.ToString());
        }

        Line(g, "current.nvg", NvgKeybindPatch.CurrentKey.ToString());
        Line(g, "current.gunsmith", GunsmithKeybindPatch.CurrentKey.ToString());
        Line(g, "current.tactical", TacticalDeviceKeybindPatch.CurrentKey.ToString());
        Line(g, "current.checkammo", GunHotkeysKeybindPatch.CheckAmmoKey.ToString());
        Line(g, "current.scopezoom", ScopeZoomKeybindPatch.CurrentKey.ToString());

        DumpStaticField(g, typeof(ModOptionsRegistry), "RegisteredOptions", "modOptions.registered");
    }

    // ---------------------------------------------------------------- 分组 5：本地化（触发真实 Translator）

    private static void CheckLocalize()
    {
        const string g = "localize";
        int nameMiss = 0, descMiss = 0, aliasHits = 0;
        var miss = new List<string>();
        foreach (var s in WeaponItems.All)
        {
            // 部分物品在 Lang 里用带前缀的 key（前握把 foregrip_*、护木 handguard_*），
            // 直接查 id+".name" 会误报。依次回退到这些别名，任一命中即视为已翻译。
            bool nameOk = TryLookupLocalized(s.Id, ".name", out _, out var nameAlias);
            bool descOk = TryLookupLocalized(s.Id, ".desc", out _, out var descAlias);
            if (!nameOk) { nameMiss++; miss.Add(s.Id + ".name"); }
            if (!descOk) { descMiss++; miss.Add(s.Id + ".desc"); }
            if (nameAlias || descAlias) aliasHits++;
        }
        Line(g, "spec.count", WeaponItems.All.Count);
        Line(g, "name.untranslated", nameMiss);
        Line(g, "desc.untranslated", descMiss);
        Line(g, "aliasKeyHits", aliasHits);
        DumpList(g, "untranslated", miss);
        if (nameMiss > 0 || descMiss > 0) _failures++;

        // 依赖收敛后不再注入医疗 I18n.Tr，改为自带 Lang/{lang}.json 懒加载。
        // 若字典没加载成功，Tr 返回原始 key、Count=0，游戏里物品名会显示成 "akm.name"。
        var sampleName = WeaponLocalization.Tr("akm.name");
        var sampleDesc = WeaponLocalization.Tr("akm.desc");
        Line(g, "lang.detected", WeaponLocalization.CurrentLanguage);
        Line(g, "lang.loadedCount", WeaponLocalization.Count);
        Line(g, "sample.akm.name", sampleName);
        Line(g, "sample.akm.nameIsRawKey", sampleName == "akm.name");
        Line(g, "sample.akm.descIsRawKey", sampleDesc == "akm.desc");
        Line(g, "sample.akm.descLength", sampleDesc.Length);
        if (WeaponLocalization.Count == 0 || sampleName == "akm.name") _failures++;
        DumpLocaleCounts(g);
    }

    /// <summary>按 id、foregrip_id、handguard_id 依次查翻译；返回是否命中以及是否走了别名。</summary>
    private static bool TryLookupLocalized(string id, string suffix, out string value, out bool viaAlias)
    {
        viaAlias = false;
        var direct = id + suffix;
        var v = WeaponLocalization.Tr(direct);
        if (!string.IsNullOrEmpty(v) && v != direct) { value = v; return true; }
        foreach (var prefix in new[] { "foregrip_", "handguard_" })
        {
            var alias = prefix + id + suffix;
            v = WeaponLocalization.Tr(alias);
            if (!string.IsNullOrEmpty(v) && v != alias)
            {
                value = v;
                viaAlias = true;
                return true;
            }
        }
        value = "";
        return false;
    }

    // ---------------------------------------------------------------- 分组 6：多人 / 权威判定

    private static void CheckMultiplayer()
    {
        const string g = "mp";
        Line(g, "execution.available", WeaponExecution.IsAvailable);
        Line(g, "execution.running", WeaponExecution.IsRunning);
        Line(g, "execution.isMultiplayer", WeaponExecution.IsMultiplayer);
        Line(g, "execution.authority", WeaponExecution.IsAuthority);
        Line(g, "execution.clientOnly", WeaponExecution.IsClientOnly);
        Line(g, "execution.host", WeaponExecution.IsHost);
        Line(g, "execution.server", WeaponExecution.IsServer);
        Line(g, "execution.shouldSpawnLoot", WeaponExecution.ShouldSpawnLoot);
        Line(g, "execution.session", WeaponExecution.SessionId);
        try
        {
            Line(g, "api.available", MultiplayerApi.IsAvailable);
            Line(g, "api.running", MultiplayerApi.IsRunning);
            Line(g, "api.host", MultiplayerApi.IsHost);
            Line(g, "api.server", MultiplayerApi.IsServer);
            Line(g, "api.client", MultiplayerApi.IsClient);
        }
        catch (Exception ex)
        {
            Line(g, "api", "n/a: " + ex.Message);
        }
        // 通道注册状态（late-load / 重试次数等）由静态字段原样导出，不硬编码字段名。
        DumpStaticState(g, typeof(WeaponMpSync));
        DumpStaticState(g, typeof(TogetherTransport));
    }

    // ---------------------------------------------------------------- 分组 7：存档 provider

    private static void CheckSave()
    {
        const string g = "save";
        DumpStaticState(g, typeof(SaveRegistry));
        try
        {
            foreach (var f in typeof(SaveRegistry)
                         .GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (!(f.GetValue(null) is IDictionary dict)) continue;
                Line(g, "save." + f.Name + ".count", dict.Count);
                bool found = false;
                foreach (DictionaryEntry e in dict)
                    if (e.Key?.ToString()?.IndexOf("cutarkovweapon", StringComparison.OrdinalIgnoreCase) >= 0)
                        found = true;
                Line(g, "save.provider.weapon", found ? "REGISTERED" : "MISSING");
            }
        }
        catch (Exception ex)
        {
            Line(g, "save.provider", "n/a: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- 分组 8：地堡幂等注册状态

    private static void CheckBunkers()
    {
        const string g = "bunkers";
        DumpStaticState(g, typeof(WeaponCacheBunker));
        DumpStaticState(g, typeof(BlueAreaBunker));
        DumpStaticState(g, typeof(RedAreaBunker));
    }

    // ---------------------------------------------------------------- 分组 9：启动汇总

    private static void CheckStartup()
    {
        const string g = "startup";
        Line(g, "ownerGuid", WeaponIds.OwnerGuid);
        Line(g, "session", WeaponExecution.SessionId);
        Line(g, "diagnostics.issues", WeaponDiagnostics.Issues.Count);
        foreach (var i in WeaponDiagnostics.Issues) Line(g, "issue", i);
        if (WeaponDiagnostics.Issues.Count > 0) _failures++;
        DumpStaticState(g, typeof(Core.WeaponDefinitionRegistrar));
    }

    // ---------------------------------------------------------------- 报告输出

    private static void Begin(string group)
    {
        _report = new StringBuilder();
        _currentGroup = group;
        _failures = 0;
        Line("meta", "command", CommandName + " " + group);
        Line("meta", "localTime", DateTime.Now.ToString("o"));
        Line("meta", "unityTime", Time.time);
        try { Line("meta", "scene", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name); }
        catch (Exception ex) { Line("meta", "scene", "n/a: " + ex.Message); }
    }

    private static string End()
    {
        Line("meta", "failures", _failures);
        try
        {
            var dir = Path.GetDirectoryName(typeof(WeaponDiagCommand).Assembly.Location) ?? "";
            var path = Path.Combine(dir,
                $"{CommandName}_{_currentGroup}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            File.WriteAllText(path, _report.ToString(), new UTF8Encoding(false));
            Plugin.Log.LogInfo($"[WeaponDiag] report written to '{path}' ({_report.Length} chars).");
            return path;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponDiag] failed to write report: {ex.Message}");
            return "<write failed: " + ex.Message + ">";
        }
    }

    private static void Line(string group, string key, object value)
    {
        var s = $"[{group}] {key}={value}";
        _report.AppendLine(s);
        Plugin.Log.LogInfo("[WeaponDiag] " + s);
    }

    private static void ConsoleLine(string text)
    {
        try
        {
            if (_cachedConsole == null)
                _cachedConsole = UnityEngine.Object.FindObjectOfType<ConsoleScript>();
            if (_cachedConsole == null) return;
            _logMethod ??= AccessTools.Method(typeof(ConsoleScript), "LogToConsole");
            _logMethod?.Invoke(_cachedConsole, new object[] { text });
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponDiag] LogToConsole failed: {ex.Message}");
        }
    }

    private static void PrintHelp()
    {
        ConsoleLine("[WeaponDiag] usage: weapondiag [group]");
        foreach (var g in Groups) ConsoleLine("  " + g);
        ConsoleLine("[WeaponDiag] report file is written next to the plugin DLL.");
    }

    // ---------------------------------------------------------------- 反射辅助（失败一律降级为 n/a）

    private static void DumpList(string group, string key, IEnumerable<string> values)
    {
        var list = values as IList<string> ?? values.ToList();
        foreach (var v in list.Take(30)) Line(group, key, v);
        if (list.Count > 30) Line(group, key + ".truncated", list.Count - 30);
    }

    private static void DumpStaticField(string group, Type type, string fieldName, string key)
    {
        try
        {
            var f = type.GetField(fieldName,
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) { Line(group, key, "n/a (field not found)"); return; }
            var v = f.GetValue(null);
            Line(group, key, v is ICollection col ? col.Count : (v?.ToString() ?? "null"));
        }
        catch (Exception ex)
        {
            Line(group, key, "n/a: " + ex.Message);
        }
    }

    private static void DumpStaticState(string group, Type type)
    {
        try
        {
            foreach (var f in type.GetFields(
                         BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var t = f.FieldType;
                if (t != typeof(bool) && t != typeof(int) && t != typeof(string) && !t.IsEnum) continue;
                object v;
                try { v = f.GetValue(null); } catch { continue; }
                Line(group, type.Name + "." + f.Name, v ?? "null");
            }
        }
        catch (Exception ex)
        {
            Line(group, type.Name + ".static", "n/a: " + ex.Message);
        }
    }

    private static void DumpLocaleCounts(string group)
    {
        try
        {
            var f = typeof(LocaleRegistry).GetField("CustomLocales",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f?.GetValue(null) is IDictionary dict)
            {
                int total = 0;
                foreach (DictionaryEntry e in dict)
                    if (e.Value is IDictionary inner) total += inner.Count;
                Line(group, "locale.categories", dict.Count);
                Line(group, "locale.registeredTexts", total);
            }
            else
            {
                Line(group, "locale.registeredTexts", "n/a");
            }
        }
        catch (Exception ex)
        {
            Line(group, "locale.registeredTexts", "n/a: " + ex.Message);
        }
    }
}
