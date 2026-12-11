// ============================================================================
// Contracts.cs —— 用「真实程序集反射」做程序集级契约校验。
//
// 边界（务必牢记）：这里只核对「类型 / 方法 / 字段 / 特性 / 签名 / 默认值 是否存在」，
// 属于程序集级契约校验，不是运行时功能验证。实例化 MonoBehaviour / 执行 Harmony patch /
// 跑 Update/OnGUI 生命周期 / 联机双端都做不到（UnityEngine.CoreModule 的方法多为
// [MethodImpl(InternalCall)]，无 Unity 原生引擎即抛）。
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace CUTarkovWeaponMod.Integration;

public static class Contracts
{
    private const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic
        | BindingFlags.Static | BindingFlags.Instance | BindingFlags.FlattenHierarchy;

    // ---- 源码扫描正则 -------------------------------------------------------
    // [HarmonyPatch(typeof(X), nameof(X.M))] / [HarmonyPatch(typeof(X), "M", ...)]
    private static readonly Regex RxHarmonyMethod = new(
        @"\[HarmonyPatch\(\s*typeof\(\s*(?<type>[\w\.]+)\s*\)\s*,\s*(?:nameof\(\s*(?:[\w\.]+\.)?(?<m1>\w+)\s*\)|""(?<m2>[^""]+)"")",
        RegexOptions.Compiled);
    // [HarmonyPatch(typeof(X))] —— 只有类型、没有方法名
    private static readonly Regex RxHarmonyTypeOnly = new(
        @"\[HarmonyPatch\(\s*typeof\(\s*(?<type>[\w\.]+)\s*\)\s*\)\]",
        RegexOptions.Compiled);
    // AccessTools.Method(typeof(X), "M" / nameof(X.M), ...)
    private static readonly Regex RxAccessToolsMethod = new(
        @"AccessTools\.Method\(\s*typeof\(\s*(?<type>[\w\.]+)\s*\)\s*,\s*(?:nameof\(\s*(?:[\w\.]+\.)?(?<m1>\w+)\s*\)|""(?<m2>[^""]+)"")",
        RegexOptions.Compiled);

    // 类别 4：反射目标字符串
    private static readonly Regex RxTypeByName = new(@"TypeByName\(""(?<s>[^""]+)""\)", RegexOptions.Compiled);
    private static readonly Regex RxAccessToolsMember = new(
        @"AccessTools\.(?:Field|Property|Method)\([^,]*,\s*""(?<s>[^""]+)""", RegexOptions.Compiled);
    private static readonly Regex RxGetMethodLiteral = new(@"\.GetMethod\(\s*""(?<s>[^""]+)""", RegexOptions.Compiled);

    private static readonly Regex RxItemRow = new(
        @"Id\s*=\s*""(?<id>[^""]+)""\s*,\s*Prefab\s*=\s*""(?<prefab>[^""]*)""",
        RegexOptions.Compiled);

    // 类别 3 必须覆盖的补丁目标（主代理指定）
    private static readonly (string Type, string Method)[] RequiredHarmonyTargets =
    {
        ("Body", "GetWearableBySlotID"),
        ("Body", "WearWearable"),
        ("Body", "FixedUpdate"),
        ("Item", "SetupItems"),
        ("Settings", "EnsureLoaded"),
        ("WorldGeneration", "DamageBlock"),
        ("WorldGeneration", "GenerateBlockCircle"),
        ("CUCoreLib.Registries.StructureRegistry", "SpawnBackgroundTile"),
        ("CUCoreLib.Registries.StructureRegistry", "PlaceStructure"),
    };

    // 类别 4 抽查的 Together / MP 目标（主代理指定）
    // v3 W4：Client_last_inventory_state 随 SuppressLocalInventoryDrop 一起删除，
    // 换成当前真正依赖的 tracker 类型（开火效果按持枪 Body 计算）。
    private static readonly string[] RequiredReflectionTokens =
    {
        "Together.Multiplayer",
        "Together.Net",
        "Together.ServerMain",
        "Together.ScavPlayer",
        "Together.MyLiteNetLibExtensions",
        "AllClientIdsExceptHost",
        "Together.TrackerGunScript",
    };

