// ============================================================================
// AssemblyProbe.cs —— 运行时「真实程序集」加载器。
//
// 已验证的环境事实（本机实测）：
//   * [System.Reflection.Assembly]::LoadFrom(path) 对 CUCoreLib.dll / CasualtiesMP.dll
//     会抛 0x80131515；Newtonsoft.Json.dll 强名称校验失败。
//   * [System.Reflection.Assembly]::Load(File.ReadAllBytes(path)) 可成功加载，
//     且只要注册 AssemblyResolve 预加载全部 DLL，ReflectionTypeLoadException 里
//     的「缺 Assembly-CSharp / netstandard」类解析错误就能基本消掉。
//
// 本类只做「程序集级元数据」加载，不执行任何游戏 / Unity 原生代码。
// ReflectionTypeLoadException 被容忍：记录数量、用 ex.Types 中非 null 的部分类型继续。
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace CUTarkovWeaponMod.Integration;

/// <summary>
/// 递归收集游戏 Managed / BepInEx core / plugins 下所有 DLL，全部用
/// Assembly.Load(byte[]) 预加载，建立按简单名索引的字典，并注册
/// AppDomain.AssemblyResolve 与 AssemblyLoadContext.Default.Resolving 两个解析钩子。
/// </summary>
public sealed class AssemblyProbe
{
    private readonly Dictionary<string, Assembly> _bySimpleName = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Assembly> _all = new();
    private readonly List<string> _errors = new();
    private readonly Dictionary<Assembly, Type[]> _types = new();
    private readonly Dictionary<string, List<Type>> _byFullName = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Type>> _byName = new(StringComparer.Ordinal);
    private int _loaderExceptionCount;

    /// <summary>按简单名索引（大小写不敏感）的已加载程序集，供解析钩子与 Get() 使用。</summary>
    public IReadOnlyDictionary<string, Assembly> Loaded => _bySimpleName;

    /// <summary>所有成功加载的托管程序集（含简单名重复的副本，供 FindTypes 全量枚举）。</summary>
    public IReadOnlyList<Assembly> AllAssemblies => _all;

    /// <summary>非致命加载错误（原生 DLL 等），记录但不算失败。</summary>
    public IReadOnlyList<string> Errors => _errors;

    /// <summary>ReflectionTypeLoadException.LoaderExceptions 累计数量（容忍，不算失败）。</summary>
    public int LoaderExceptionCount => _loaderExceptionCount;

    /// <summary>游戏目录：环境变量 CU_GAME_DIR 优先，缺失时回退到仓库约定路径。</summary>
    public static string GameDir()
    {
        var env = Environment.GetEnvironmentVariable("CU_GAME_DIR");
        return string.IsNullOrWhiteSpace(env)
            ? @"E:/SteamLibrary/steamapps/common/Casualties Unknown"
            : env;
    }

    public static bool TryLoad(out AssemblyProbe probe, out string? failReason)
    {
        probe = new AssemblyProbe();
        return probe.Load(out failReason);
    }

