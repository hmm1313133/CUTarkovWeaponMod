// 新建：Core 全局空安全日志入口。移植自医疗 mod 各 Core 文件对 Plugin.Log 的直接引用；
// 主代理的 Plugin.cs 尚未定稿，故 Core 一律改用本类，禁止引用 Plugin.Log。
using BepInEx.Logging;

namespace CUTarkovWeaponMod.Core;

/// <summary>
/// Core 专用日志门面。Source 由启动引导（如 Plugin.cs / WeaponDiagnostics.Initialize）注入；
/// 未注入时所有调用经 ?. 静默丢弃，不抛异常。
/// </summary>
internal static class WeaponLog
{
    public static ManualLogSource? Source;

    public static void Info(string msg) => Source?.LogInfo(msg);
    public static void Warn(string msg) => Source?.LogWarning(msg);
    public static void Error(string msg) => Source?.LogError(msg);
}