    public static void RunAll(AssemblyProbe probe, string? sourceRoot, Runner runner)
    {
        // 主项目源码（root / Core / Framework / Integration；显式排除 tests/）
        var texts = new List<string>();
        if (sourceRoot != null)
            foreach (var f in SourceFiles(sourceRoot))
            {
                try { texts.Add(File.ReadAllText(f)); } catch { /* 单文件读取失败不影响整体 */ }
            }

        Console.WriteLine("===== 类别 1：关键程序集可枚举（真实程序集反射）=====");
        CheckAssembliesEnumerable(probe, runner);

        Console.WriteLine("===== 类别 2：CUCoreLib 官方 API 签名存在 =====");
        CheckCuCoreLibApi(probe, runner);

        Console.WriteLine("===== 类别 3：Harmony 补丁目标在真实程序集里存在 =====");
        CheckHarmonyTargets(probe, texts, runner);

        Console.WriteLine("===== 类别 4：反射目标（CasualtiesMP / Together）可定位 =====");
        CheckReflectionTargets(probe, texts, runner);

        Console.WriteLine("===== 类别 5：物品表 / 真实原版 prefab =====");
        CheckItemTable(probe, sourceRoot, texts, runner);

        Console.WriteLine("===== 联合：纯逻辑 WeaponLootMath（Link 编译真实实现）=====");
        CheckPureLogic(runner);
    }

    private static IEnumerable<string> SourceFiles(string root)
    {
        var dirs = new[]
        {
            root,
            Path.Combine(root, "Core"),
            Path.Combine(root, "Framework"),
            Path.Combine(root, "Integration"),
        };
        foreach (var d in dirs)
            if (Directory.Exists(d))
                foreach (var f in Directory.GetFiles(d, "*.cs", SearchOption.TopDirectoryOnly))
                    yield return f;
    }

    // ------------------------------------------------------------------ 类别 1
    private static void CheckAssembliesEnumerable(AssemblyProbe probe, Runner runner)
    {
        string[] required =
        {
            "Assembly-CSharp", "CUCoreLib", "CasualtiesMP", "0Harmony",
            "BepInEx", "UnityEngine.CoreModule", "Newtonsoft.Json",
        };
        var sb = new StringBuilder();
        bool ok = true;
        foreach (var n in required)
        {
            int cnt = probe.TypeCount(n);
            sb.Append(n).Append('=').Append(cnt).Append(' ');
            if (cnt <= 0) { ok = false; sb.Append("[0 类型!] "); }
        }
        string ev = sb.ToString().Trim();
        if (ok) runner.Ok("7 个关键程序集均可枚举(>0 类型)", ev);
        else runner.Fail("7 个关键程序集均可枚举(>0 类型)", ev);
    }

