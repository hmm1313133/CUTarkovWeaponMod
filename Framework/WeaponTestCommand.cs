// ============================================================================
// WeaponTestCommand.cs —— 游戏内交互触发指令（有副作用）
//
// 与只读的 WeaponDiagCommand 不同，这组指令主动触发「必须靠玩家动作才会跑到」的代码路径：
// 生成自定义物品（配置器全链路）、上报多人同步消息、装配件/抑制本地掉落、
// 存档 Capture/Restore、键位注册重试、地堡二次 Register。
//
// 副作用（明确告知用户，建议在测试世界/测试存档里使用）：
//   - 地面上会多出 1~20 个自定义物品；
//   - 会向服务器发 1 条 t=bb 的测试消息（bid=weapontest）；
//   - 会二次调用三个地堡的 Register()（已按子项幂等）；
//   - Restore 会改动刚生成那一个 Item 的运行时字段，不影响存档文件。
//
// 每组独立 try/catch；批量生成上限 20；结果打 BepInEx 日志与游戏控制台，并落盘报告。
// ============================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CUCoreLib.Registries;
using CUCoreLib.Saving;
using CUTarkovMedicalMod.Framework;
using HarmonyLib;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Integration;
using Newtonsoft.Json;
using UnityEngine;

namespace CUTarkovWeaponMod.Framework;

/// <summary>
/// 用法（游戏内控制台）：
///   weapontest help                      列出全部用例及副作用说明
///   weapontest spawn [id]                生成 1 个自定义物品（默认 akm）
///   weapontest spawnall [n]              批量生成前 n 个（1..20，默认 10）
///   weapontest sync                      触发同步通道 + 发 1 条测试消息
///   weapontest attach                    生成枪+弹匣，触发装配件/本地掉落抑制链
///   weapontest ammo                      生成枪 + 预装满的弹匣 + 2 种子弹（验证上弹/开枪）
///   weapontest gun                       只读：导出场上自定义枪的 GunScript 状态
///   weapontest save                      触发 SaveProvider Capture/Restore
///   weapontest keybinds                  触发 5 个键位 Tick() 重试
///   weapontest bunkers                   二次调用三个地堡 Register() 验证幂等
///   weapontest all                       以上除 spawnall 外全部（含 gun 只读检查）
/// </summary>
public static class WeaponTestCommand
{
    public const string CommandName = "weapontest";

    private const int MaxBatchSpawn = 20;
    private const string DefaultGunId = "akm";
    private const string DefaultMagId = "akm_mag";

    private static readonly string[] Cases =
    {
        "all", "spawn", "spawnall", "sync", "attach", "ammo", "gun", "save",
        "keybinds", "bunkers", "help",
    };

    private static ConsoleScript? _cachedConsole;
    private static MethodInfo? _logMethod;
    private static StringBuilder _report = new();
    private static string _currentCase = "all";
    private static int _failures;

    /// <summary>注册命令（在 WeaponCUCoreLibMode.Initialize 里调用一次）。</summary>
    public static void Register()
    {
        var autofill = new Dictionary<int, List<string>> { { 0, Cases.ToList() } };
        ConsoleCommandRegistry.Register(
            CommandName,
            "ACTIVE test triggers (spawns items / sends a sync message): weapontest [all|spawn|spawnall|sync|attach|save|keybinds|bunkers|help]",
            Execute,
            autofill,
            ("case", string.Join(" / ", Cases)));
        Plugin.Log.LogInfo(
            $"[WeaponTest] Registered '{CommandName}' console command. " +
            "WARNING: this command has side effects (spawns items, sends a test sync message). " +
            "Use in a test world/save; type 'weapontest help' first.");
    }

