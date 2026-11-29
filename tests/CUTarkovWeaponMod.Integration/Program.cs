// ============================================================================
// Program.cs —— 极简手写 runner（不引入任何测试框架，不引用另一个测试项目的类型）。
// 逐条跑校验 → 输出 PASS/FAIL/SKIP + 一行证据 → 汇总 "N passed, M failed, K skipped"。
// 退出码 0 = 无 FAIL，1 = 有 FAIL（与 tests/CUTarkovWeaponMod.Tests 约定一致）。
// ============================================================================

using System;
using System.IO;

namespace CUTarkovWeaponMod.Integration;

public sealed class Runner
{
    private int _passed;
    private int _failed;
    private int _skipped;

    public void Ok(string name, string evidence)
    {
        _passed++;
        Print("PASS", name, evidence);
    }

    public void Fail(string name, string evidence)
    {
        _failed++;
        Print("FAIL", name, evidence);
    }

    public void Skip(string name, string reason)
    {
        _skipped++;
        Print("SKIP", name, reason);
    }

    private static void Print(string tag, string name, string detail) =>
        Console.WriteLine($"{tag}  {name} :: {detail}");

    public int ExitCode => _failed == 0 ? 0 : 1;
    public string Summary => $"{_passed} passed, {_failed} failed, {_skipped} skipped";
}

public static class Program
{
    public static int Main()
    {
        var runner = new Runner();
        try
        {
            Console.WriteLine("[env ] CU_GAME_DIR = " + AssemblyProbe.GameDir());
            if (!AssemblyProbe.TryLoad(out var probe, out var why))
            {
                runner.Fail("程序集预加载 / 游戏目录", why ?? "unknown");
            }
            else
            {
                Console.WriteLine($"[load] 命名程序集 {probe.Loaded.Count} 个，实际加载 {probe.AllAssemblies.Count} 个，" +
                    $"LoaderException {probe.LoaderExceptionCount} 条（容忍），加载错误 {probe.Errors.Count} 条（容忍）");
                string? root = FindSourceRoot();
                Console.WriteLine("[src ] 主项目源码根 = " + (root ?? "<未定位，源码相关校验将 SKIP>"));
                Console.WriteLine();
                Contracts.RunAll(probe, root, runner);
            }
        }
        catch (Exception ex)
        {
            // 兜底：任何未处理异常都转成一条 FAIL，保证「实际运行结束并给出汇总」。
            runner.Fail("未处理异常（runner 汇总仍输出）", ex.GetType().Name + ": " + ex.Message);
        }

        Console.WriteLine();
        Console.WriteLine(runner.Summary);
        return runner.ExitCode;
    }

    /// <summary>从 AppContext.BaseDirectory 向上查找含 Core/WeaponItemSpec.cs + Framework/ 的仓库根，不依赖 CWD。</summary>
    private static string? FindSourceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Core", "WeaponItemSpec.cs"))
                && Directory.Exists(Path.Combine(dir.FullName, "Framework")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }
}