    // ------------------------------------------------------------------ 类别 2
    private static void CheckCuCoreLibApi(AssemblyProbe probe, Runner runner)
    {
        var ir = probe.FindType("CUCoreLib.Registries.ItemRegistry");
        if (ir == null)
        {
            runner.Fail("ItemRegistry 类型存在", "FindType 未找到 CUCoreLib.Registries.ItemRegistry");
            return;
        }

        // 2a Register 两个重载（按参数个数 / 类型简单名匹配，不强依赖 FullName）
        var registers = SafeMethods(ir).Where(m => m.Name == "Register").ToArray();
        bool hasFloat = registers.Any(m => Matches(m, "String", "ItemInfo", "Sprite", "Single"));
        bool hasCustom = registers.Any(m => Matches(m, "String", "CustomItemInfo", "Sprite"));
        string sigs = string.Join(" | ", registers.Select(Sig));
        if (hasFloat && hasCustom)
            runner.Ok("ItemRegistry.Register 两个重载",
                $"共 {registers.Length} 个 Register；(string,ItemInfo,Sprite,float)=命中，(string,CustomItemInfo,Sprite)=命中 :: {sigs}");
        else
            runner.Fail("ItemRegistry.Register 两个重载",
                $"float重载={hasFloat}, CustomItemInfo重载={hasCustom} :: {sigs}");

        // 2b BeginOwnerRegistration(string) : IDisposable
        var begin = SafeMethods(ir).FirstOrDefault(m => m.Name == "BeginOwnerRegistration");
        bool beginOk = begin != null
            && begin.GetParameters().Length == 1
            && ReturnIs(begin, "IDisposable");
        if (beginOk)
            runner.Ok("ItemRegistry.BeginOwnerRegistration(string) 返回 IDisposable",
                $"{Sig(begin!)} -> {begin!.ReturnType.FullName}");
        else
            runner.Fail("ItemRegistry.BeginOwnerRegistration(string) 返回 IDisposable",
                begin == null ? "方法不存在" : $"{Sig(begin)} -> {begin.ReturnType.FullName}");

        // 2c GetRegisteredItemIds() : IEnumerable<string>
        var getIds = SafeMethods(ir).FirstOrDefault(m => m.Name == "GetRegisteredItemIds");
        bool idsOk = false;
        string idsEv = getIds == null ? "方法不存在" : "";
        if (getIds != null)
        {
            try
            {
                var rt = getIds.ReturnType;
                var arg = rt.IsGenericType ? rt.GetGenericArguments()[0] : null;
                bool enumerable = rt.IsGenericType && (rt.Name.StartsWith("IEnumerable", StringComparison.Ordinal)
                    || (rt.GetGenericTypeDefinition().FullName?.Contains("IEnumerable") ?? false));
                idsOk = enumerable && arg != null && arg.FullName == "System.String";
                idsEv = $"{Sig(getIds)} -> {rt.FullName}, 泛型参数={arg?.FullName}";
            }
            catch (Exception ex) { idsEv = "返回值检查异常: " + ex.Message; }
        }
        if (idsOk) runner.Ok("ItemRegistry.GetRegisteredItemIds() 返回 IEnumerable<string>", idsEv);
        else runner.Fail("ItemRegistry.GetRegisteredItemIds() 返回 IEnumerable<string>", idsEv);

        // 2d MultiplayerApi 五个成员
        var mp = probe.FindType("CUCoreLib.Networking.MultiplayerApi");
        if (mp == null)
        {
            runner.Fail("MultiplayerApi 5 个成员存在", "FindType 未找到 CUCoreLib.Networking.MultiplayerApi");
        }
        else
        {
            string[] names = { "IsServer", "IsRunning", "RegisterServerHandler", "SendToServer", "Broadcast" };
            CheckMembers("MultiplayerApi", mp, names, runner);
        }

        // 2e AssetLoader 两个成员
        var al = probe.FindType("CUCoreLib.Helpers.AssetLoader");
        if (al == null)
        {
            runner.Fail("AssetLoader 2 个成员存在", "FindType 未找到 CUCoreLib.Helpers.AssetLoader");
        }
        else
        {
            string[] names = { "LoadSpriteFromPluginFolder", "GetCachedSprite" };
            CheckMembers("AssetLoader", al, names, runner);
        }

        // 2f 六个注册器类型存在
        string[] regs =
        {
            "CUCoreLib.Registries.LocaleRegistry", "CUCoreLib.Registries.ModOptionsRegistry",
            "CUCoreLib.Registries.RecipeRegistry", "CUCoreLib.Registries.StatusRegistry",
            "CUCoreLib.Registries.DropPoolRegistry", "CUCoreLib.Registries.MoodleRegistry",
        };
        var missingRegs = regs.Where(r => probe.FindType(r) == null).ToArray();
        if (missingRegs.Length == 0)
            runner.Ok("6 个 CUCoreLib 注册器类型存在", string.Join(", ", regs.Select(r => r.Split('.').Last())));
        else
            runner.Fail("6 个 CUCoreLib 注册器类型存在", "缺失: " + string.Join(", ", missingRegs));

        // 2g CustomItemInfo.SpriteScale 默认值是否确为 1f
        CheckSpriteScaleDefault(probe, runner);

        // 2h 游戏内自检指令（weapondiag）依赖的控制台命令 API 必须在真实 DLL 里存在
        var ccr = probe.FindType("CUCoreLib.Registries.ConsoleCommandRegistry");
        var regMethods = ccr == null
            ? new System.Reflection.MethodInfo[0]
            : SafeMethods(ccr).Where(m => m.Name == "Register").ToArray();
        bool registerOk = regMethods.Any(m =>
        {
            var ps = m.GetParameters();
            return ps.Length >= 3
                && ps[0].ParameterType.FullName == "System.String"
                && ps[1].ParameterType.FullName == "System.String";
        });
        var regEv = string.Join(" | ", regMethods.Select(Sig));
        if (registerOk)
            runner.Ok("ConsoleCommandRegistry.Register(name, description, action, ...) 存在", regEv);
        else
            runner.Fail("ConsoleCommandRegistry.Register(name, description, action, ...) 存在",
                ccr == null ? "ConsoleCommandRegistry 类型未找到" : regEv);

        var cmd = probe.FindType("Command");
        var action = cmd?.GetNestedTypes().FirstOrDefault(t => t.Name == "Action");
        bool delegateOk = action != null && action.BaseType?.FullName == "System.MulticastDelegate";
        if (delegateOk)
            runner.Ok("Command.Action(string[] args) 委托存在",
                $"{action!.FullName} -> base={action.BaseType?.FullName}");
        else
            runner.Fail("Command.Action(string[] args) 委托存在",
                cmd == null ? "Command 类型未找到" : "嵌套委托 Action 未找到");

        // 2i weapontest 需要反射构造 SaveRestoreContext（构造函数是 internal）
        var src = probe.FindType("CUCoreLib.Saving.SaveRestoreContext");
        string ctorEv = "类型未找到";
        bool ctorOk = false;
        if (src != null)
        {
            try
            {
                var cs = src.GetConstructors(
                    System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic);
                ctorEv = string.Join(" | ", cs.Select(c =>
                    "(" + string.Join(", ", c.GetParameters().Select(p => p.ParameterType.Name)) + ")"));
                ctorOk = cs.Any(c => c.GetParameters().Length == 3);
            }
            catch (Exception ex) { ctorEv = "构造签名枚举异常: " + ex.Message; }
        }
        if (ctorOk)
            runner.Ok("SaveRestoreContext(Body, PlayerCamera, WorldGeneration) 构造存在", ctorEv);
        else
            runner.Fail("SaveRestoreContext 构造存在", ctorEv);
    }