    /// <summary>指令入口。args[0] 是命令名本身，args[1] 起是参数。</summary>
    private static void Execute(string[] args)
    {
        var testCase = args != null && args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "help";
        if (testCase == "help" || testCase == "?")
        {
            PrintHelp();
            return;
        }
        if (!Cases.Contains(testCase))
        {
            ConsoleLine($"Unknown case '{testCase}'. Type 'weapontest help'.");
            return;
        }

        Begin(testCase);
        ConsoleLine("[WeaponTest] WARNING: side effects ahead (items / sync message). Test world recommended.");

        var run = testCase == "all"
            ? new[] { "spawn", "sync", "attach", "ammo", "save", "keybinds", "bunkers", "gun" }
            : new[] { testCase };

        foreach (var c in run)
        {
            try
            {
                switch (c)
                {
                    case "spawn": TestSpawn(args); break;
                    case "spawnall": TestSpawnAll(args); break;
                    case "sync": TestSync(); break;
                    case "attach": TestAttach(); break;
                    case "ammo": TestAmmo(); break;
                    case "gun": TestGunState(); break;
                    case "save": TestSave(); break;
                    case "keybinds": TestKeybinds(); break;
                    case "bunkers": TestBunkers(); break;
                }
            }
            catch (Exception ex)
            {
                Line(c, "exception", ex.GetType().Name + ": " + ex.Message);
                _failures++;
            }
        }

        var path = End();
        ConsoleLine($"[WeaponTest] case={testCase}, runs={run.Length}, failures={_failures}.");
        ConsoleLine($"[WeaponTest] report: {path}");
    }

    // ---------------------------------------------------------------- 用例 1：生成单个物品

    private static void TestSpawn(string[]? args)
    {
        const string g = "spawn";
        var id = args != null && args.Length > 2 && !string.IsNullOrWhiteSpace(args[2])
            ? args[2].Trim()
            : DefaultGunId;
        Line(g, "id", id);
        Line(g, "inWeaponTable", WeaponItems.IsWeaponItem(id));
        var item = SpawnOne(g, id);
        if (item == null) _failures++;
    }

    private static void TestSpawnAll(string[]? args)
    {
        const string g = "spawnall";
        int n = 10;
        if (args != null && args.Length > 2 && int.TryParse(args[2].Trim(), out var requested))
            n = Mathf.Clamp(requested, 1, MaxBatchSpawn);
        Line(g, "requested", n);
        Line(g, "maxAllowed", MaxBatchSpawn);

        var ids = WeaponItems.Ids.Take(n).ToList();
        int ok = 0;
        foreach (var id in ids)
        {
            try { if (ConsoleSpawnPatch.TrySpawnCustomItem(id)) ok++; }
            catch (Exception ex) { Line(g, "spawn.exception." + id, ex.Message); }
        }
        Line(g, "succeeded", ok);
        Line(g, "failed", n - ok);
        if (ok < n) _failures++;
    }

    /// <summary>生成 1 个自定义物品并定位新创建的 Item，触发配置器全链路。</summary>
    private static Item? SpawnOne(string group, string id)
    {
        Item[] before;
        try { before = UnityEngine.Object.FindObjectsOfType<Item>(); }
        catch (Exception ex) { Line(group, "snapshot.before", "n/a: " + ex.Message); before = Array.Empty<Item>(); }

        bool ok = ConsoleSpawnPatch.TrySpawnCustomItem(id);
        Line(group, "trySpawnCustomItem", ok);

        Item[] after;
        try { after = UnityEngine.Object.FindObjectsOfType<Item>(); }
        catch (Exception ex) { Line(group, "snapshot.after", "n/a: " + ex.Message); after = Array.Empty<Item>(); }

        var created = after.FirstOrDefault(i => i != null && i.id == id && !before.Contains(i));
        Line(group, "createdItemFound", created != null);
        if (created != null) DumpItem(group, created);
        return created;
    }

    // ---------------------------------------------------------------- 用例 2：多人同步通道

    private static void TestSync()
    {
        const string g = "sync";
        Line(g, "mp.available", WeaponExecution.IsAvailable);
        Line(g, "mp.running", WeaponExecution.IsRunning);
        Line(g, "mp.isMultiplayer", WeaponExecution.IsMultiplayer);
        Line(g, "mp.authority", WeaponExecution.IsAuthority);
        Line(g, "mp.host", WeaponExecution.IsHost);
        Line(g, "mp.server", WeaponExecution.IsServer);

        try
        {
            WeaponMpSync.Tick();
            Line(g, "tick", "ok");
        }
        catch (Exception ex) { Line(g, "tick.exception", ex.Message); }

        // 主动发一条 t=bb 测试消息，验证通道注册 / SendToServer 是否真的可达。
        // 单机或通道未注册时 SendToServer 内部会自行降级，这里只记录调用结果。
        var pos = Vector2.zero;
        try
        {
            var body = PlayerCamera.main?.body;
            if (body != null) pos = body.transform.position;
        }
        catch (Exception ex) { Line(g, "playerPos", "n/a: " + ex.Message); }

        try
        {
            WeaponMpSync.ReportBunkerBox(pos, "weapontest");
            Line(g, "reportBunkerBox", "sent (t=bb, bid=weapontest)");
            Line(g, "pos", $"{pos.x:0.0},{pos.y:0.0}");
        }
        catch (Exception ex) { Line(g, "reportBunkerBox.exception", ex.Message); }
    }

