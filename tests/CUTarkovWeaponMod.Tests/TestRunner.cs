using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CUTarkovWeaponMod.Tests;

/// <summary>
/// 从测试程序所在目录向上找仓库根：包含 CUTarkovWeaponMod/CUTarkovWeaponMod.csproj 的目录。
/// 不依赖当前工作目录、不硬编码绝对路径（照搬医疗版 RepoLayout，仅改 csproj 名）。
/// </summary>
internal static class RepoLayout
{
    public static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CUTarkovWeaponMod", "CUTarkovWeaponMod.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException(
            "Cannot locate repo root (CUTarkovWeaponMod/CUTarkovWeaponMod.csproj) from " + AppContext.BaseDirectory);
    }
}

/// <summary>
/// 生产源码的一次性快照：相对路径 -> 全文。扫描 CUTarkovWeaponMod/**/*.cs。
///
/// 与医疗版只排除 obj/bin 不同：武器 csproj 为规避 CS1525 通过 &lt;Compile Remove&gt;
/// 排除了 _review_build / _build_staging / _compat_build / _decomp* / _review_* / _tmp_* /
/// _minigame_textures / _tools 等本地审查副本目录（内含完整源码副本与 obj 生成的 .cs）。
/// 这些目录若被 SourceIndex 扫进来，会对「全库」禁止类规则造成大面积误报，故此处补齐同款排除。
/// 另外排除 tests/ 自身与 .git/；Core/ 里由脚本生成的数据文件（WeaponItemSpec.cs）也不参与规则扫描。
/// 纯逻辑 Link 编译走 csproj 的 &lt;Compile Include&gt;，与本索引互不影响。
/// </summary>
internal sealed class SourceIndex
{
    // 与 CUTarkovWeaponMod.csproj 的 <Compile Remove> 对齐的完整排除表（目录段精确匹配）。
    private static readonly string[] ExcludedDirsExact =
    {
        "obj", "bin", "tests", ".git",
        "_tools", "_minigame_textures",
        "_review_build", "_build_staging", "_compat_build", "_compat_reference",
    };

    // 通配前缀：_decomp* / _review_* / _tmp_*（含 _review_decomp_* / _tmp_qol_decomp 等）。
    private static readonly string[] ExcludedDirPrefixes =
    {
        "_decomp", "_review_", "_tmp_", "_together", "_cucl",
    };