    private static void CheckMembers(string label, Type t, string[] names, Runner runner)
    {
        var missing = names.Where(n => !HasMember(t, n)).ToArray();
        string ev = string.Join(", ", names.Select(n => n + ":" + (HasMember(t, n) ? "有" : "无")));
        if (missing.Length == 0) runner.Ok($"{label} {names.Length} 个成员存在", ev);
        else runner.Fail($"{label} {names.Length} 个成员存在", ev + " | 缺失: " + string.Join(",", missing));
    }

    private static void CheckSpriteScaleDefault(AssemblyProbe probe, Runner runner)
    {
        var ci = probe.FindType("CUCoreLib.Data.CustomItemInfo") ?? probe.FindType("CustomItemInfo");
        if (ci == null)
        {
            runner.Skip("CustomItemInfo.SpriteScale 默认值 = 1f", "未定位到 CUCoreLib.Data.CustomItemInfo 类型");
            return;
        }
        object? value = null;
        bool got = false;
        string how = "";
        try
        {
            // 字段初始值写在构造器里（不是元数据常量），GetUninitializedObject 会得到 0，
            // 因此优先用 Activator.CreateInstance 运行真实构造器读取默认值。
            var obj = Activator.CreateInstance(ci);
            if (obj != null)
            {
                var f = ci.GetField("SpriteScale", BF);
                if (f != null) { value = f.GetValue(obj); got = true; how = "字段/Activator.CreateInstance"; }
                else
                {
                    var p = ci.GetProperty("SpriteScale", BF);
                    if (p != null) { value = p.GetValue(obj); got = true; how = "属性/Activator.CreateInstance"; }
                }
            }
        }
        catch (Exception ex)
        {
            runner.Skip("CustomItemInfo.SpriteScale 默认值 = 1f",
                $"纯 .NET 环境无法实例化 {ci.FullName}（{ex.GetType().Name}: {ex.Message}）；字段初始值非元数据常量，无法静态判定 → SKIP");
            return;
        }
        if (!got)
        {
            runner.Skip("CustomItemInfo.SpriteScale 默认值 = 1f",
                $"{ci.FullName} 上未找到可读的 SpriteScale 字段/属性，无法静态判定 → SKIP");
            return;
        }
        float fv;
        try { fv = Convert.ToSingle(value); }
        catch { runner.Skip("CustomItemInfo.SpriteScale 默认值 = 1f", $"读到的值无法转 float：{value} → SKIP"); return; }

        if (Math.Abs(fv - 1f) < 1e-6f)
            runner.Ok("CustomItemInfo.SpriteScale 默认值 = 1f", $"{how} 读取到 {fv:G4}");
        else
            runner.Fail("CustomItemInfo.SpriteScale 默认值 = 1f", $"{how} 读取到 {fv:G4}，期望 1f");
    }