    // ---------------------------------------------------------------- 用例 3：装配件 / 本地掉落抑制链

    private static void TestAttach()
    {
        const string g = "attach";
        var gun = SpawnOne(g, DefaultGunId);
        var mag = SpawnOne(g, DefaultMagId);

        if (gun != null)
        {
            try
            {
                Line(g, "canSync.gun", WeaponMpSync.CanSync(gun));
                WeaponMpSync.SuppressLocalInventoryDrop(gun);
                Line(g, "suppressLocalInventoryDrop", "called");
            }
            catch (Exception ex) { Line(g, "suppress.exception", ex.Message); }
        }

        if (gun != null && mag != null)
        {
            try
            {
                // 无网络 syncId 时该方法应返回 false 并打 warning —— 这本身就是通道诊断证据。
                bool sent = WeaponMpSync.ReportAttachInstall(gun, mag.id, mag, 0, 30, 0);
                Line(g, "reportAttachInstall", sent);
                Line(g, "canSync.mag", WeaponMpSync.CanSync(mag));
            }
            catch (Exception ex) { Line(g, "reportAttachInstall.exception", ex.Message); }
        }
        else
        {
            Line(g, "reportAttachInstall", "skipped (gun or mag not created)");
            _failures++;
        }
    }

    // ---------------------------------------------------------------- 用例 4：弹药 / 上弹 / 开枪准备

    /// <summary>
    /// 生成「枪 + 预装满的弹匣 + 子弹物品」。各 *MagItemSystem 把控制台生成的弹匣
    /// 设为空（ammo.rounds = 0，世界生成时由 SpawnCustomItemAt 随机装弹），
    /// 所以 weapontest 直接生成的空弹匣装上去后 roundsInMag=0，无法上弹/开枪。
    /// 这里只在测试指令里把弹匣预装满，不改动任何生产逻辑。
    /// </summary>
    private static void TestAmmo()
    {
        const string g = "ammo";
        Line(g, "note", "console-spawned magazines are EMPTY by design (ammo.rounds=0; world spawn fills them randomly)");

        var gun = SpawnOne(g, DefaultGunId);
        var mag = SpawnOne(g, DefaultMagId);

        int bulletItems = 0;
        foreach (var id in new[] { "55645fmj", "76239sp" })
        {
            try { if (ConsoleSpawnPatch.TrySpawnCustomItem(id)) bulletItems++; }
            catch (Exception ex) { Line(g, "spawn.exception." + id, ex.Message); }
        }
        Line(g, "bulletItems.spawned", bulletItems);

        if (mag != null)
        {
            var ammo = mag.GetComponent<AmmoScript>();
            if (ammo != null)
            {
                ammo.rounds = ammo.maxRounds;
                Line(g, "mag.id", mag.id);
                Line(g, "mag.maxRounds", ammo.maxRounds);
                Line(g, "mag.preloadedRounds", ammo.rounds);
                Line(g, "mag.ammoType", ammo.ammoType.ToString());
                Line(g, "mag.itemType", ammo.itemType.ToString());
            }
            else { Line(g, "mag.ammoScript", "MISSING"); _failures++; }
        }
        else _failures++;

        if (gun != null) DumpGunState(g, "before", gun);
        Line(g, "hint", "drag the preloaded magazine onto the gun, then run 'weapontest gun' to inspect GunScript state and try firing");
        if (bulletItems == 0) _failures++;
    }