    private bool Load(out string? failReason)
    {
        failReason = null;
        string game = GameDir();
        if (!Directory.Exists(game))
        {
            failReason = $"游戏目录不存在（CU_GAME_DIR 未设置或路径无效）：{game}";
            return false;
        }

        string managed = Path.Combine(game, "CasualtiesUnknown_Data", "Managed");
        string core = Path.Combine(game, "BepInEx", "core");
        string plugins = Path.Combine(game, "BepInEx", "plugins");
        foreach (var d in new[] { managed, core, plugins })
        {
            if (!Directory.Exists(d))
            {
                failReason = $"游戏目录缺少必需子目录：{d}";
                return false;
            }
        }

        var files = new List<string>();
        files.AddRange(Directory.GetFiles(managed, "*.dll", SearchOption.TopDirectoryOnly));
        files.AddRange(Directory.GetFiles(core, "*.dll", SearchOption.TopDirectoryOnly));
        files.AddRange(Directory.GetFiles(plugins, "*.dll", SearchOption.TopDirectoryOnly));
        files.AddRange(Directory.GetFiles(plugins, "*.dll", SearchOption.AllDirectories)); // 含 Together 子目录
        files = files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var path in files)
        {
            try
            {
                // LoadFrom/强名称在这些 DLL 上会失败；Load(byte[]) 是实测可行的加载方式。
                var asm = Assembly.Load(File.ReadAllBytes(path));
                _all.Add(asm);
                var sn = asm.GetName().Name ?? Path.GetFileNameWithoutExtension(path);
                if (!_bySimpleName.ContainsKey(sn))
                    _bySimpleName[sn] = asm;
            }
            catch (Exception ex)
            {
                // opus.dll 等原生 DLL 不是托管程序集，加载失败是预期，记录但不算 FAIL。
                _errors.Add($"{Path.GetFileName(path)}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        if (_bySimpleName.Count == 0)
        {
            failReason = "未成功加载任何托管程序集（CU_GAME_DIR 是否指向正确的游戏目录？）";
            return false;
        }

        // .NET 8：AppDomain.AssemblyResolve 处理器返回 Assembly（未命中返回 null 交由默认解析）；
        //          AssemblyLoadContext.Default.Resolving 处理器返回 Assembly?。
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            string? sn = null;
            try { sn = new AssemblyName(args.Name).Name; } catch { }
            return ResolveByName(sn)!;
        };
        AssemblyLoadContext.Default.Resolving += (_, name) => ResolveByName(name.Name);

        // 缓存每个程序集的可枚举类型；ReflectionTypeLoadException 只记数量、不算失败，
        // 用 ex.Types 非 null 的部分类型继续（CasualtiesMP 因 netstandard 2.1 差异会有部分缺失）。
        foreach (var asm in _all)
        {
            Type[] types;
            try
            {
                types = asm.GetTypes();
            }
            catch (ReflectionTypeLoadException rtle)
            {
                _loaderExceptionCount += rtle.LoaderExceptions.Length;
                types = rtle.Types.OfType<Type>().ToArray();
            }
            catch (Exception ex)
            {
                _errors.Add($"GetTypes({asm.GetName().Name}): {ex.GetType().Name}: {ex.Message}");
                types = Array.Empty<Type>();
            }
            _types[asm] = types;
            foreach (var t in types)
            {
                Add(_byFullName, t.FullName ?? t.Name, t);
                Add(_byName, t.Name, t);
            }
        }

        return true;
    }

    private Assembly? ResolveByName(string? simpleName) =>
        simpleName != null && _bySimpleName.TryGetValue(simpleName, out var a) ? a : null;

    private static void Add(Dictionary<string, List<Type>> map, string key, Type t)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = new List<Type>();
            map[key] = list;
        }
        list.Add(t);
    }

    public Assembly? Get(string simpleName) =>
        simpleName != null && _bySimpleName.TryGetValue(simpleName, out var a) ? a : null;

    public int TypeCount(string simpleName) => Get(simpleName) is { } a ? TypeCount(a) : 0;

    public int TypeCount(Assembly asm) => _types.TryGetValue(asm, out var t) ? t.Length : 0;

    public IReadOnlyList<Type> TypesOf(Assembly asm) =>
        _types.TryGetValue(asm, out var t) ? t : Array.Empty<Type>();

    /// <summary>按 FullName 优先、Name 回退，在全部已加载程序集里查单个类型（优先游戏程序集）。</summary>
    public Type? FindType(string fullName)
    {
        var candidates = FindTypes(fullName);
        return candidates.Count == 0 ? null : candidates.OrderBy(Rank).First();
    }

    /// <summary>
    /// 返回全部同名候选（FullName 精确 / Name 回退 / 末段回退）。
    /// 用于「任一候选命中即算存在」，规避 using 别名、嵌套类、以及多个程序集同名类型
    /// （例如多个 Locale，其中 Assembly-CSharp.Locale 才有 GetString）导致的误判。
    /// </summary>
    public IReadOnlyList<Type> FindTypes(string token)
    {
        var result = new List<Type>();
        if (_byFullName.TryGetValue(token, out var exact)) result.AddRange(exact);
        if (_byName.TryGetValue(token, out var byName))
            foreach (var t in byName) if (!result.Contains(t)) result.Add(t);
        int dot = token.LastIndexOf('.');
        string last = dot >= 0 ? token.Substring(dot + 1) : token;
        if (last.Length > 0 && last != token && _byName.TryGetValue(last, out var byLast))
            foreach (var t in byLast) if (!result.Contains(t)) result.Add(t);
        return result;
    }

    private static int Rank(Type t)
    {
        var n = t.Assembly.GetName().Name ?? "";
        if (n == "Assembly-CSharp" || n == "CUCoreLib" || n == "CasualtiesMP"
            || n == "0Harmony" || n == "BepInEx") return 0;
        if (n.StartsWith("Unity", StringComparison.Ordinal) || n == "Newtonsoft.Json") return 1;
        if (n.StartsWith("System", StringComparison.Ordinal) || n == "mscorlib"
            || n == "netstandard" || n.StartsWith("Microsoft", StringComparison.Ordinal)
            || n.StartsWith("Mono.", StringComparison.Ordinal)) return 3;
        return 2;
    }
}