    private readonly string _projectDir;
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);

    public SourceIndex(string root)
    {
        _projectDir = Path.Combine(root, "CUTarkovWeaponMod");
        foreach (var path in Directory.EnumerateFiles(_projectDir, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(_projectDir, path).Replace('\\', '/');
            if (IsExcluded(rel)) continue;
            // 由脚本生成的大数据表（另一子代理生成的 Core/WeaponItemSpec.cs）不参与规则扫描，
            // 避免大表内容命中全库正则造成误报；需要读它时用 ReadProjectFile（条件式用例）。
            if (rel.Equals("Core/WeaponItemSpec.cs", StringComparison.OrdinalIgnoreCase)) continue;
            _files[rel] = File.ReadAllText(path);
        }
    }

    private static bool IsExcluded(string rel)
    {
        var parts = rel.Split('/');
        for (int i = 0; i < parts.Length - 1; i++)   // 只检查目录段，不检查文件名
        {
            var seg = parts[i];
            foreach (var exact in ExcludedDirsExact)
                if (seg.Equals(exact, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var prefix in ExcludedDirPrefixes)
                if (seg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public int Count => _files.Count;
    public IEnumerable<KeyValuePair<string, string>> All => _files;

    /// <summary>读取已索引的生产 .cs（相对项目根）。</summary>
    public string Read(string relativePath)
    {
        if (!_files.TryGetValue(relativePath, out var text))
            throw new InvalidOperationException("missing production source: " + relativePath);
        return text;
    }

    /// <summary>读取项目根下的任意文件（如 csproj），不受 .cs 索引与排除规则影响。</summary>
    public string ReadProjectFile(string relativePath)
    {
        var full = Path.Combine(_projectDir, relativePath);
        if (!File.Exists(full))
            throw new InvalidOperationException("missing project file: " + relativePath);
        return File.ReadAllText(full);
    }

    public bool Has(string relativePath) => _files.ContainsKey(relativePath);
    public bool HasProjectFile(string relativePath) => File.Exists(Path.Combine(_projectDir, relativePath));

    /// <summary>去掉 // 行注释，避免静态规则被文档/历史说明文字误伤（与医疗版一致）。</summary>
    public static string CodeOnly(string content) =>
        Regex.Replace(content, @"//[^\r\n]*", "");

    /// <summary>去掉项目文件里的 &lt;!-- ... --&gt; 注释块（csproj 里含大量说明性 XML 注释）。</summary>
    public static string StripXmlComments(string content) =>
        Regex.Replace(content, @"<!--[\s\S]*?-->", "");

    /// <summary>截取 [startMarker, endMarker) 之间的源码片段（用于把规则限定到某个方法体）。</summary>
    public static string Slice(string content, string startMarker, string endMarker)
    {
        int start = content.IndexOf(startMarker, StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException("marker not found: " + startMarker);
        int end = content.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
        return end < 0 ? content.Substring(start) : content.Substring(start, end - start);
    }

    /// <summary>截取某个 class 的源码片段（照搬医疗版，保留以便扩充）。</summary>
    public static string Section(string content, string className)
    {
        int start = content.IndexOf("class " + className, StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException("class not found: " + className);
        int next = content.IndexOf("\n    internal static class ", start + 1, StringComparison.Ordinal);
        if (next < 0) next = content.IndexOf("\n    public static class ", start + 1, StringComparison.Ordinal);
        return next < 0 ? content.Substring(start) : content.Substring(start, next - start);
    }
}

internal static class Check
{
    public static void True(bool condition, string message = "condition")
    {
        if (!condition) throw new Exception("expected true: " + message);
    }

    public static void False(bool condition, string message = "condition") => True(!condition, message);

    public static void Contains(string haystack, string needle, string context = "")
    {
        if (!haystack.Contains(needle, StringComparison.Ordinal))
            throw new Exception($"expected to find '{needle}' {context}");
    }

    public static void DoesNotContain(string haystack, string needle, string context = "")
    {
        if (haystack.Contains(needle, StringComparison.Ordinal))
            throw new Exception($"unexpected '{needle}' {context}");
    }

    public static void Matches(string content, string pattern, string context = "")
    {
        if (!Regex.IsMatch(content, pattern, RegexOptions.Singleline))
            throw new Exception($"expected regex '{pattern}' {context}");
    }

    public static void DoesNotMatch(string content, string pattern, string context = "")
    {
        if (Regex.IsMatch(content, pattern, RegexOptions.Singleline))
            throw new Exception($"unexpected regex '{pattern}' {context}");
    }

    public static void Close(float expected, float actual, float tolerance, string context = "")
    {
        if (float.IsNaN(actual) || Math.Abs(expected - actual) > tolerance)
            throw new Exception($"expected {expected} +/- {tolerance}, got {actual} {context}");
    }

    public static void Equal<T>(T expected, T actual, string context = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"expected '{expected}', got '{actual}' {context}");
    }
}

internal sealed class TestRunner
{
    private readonly List<(string Name, Action Body)> _tests = new();

    public void Add(string name, Action body) => _tests.Add((name, body));

    public int RunAll()
    {
        int passed = 0;
        var failures = new List<string>();
        foreach (var (name, body) in _tests)
        {
            try
            {
                body();
                Console.WriteLine("  PASS  " + name);
                passed++;
            }
            catch (Exception ex)
            {
                Console.WriteLine("  FAIL  " + name);
                Console.WriteLine("        " + ex.Message.Replace("\n", "\n        "));
                failures.Add(name);
            }
        }

        Console.WriteLine();
        Console.WriteLine($"{passed} passed, {failures.Count} failed, {_tests.Count} total");
        if (failures.Count > 0)
        {
            Console.WriteLine("failed cases:");
            foreach (var f in failures) Console.WriteLine("  - " + f);
            return 1;
        }
        Console.WriteLine("ALL GREEN");
        return 0;
    }
}