    /// <summary>只读扫描场上自定义枪械的 GunScript 状态（装弹匣/开枪后复验用）。</summary>
    private static void TestGunState()
    {
        const string g = "gunstate";
        GunScript[] guns;
        try { guns = UnityEngine.Object.FindObjectsOfType<GunScript>(); }
        catch (Exception ex) { Line(g, "scan", "n/a: " + ex.Message); return; }
        Line(g, "gunScript.count", guns.Length);

        int shown = 0;
        foreach (var gs in guns)
        {
            if (gs == null || shown >= 20) continue;
            var item = gs.GetComponent<Item>();
            if (item == null || !WeaponItems.IsWeaponItem(item.id)) continue;
            DumpGunState(g, "gun" + shown, item);
            shown++;
        }
        Line(g, "gun.shown", shown);
        if (shown == 0)
            Line(g, "hint", "no custom gun in scene - run 'weapontest ammo' first and drag the magazine on it");
    }

    private static void DumpGunState(string group, string tag, Item item)
    {
        var gs = item.GetComponent<GunScript>();
        if (gs == null) { Line(group, tag + ".gunScript", "MISSING"); return; }
        Line(group, tag + ".hasMag", gs.hasMag);
        Line(group, tag + ".roundsInMag", gs.roundsInMag);
        Line(group, tag + ".magCapacity", gs.magCapacity);
        Line(group, tag + ".feedType", gs.feedType.ToString());
        Line(group, tag + ".ammoType", gs.ammoType.ToString());
        Line(group, tag + ".racked", gs.racked);
        Line(group, tag + ".triggerPressed", gs.triggerPressed);
        Line(group, tag + ".normalSprite", gs.normalSprite == null ? "NULL" : gs.normalSprite.name);
        Line(group, tag + ".normalSpriteNoMag", gs.normalSpriteNoMag == null ? "NULL" : gs.normalSpriteNoMag.name);
        var sr = item.GetComponent<SpriteRenderer>();
        Line(group, tag + ".spriteRenderer", sr == null || sr.sprite == null ? "NULL" : sr.sprite.name);
    }

    // ---------------------------------------------------------------- 用例 4：存档 Capture / Restore

    private static void TestSave()
    {
        const string g = "save";
        var item = SpawnOne(g, DefaultGunId);
        if (item == null)
        {
            Line(g, "capture", "skipped (no item)");
            _failures++;
            return;
        }

        try
        {
            var provider = new WeaponItemSaveProvider();
            var payload = provider.Capture(item, item.id);
            Line(g, "capture.null", payload == null);
            Line(g, "capture.json", payload?.ToString(Formatting.None) ?? "null");
            Line(g, "provider.version", provider.GetVersion());

            if (payload != null)
            {
                // SaveRestoreContext 的构造函数是 internal(Body, PlayerCamera, WorldGeneration)，
                // 外部程序集不能直接 new；用反射按真实签名构造，失败则跳过 Restore 并留痕。
                SaveRestoreContext? ctx = null;
                try
                {
                    var ctor = typeof(SaveRestoreContext).GetConstructor(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null,
                        new[] { typeof(Body), typeof(PlayerCamera), typeof(WorldGeneration) },
                        null);
                    if (ctor != null)
                        ctx = ctor.Invoke(new object?[]
                        {
                            PlayerCamera.main?.body, PlayerCamera.main, WorldGeneration.world,
                        }) as SaveRestoreContext;
                    Line(g, "restoreContext.created", ctx != null);
                }
                catch (Exception ex) { Line(g, "restoreContext", "n/a: " + ex.Message); }

                if (ctx != null)
                {
                    provider.Restore(item, item.id, payload, provider.GetVersion(), ctx);
                    Line(g, "restore", "ok");
                    DumpItem(g, item);
                }
                else
                {
                    Line(g, "restore", "skipped (SaveRestoreContext unavailable)");
                }
            }
        }
        catch (Exception ex)
        {
            Line(g, "save.exception", ex.GetType().Name + ": " + ex.Message);
            _failures++;
        }
    }

    // ---------------------------------------------------------------- 用例 5：键位注册重试

