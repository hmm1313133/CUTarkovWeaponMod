// 移植自 CUTarkovMedicalMod/Core/MedicalDiagnostics.cs（医疗 mod v0.5.0）。
// 改写：类名 WeaponDiagnostics；删除硬编码 MedicalItems.All / MedicalUseAttribute /
// MedicalEffectAttribute / MedicalUseKind / MedicalExecution 的 Validate 内容，
// 改成通用的「空 catch 检查 + issues 汇总」自检；
// 保留 Initialize/AddIssue/Validate/ReportPatches/ReportStartup 约定签名、SafeTypes、_issues 累积。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// 启动自检：把「静态可验证」的事实一次性打成汇总日志，替代过去空 catch
/// 造成的静默降级。失败项只告警、不阻断加载。Core 通用版不引用任何领域物品表。
/// </summary>
public static class WeaponDiagnostics
{
    private static ManualLogSource _log = null!;
    private static readonly List<string> _issues = new();

    public static void Initialize(ManualLogSource log)
    {
        _log = log;
        // 顺带注入全局 WeaponLog，使其它 Core 文件在 Plugin.cs 未定稿时也能正常输出日志。
        WeaponLog.Source = log;
        _issues.Clear();
    }

    public static IReadOnlyList<string> Issues => _issues;

    /// <summary>
    /// 通用自检：安全枚举本程序集类型，并把单一物品表的一致性结果汇入 issues。
    /// 不清空 issues —— 之前 Run(stage,...) 阶段累积的失败项必须保留到启动汇总。
    /// 只校验权威数据（Id / Prefab），不触碰 Tags/Weight/Value 等推断玩法数值。
    /// </summary>
    public static void Validate()
    {
        try
        {
            var asm = typeof(WeaponDiagnostics).Assembly;
            foreach (var _ in SafeTypes(asm)) { /* 触发一次类型枚举，异常一律静默降级 */ }
            foreach (var issue in WeaponCatalogConsistency.Validate())
                Issue(issue);
        }
        catch (Exception ex)
        {
            // 空 catch：自检失败不阻断加载。
            // 禁止空 catch，失败必须留痕。
            WeaponLog.Source?.LogDebug($"[WeaponDiagnostics] Validate ignored: {ex.Message}");
        }
    }

    /// <summary>安全枚举程序集类型；ReflectionTypeLoadException 时回退到已成功加载的类型。</summary>
    public static IEnumerable<Type> SafeTypes(Assembly asm)
    {
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray()!; }
        return types.Where(t => t != null);
    }

    public static void AddIssue(string text) => Issue(text);

    private static void Issue(string text)
    {
        _issues.Add(text);
        _log?.LogWarning($"[WeaponDiagnostics] {text}");
    }

    /// <summary>补丁安装汇总（由 Plugin.PatchAllIsolated 调用）。</summary>
    public static void ReportPatches(IReadOnlyList<string> applied, IReadOnlyList<string> failed)
    {
        _log?.LogInfo($"[WeaponDiagnostics] Harmony patches: {applied.Count} installed, {failed.Count} failed.");
        if (failed.Count > 0)
            _log?.LogWarning($"[WeaponDiagnostics] failed patch classes: {string.Join(", ", failed)}");
    }

    /// <summary>启动汇总：版本 / 注册数 / 多人状态 / issues 集中在这一条日志里。</summary>
    public static void ReportStartup(int items, int liquids, int recipes, int locales)
    {
        _log?.LogInfo("===== CUTarkovWeaponMod startup report =====");
        _log?.LogInfo("  runtime   : net48 / CUCoreLib 1.1 / BepInEx 5.x");
        _log?.LogInfo($"  registered: items={items}, liquids={liquids}, recipes={recipes}, locales={locales}");
        _log?.LogInfo($"  multiplayer: available={WeaponExecution.IsAvailable}, " +
                      $"running={WeaponExecution.IsRunning}, authority={WeaponExecution.IsAuthority}, " +
                      $"session={WeaponExecution.SessionId}");
        _log?.LogInfo($"  issues    : {_issues.Count}");
        foreach (var i in _issues) _log?.LogWarning($"    - {i}");
        _log?.LogInfo("===== end startup report =====");
    }
}