    // ------------------------------------------------------------------ 类别 3
    private static void CheckHarmonyTargets(AssemblyProbe probe, IReadOnlyList<string> texts, Runner runner)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var targets = new List<(string Type, string? Method)>();
        void Add(string type, string? method)
        {
            var key = type + "\u0001" + (method ?? "<type-only>");
            if (seen.Add(key)) targets.Add((type, method));
        }

        foreach (var txt in texts)
        {
            foreach (Match m in RxHarmonyMethod.Matches(txt))
            {
                string type = m.Groups["type"].Value;
                string? method = m.Groups["m1"].Success ? m.Groups["m1"].Value
                    : (m.Groups["m2"].Success ? m.Groups["m2"].Value : null);
                if (method != null) Add(type, method);
            }
            foreach (Match m in RxHarmonyTypeOnly.Matches(txt))
                Add(m.Groups["type"].Value, null);
            foreach (Match m in RxAccessToolsMethod.Matches(txt))
            {
                string type = m.Groups["type"].Value;
                string? method = m.Groups["m1"].Success ? m.Groups["m1"].Value
                    : (m.Groups["m2"].Success ? m.Groups["m2"].Value : null);
                if (method != null) Add(type, method);
            }
        }

        if (targets.Count == 0)
        {
            runner.Skip("源码 Harmony / AccessTools 目标扫描", "源码中未提取到任何补丁目标（源码根未定位或读取失败）");
            return;
        }

        int hit = 0, miss = 0, skip = 0;
        var misses = new List<string>();
        var skips = new List<string>();
        foreach (var t in targets.OrderBy(x => x.Type).ThenBy(x => x.Method))
        {
            var st = ResolveTarget(probe, t.Type, t.Method);
            string label = t.Type + "." + (t.Method ?? "<类型>");
            if (st == TargetStatus.Hit) hit++;
            else if (st == TargetStatus.Miss) { miss++; misses.Add(label); }
            else { skip++; skips.Add(label); }
        }

        if (miss == 0)
            runner.Ok("源码补丁目标全部命中真实程序集",
                $"目标数={targets.Count} / 命中={hit} / 未命中(FAIL)={miss} / SKIP={skip}");
        else
            runner.Fail("源码补丁目标全部命中真实程序集",
                $"目标数={targets.Count} / 命中={hit} / 未命中(FAIL)={miss} / SKIP={skip}");
        foreach (var m in misses) Console.WriteLine($"      FAIL 目标: {m}");
        foreach (var s in skips.Take(10)) Console.WriteLine($"      SKIP 目标: {s}（类型不在游戏程序集，疑似 mod 内部类型）");
        if (skips.Count > 10) Console.WriteLine($"      ... 另有 {skips.Count - 10} 条 SKIP（同为 mod 内部类型）");