    private static void TestKeybinds()
    {
        const string g = "keybinds";
        try
        {
            NvgKeybindPatch.Tick();
            GunsmithKeybindPatch.Tick();
            TacticalDeviceKeybindPatch.Tick();
            GunHotkeysKeybindPatch.Tick();
            ScopeZoomKeybindPatch.Tick();
            Line(g, "tick.all", "ok");
        }
        catch (Exception ex) { Line(g, "tick.exception", ex.Message); _failures++; }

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
            Line(g, "key." + id, found is SettingKeybind kb ? kb.value.ToString() : "MISSING");
        }
    }

    // ---------------------------------------------------------------- 用例 6：地堡二次 Register 幂等

    private static void TestBunkers()
    {
        const string g = "bunkers";
        try
        {
            WeaponCacheBunker.Register();
            BlueAreaBunker.Register();
            RedAreaBunker.Register();
            Line(g, "register.secondCall", "ok");
        }
        catch (Exception ex) { Line(g, "register.exception", ex.Message); _failures++; }
    }

    // ---------------------------------------------------------------- 报告输出

    private static void Begin(string caseName)
    {
        _report = new StringBuilder();
        _currentCase = caseName;
        _failures = 0;
        Line("meta", "command", CommandName + " " + caseName);
        Line("meta", "localTime", DateTime.Now.ToString("o"));
        Line("meta", "unityTime", Time.time);
        Line("meta", "WARNING", "side effects: item spawn / sync message / second bunker Register");
    }

    private static string End()
    {
        Line("meta", "failures", _failures);
        try
        {
            var dir = Path.GetDirectoryName(typeof(WeaponTestCommand).Assembly.Location) ?? "";
            var path = Path.Combine(dir,
                $"{CommandName}_{_currentCase}_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            File.WriteAllText(path, _report.ToString(), new UTF8Encoding(false));
            Plugin.Log.LogInfo($"[WeaponTest] report written to '{path}' ({_report.Length} chars).");
            return path;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponTest] failed to write report: {ex.Message}");
            return "<write failed: " + ex.Message + ">";
        }
    }

    private static void Line(string group, string key, object value)
    {
        var s = $"[{group}] {key}={value}";
        _report.AppendLine(s);
        Plugin.Log.LogInfo("[WeaponTest] " + s);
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
            Plugin.Log.LogWarning($"[WeaponTest] LogToConsole failed: {ex.Message}");
        }
    }

    private static void PrintHelp()
    {
        ConsoleLine($"[WeaponTest] usage: {CommandName} [case] [arg]");
        ConsoleLine("  WARNING: has side effects - use in a test world/save");
        foreach (var c in Cases) ConsoleLine("  " + c);
        ConsoleLine("  spawn [id]       spawn 1 custom item (default akm)");
        ConsoleLine($"  spawnall [n]     spawn first n items (1..{MaxBatchSpawn}, default 10)");
        ConsoleLine("  sync             Tick + send one t=bb test message");
        ConsoleLine("  attach           gun+mag spawn, SuppressLocalInventoryDrop / ReportAttachInstall");
        ConsoleLine("  ammo             gun + PRELOADED magazine + 2 bullet items (for load/fire check)");
        ConsoleLine("  gun              read-only: dump GunScript state of custom guns in scene");
        ConsoleLine("  save             SaveProvider Capture + Restore");
        ConsoleLine("  keybinds         5 keybind Tick() retries");
        ConsoleLine("  bunkers          second Register() on 3 bunkers (idempotency check)");
        ConsoleLine("  all              all of the above except spawnall (+ read-only gun dump)");
        ConsoleLine("  report file is written next to the plugin DLL.");
    }

    /// <summary>反射导出 Item 的少量标量字段，字段名不存在时跳过（不硬编码猜测）。</summary>
    private static void DumpItem(string group, Item item)
    {
        foreach (var name in new[] { "id", "condition", "amount", "label", "tags", "useAction" })
        {
            try
            {
                var f = typeof(Item).GetField(name,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f == null) continue;
                var v = f.GetValue(item);
                if (v == null) { Line(group, "item." + name, "null"); continue; }
                var t = f.FieldType;
                string text = t == typeof(bool) || t == typeof(int) || t == typeof(float) ||
                              t == typeof(string) || t.IsEnum
                    ? v.ToString() ?? ""
                    : (v is Array arr ? "array[" + arr.Length + "]" : t.Name + " (non-scalar)");
                Line(group, "item." + name, text);
            }
            catch (Exception ex) { Line(group, "item." + name, "n/a: " + ex.Message); }
        }
    }
}
