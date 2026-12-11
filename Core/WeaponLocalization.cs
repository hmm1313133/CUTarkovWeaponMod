// 移植自 CUTarkovMedicalMod/Core/MedicalLocalization.cs（医疗 mod v0.5.0）。
// 改写：去掉对 CUTarkovMedicalMod.Framework.I18n 的依赖，改为注入式 Translator；
// 默认实现从插件目录 Lang/{lang}.json 用 Newtonsoft.Json 读扁平字典，
// 以游戏原生 Locale.currentLangName 检测语言，失败回退 zh_CN；
// Register(string, CustomItemInfo) 走官方 LocaleRegistry.Register。
using System;
using System.Collections.Generic;
using System.IO;
using CUCoreLib.Registries;
using Newtonsoft.Json;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// 物品名/描述统一注册到 CUCoreLib LocaleRegistry（官方负责 Locale.GetString 覆盖、
/// 语言切换与联机快照），并保留我们自己的 CustomItemInfo 引用以便即时刷新。
/// 翻译来源通过 <see cref="Translator"/> 注入；未注入时走自带 Lang 文件读取。
/// </summary>
public static class WeaponLocalization
{
    private const string FallbackLanguage = "zh_CN";

    private static readonly Dictionary<string, string> _translations =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, CUCoreLib.Data.CustomItemInfo> _infos =
        new(StringComparer.OrdinalIgnoreCase);
    private static string _lastLanguage = "";
    private static string _pluginDir = "";

    /// <summary>
    /// 注入式翻译器：key → 文案。可由外部（如自带 I18n 服务）替换；
    /// 默认实现从插件目录 Lang/{lang}.json 读取扁平字典，找不到时返回 key 本身。
    /// </summary>
    public static Func<string, string> Translator { get; set; } = DefaultTranslate;

    /// <summary>
    /// 统一翻译入口：所有 Framework 代码通过它取文案，不再直接引用医疗 mod 的 I18n。
    /// Plugin.Awake 把 Translator 注入为 I18n.Tr（过渡期），因此调用本方法与直接调
    /// I18n.Tr 行为完全一致；后续切到自带 Lang 实现时 160+ 个调用点无需再改。
    /// </summary>
    public static string Tr(string key) => (Translator ?? DefaultTranslate)(key);

    /// <summary>
    /// 按物品 id 取本地化：先直接 key，再按 <see cref="LocalizationKeys.ItemKeyPrefixes"/> 回退别名 key。
    /// 未命中返回 null（调用方保留原值），命中返回文案。
    /// </summary>
    public static string? TryTrItem(string id, string suffix)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var translate = Translator ?? DefaultTranslate;
        foreach (var key in LocalizationKeys.Candidates(id, suffix))
        {
            var value = translate(key);
            if (!string.IsNullOrEmpty(value) && !string.Equals(value, key, StringComparison.Ordinal))
                return value;
        }
        return null;
    }

    /// <summary>同 <see cref="TryTrItem"/>，未命中时返回原始 key（保持旧行为）。</summary>
    public static string TrItem(string id, string suffix) => TryTrItem(id, suffix) ?? id + suffix;

    /// <summary>自带默认翻译字典的条目数（注入式 Translator 下为 0，仅作启动汇总参考）。</summary>
    public static int Count => _translations.Count;

    /// <summary>当前游戏语言名（自带检测，替代医疗 I18n.CurrentLanguage）。</summary>
    public static string CurrentLanguage => DetectLanguage();

    /// <summary>
    /// 捕获物品引用供语言切换时 Refresh() 重刷（替代医疗 ItemI18nRegistry.CaptureItemInfo）。
    /// </summary>
    public static void CaptureInfo(string id, CUCoreLib.Data.CustomItemInfo info) => _infos[id] = info;

    /// <summary>
    /// 安全地把物品名/描述注册到官方 LocaleRegistry。Register 本身只写字典、不触发
    /// ContentReloadSession 断言（反编译 LocaleRegistry.cs:58-83 已确认），但注册循环里
    /// 任何单次异常都不应中断其余 219 个物品，故在此统一隔离并留痕。
    /// </summary>
    public static void RegisterSafe(string id, CUCoreLib.Data.CustomItemInfo info)
    {
        try { Register(id, info); }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[WeaponLocalization] LocaleRegistry.Register for '{id}' failed: {ex.Message}");
        }
    }

    public static void Register(string id, CUCoreLib.Data.CustomItemInfo info)
    {
        _infos[id] = info;
        LocaleRegistry.Register(LocaleRegistry.LocaleCategory.Item, id, info.fullName ?? id);
        LocaleRegistry.Register(LocaleRegistry.LocaleCategory.Item, id + "dsc", info.description ?? "");
    }

    public static void Refresh()
    {
        foreach (var kv in _infos)
        {
            var name = TryTrItem(kv.Key, ".name");
            var desc = TryTrItem(kv.Key, ".desc");
            if (!string.IsNullOrEmpty(name)) kv.Value.fullName = name;
            if (!string.IsNullOrEmpty(desc)) kv.Value.description = desc;
            LocaleRegistry.Register(LocaleRegistry.LocaleCategory.Item, kv.Key, kv.Value.fullName ?? kv.Key);
            LocaleRegistry.Register(LocaleRegistry.LocaleCategory.Item, kv.Key + "dsc", kv.Value.description ?? "");
        }
    }

    /// <summary>语言切换后强制重新加载默认翻译字典。</summary>
    public static void Reload()
    {
        _lastLanguage = "";
        _translations.Clear();
        EnsureLoaded();
    }

    private static string DefaultTranslate(string key)
    {
        EnsureLoaded();
        return _translations.TryGetValue(key, out var value) ? value : key;
    }

    private static void EnsureLoaded()
    {
        var lang = DetectLanguage();
        if (lang == _lastLanguage && _translations.Count > 0) return;
        _lastLanguage = lang;
        _translations.Clear();
        if (!TryLoad(lang) && lang != FallbackLanguage)
            TryLoad(FallbackLanguage);
    }

    private static string DetectLanguage()
    {
        try
        {
            // AssemblyPublicizer 已将游戏成员公开，直接读取原生 Locale.currentLangName。
            var name = Locale.currentLangName;
            if (!string.IsNullOrEmpty(name)) return name!;
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[WeaponLocalization] language detection failed: {ex.Message}");
        }
        return FallbackLanguage;
    }

    private static bool TryLoad(string langCode)
    {
        try
        {
            var path = Path.Combine(GetPluginDir(), "Lang", langCode + ".json");
            if (!File.Exists(path)) return false;
            var json = File.ReadAllText(path);
            var dict = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
            if (dict == null) return false;
            foreach (var kv in dict)
                if (kv.Value != null) _translations[kv.Key] = kv.Value;
            return true;
        }
        catch (Exception ex)
        {
            WeaponLog.Warn($"[WeaponLocalization] failed to load lang '{langCode}': {ex.Message}");
            return false;
        }
    }

    private static string GetPluginDir()
    {
        if (string.IsNullOrEmpty(_pluginDir))
            _pluginDir = Path.GetDirectoryName(typeof(WeaponLocalization).Assembly.Location) ?? "";
        return _pluginDir;
    }
}