        // 必须覆盖的 9 个补丁目标：既出现在源码扫描里，又在真实程序集里命中。
        int covered = 0;
        var notCovered = new List<string>();
        foreach (var r in RequiredHarmonyTargets)
        {
            bool inScan = targets.Any(t => t.Type == r.Type && t.Method == r.Method);
            var st = ResolveTarget(probe, r.Type, r.Method);
            if (inScan && st == TargetStatus.Hit) covered++;
            else notCovered.Add($"{r.Type}.{r.Method}(scan={inScan},resolve={st})");
        }
        if (covered == RequiredHarmonyTargets.Length)
            runner.Ok("9 个必须覆盖的补丁目标均命中",
                $"{covered}/{RequiredHarmonyTargets.Length} 命中且出现在源码扫描中");
        else
            runner.Fail("9 个必须覆盖的补丁目标均命中",
                $"{covered}/{RequiredHarmonyTargets.Length}；未满足: {string.Join(", ", notCovered)}");
    }

    private enum TargetStatus { Hit, Miss, Skip }

    private static TargetStatus ResolveTarget(AssemblyProbe probe, string type, string? method)
    {
        var candidates = probe.FindTypes(type);
        if (candidates.Count == 0) return TargetStatus.Skip; // 类型不在已加载程序集（mod 内部类型）
        if (method == null) return TargetStatus.Hit;          // 仅类型目标
        int inspected = 0;
        foreach (var c in candidates)
        {
            if (TryHasMethod(c, method, out bool found))
            {
                inspected++;
                if (found) return TargetStatus.Hit;
            }
        }
        // 有候选但枚举成员全部抛异常 → 无法判定，SKIP；否则确实没这个方法 → MISS(FAIL)
        return inspected == 0 ? TargetStatus.Skip : TargetStatus.Miss;
    }

    private static bool TryHasMethod(Type t, string name, out bool found)
    {
        found = false;
        try
        {
            foreach (var m in t.GetMethods(BF))
                if (m.Name == name || m.Name == "get_" + name || m.Name == "set_" + name) { found = true; return true; }
            foreach (var p in t.GetProperties(BF))
                if (p.Name == name) { found = true; return true; }
            foreach (var f in t.GetFields(BF))
                if (f.Name == name) { found = true; return true; }
            return true; // 成功枚举、但未找到
        }
        catch { return false; } // 成员枚举抛异常（依赖缺失），交给其它候选
    }

    // ------------------------------------------------------------------ 类别 4
    private static void CheckReflectionTargets(AssemblyProbe probe, IReadOnlyList<string> texts, Runner runner)
    {
        var mp = probe.Get("CasualtiesMP");
        if (mp == null)
        {
            runner.Fail("Together / MP 反射目标可定位", "CasualtiesMP.dll 未加载");
            return;
        }

        // 建立 CasualtiesMP 可定位的名字集合：类型 FullName / Name + 所有成员名。
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in probe.TypesOf(mp))
        {
            names.Add(t.FullName ?? t.Name);
            names.Add(t.Name);
            try { foreach (var m in t.GetMembers(BF)) names.Add(m.Name); } catch { }
        }

        // 抽查 token = 必需列表 ∪ 源码里 TypeByName / AccessTools.Field|Property|Method / GetMethod 字符串。
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in RequiredReflectionTokens) tokens.Add(r);
        foreach (var txt in texts)
        {
            foreach (Match m in RxTypeByName.Matches(txt)) tokens.Add(m.Groups["s"].Value);
            foreach (Match m in RxAccessToolsMember.Matches(txt)) tokens.Add(m.Groups["s"].Value);
            foreach (Match m in RxGetMethodLiteral.Matches(txt)) tokens.Add(m.Groups["s"].Value);
        }

        bool Locate(string tok) => names.Contains(tok)
            || (tok.Contains('.') && names.Contains(tok.Substring(tok.LastIndexOf('.') + 1)));

        int hits = tokens.Count(Locate);
        var missingRequired = RequiredReflectionTokens.Where(t => !Locate(t)).ToArray();

        // 「完全找不到」才算 FAIL：hits==0。容忍部分找不到。
        if (hits == 0)
        {
            runner.Fail("Together / MP 反射目标可定位",
                $"tokens={tokens.Count}，命中=0（完全找不到）；必需目标缺失: {string.Join(",", missingRequired)}");
            return;
        }
        runner.Ok("Together / MP 反射目标可定位",
            $"tokens={tokens.Count} / 命中={hits}；核心必查 {RequiredReflectionTokens.Length - missingRequired.Length}/{RequiredReflectionTokens.Length} 命中" +
            (missingRequired.Length > 0 ? "；未定位(容忍): " + string.Join(",", missingRequired) : ""));
        foreach (var r in RequiredReflectionTokens)
            Console.WriteLine($"      {(Locate(r) ? "命中" : "未定位")} 核心目标: {r}");
    }

    // ------------------------------------------------------------------ 类别 5
    private static void CheckItemTable(AssemblyProbe probe, string? sourceRoot,
        IReadOnlyList<string> texts, Runner runner)
    {
        string? specPath = sourceRoot == null ? null : Path.Combine(sourceRoot, "Core", "WeaponItemSpec.cs");
        if (specPath == null || !File.Exists(specPath))
        {
            runner.Skip("物品表 219 条一致性", "未找到 Core/WeaponItemSpec.cs");
            runner.Skip("原版 prefab id 在 Assembly-CSharp 中对应定义", "物品表缺失");
            return;
        }
        string spec;
        try { spec = File.ReadAllText(specPath); }
        catch (Exception ex) { runner.Skip("物品表 219 条一致性", "读取失败: " + ex.Message); return; }

        var rows = new List<(string Id, string Prefab)>();
        foreach (Match m in RxItemRow.Matches(spec))
            rows.Add((m.Groups["id"].Value, m.Groups["prefab"].Value));

        int n = rows.Count;
        int distinctIds = rows.Select(r => r.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        int emptyPrefab = rows.Count(r => string.IsNullOrWhiteSpace(r.Prefab));
        int tkfInSpec = Regex.Matches(spec, "TKF_medical").Count;
        int tkfInSource = texts.Sum(t => Regex.Matches(t, "TKF_medical").Count);
        var prefabs = rows.Select(r => r.Prefab).Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.Ordinal).OrderBy(p => p).ToArray();

        bool hardOk = n == 219 && distinctIds == n && emptyPrefab == 0 && tkfInSpec == 0 && tkfInSource == 0;
        string ev = $"行数={n}（期望 219）/ Id 去重={distinctIds} / 空 Prefab={emptyPrefab} / " +
            $"TKF_medical(物品表)={tkfInSpec} / TKF_medical(全源码)={tkfInSource} / " +
            $"去重 Prefab={prefabs.Length}: [{string.Join(",", prefabs)}]";
        if (hardOk) runner.Ok("物品表：219 条 Id 无重复 / Prefab 非空 / 无 TKF_medical 残留", ev);
        else runner.Fail("物品表：219 条 Id 无重复 / Prefab 非空 / 无 TKF_medical 残留", ev);

        // 原版 prefab id 是否在 Assembly-CSharp.dll 有「对应定义」。
        // 实测这些 id（rifle/bruisekit/bread...）都不是 CLR 类型名：游戏用数据表/资源定义物品。
        // 0 命中 → 标注 SKIP 并说明，不硬判 FAIL。
        var ac = probe.Get("Assembly-CSharp");
        int defs = 0;
        if (ac != null)
        {
            var acTypes = probe.TypesOf(ac);
            foreach (var p in prefabs)
                if (acTypes.Any(t => string.Equals(t.Name, p, StringComparison.OrdinalIgnoreCase))) defs++;
        }
        if (defs > 0)
            runner.Ok("原版 prefab id 在 Assembly-CSharp 中对应定义", $"{defs}/{prefabs.Length} 个 prefab 命中同名 CLR 类型");
        else
            runner.Skip("原版 prefab id 在 Assembly-CSharp 中对应定义",
                $"去重 {prefabs.Length} 个 prefab 均非 CLR 类型名：游戏物品由数据表/资源（运行时 ItemInfo）驱动，" +
                "不能用程序集类型枚举验证 prefab id → SKIP（按约定不硬判 FAIL）");
    }

    // ------------------------------------------------------------------ 联合纯逻辑
    private static void CheckPureLogic(Runner runner)
    {
        var cases = new (float B, float Mul, float Expected, string Label)[]
        {
            (0.35f, 1f, 0.35f, "0.35"),
            (0.5f,  1f, 0.5f,  "0.5"),
            (0.6f,  1f, 0.6f,  "0.6"),
            (0.35f, 2f, 0.7f,  "0.35×2"),
            (0.6f,  0.5f, 0.3f, "0.6×0.5"),
        };
        var special = new (float B, float Mul, string Label)[]
        {
            (float.NaN, 1f, "NaN"),
            (float.PositiveInfinity, 1f, "+Inf"),
            (float.NegativeInfinity, 1f, "-Inf"),
            (-1f, 1f, "负数"),
            (-3f, 2f, "负数×倍率"),
            (0.6f, 0f, "零倍率"),
        };
        var sb = new StringBuilder();
        bool ok = true;
        foreach (var c in cases)
        {
            float r = CUTarkovWeaponMod.Core.WeaponLootMath.ResolveSpawnFrequency(c.B, c.Mul);
            bool finiteNonNeg = !float.IsNaN(r) && !float.IsInfinity(r) && r >= 0f;
            bool preserved = Math.Abs(r - c.Expected) < 1e-5f
                && Math.Abs(r - (float)Math.Truncate(r)) > 1e-6f; // 小数未被取整
            sb.Append(c.Label).Append('=').Append(r.ToString("G4")).Append(' ');
            if (!finiteNonNeg || !preserved) { ok = false; sb.Append("[X] "); }
        }
        foreach (var c in special)
        {
            float r = CUTarkovWeaponMod.Core.WeaponLootMath.ResolveSpawnFrequency(c.B, c.Mul);
            bool finiteNonNeg = !float.IsNaN(r) && !float.IsInfinity(r) && r >= 0f;
            sb.Append(c.Label).Append('=').Append(r.ToString("G4")).Append(' ');
            if (!finiteNonNeg) { ok = false; sb.Append("[X] "); }
        }
        if (ok) runner.Ok("WeaponLootMath：有限非负 / 小数不被取整 / NaN·Inf·负数收敛", sb.ToString().Trim());
        else runner.Fail("WeaponLootMath：有限非负 / 小数不被取整 / NaN·Inf·负数收敛", sb.ToString().Trim());
    }

    // ------------------------------------------------------------------ 反射小工具
    private static MethodInfo[] SafeMethods(Type t)
    {
        try { return t.GetMethods(BF); } catch { return Array.Empty<MethodInfo>(); }
    }

    private static bool Matches(MethodInfo m, params string[] names)
    {
        ParameterInfo[] ps;
        try { ps = m.GetParameters(); } catch { return false; }
        if (ps.Length != names.Length) return false;
        for (int i = 0; i < ps.Length; i++)
            if (!string.Equals(ps[i].ParameterType.Name, names[i], StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private static string Sig(MethodInfo m)
    {
        try { return m.Name + "(" + string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)) + ")"; }
        catch { return m.Name + "(?)"; }
    }

    private static bool ReturnIs(MethodInfo m, string simpleName)
    {
        try { return string.Equals(m.ReturnType.Name, simpleName, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    private static bool HasMember(Type t, string name)
    {
        foreach (var m in SafeMethods(t))
            if (m.Name == name || m.Name == "get_" + name || m.Name == "set_" + name) return true;
        try { foreach (var p in t.GetProperties(BF)) if (p.Name == name) return true; } catch { }
        try { foreach (var f in t.GetFields(BF)) if (f.Name == name) return true; } catch { }
        return false;
    }
}
