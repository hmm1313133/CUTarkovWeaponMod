using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Framework;
using CUTarkovWeaponMod.Integration;

namespace CUTarkovWeaponMod;

[BepInPlugin(ModGuid, ModName, ModVersion)]
// v3 W1：不再依赖医疗 mod。保留软依赖只为两者同时安装时加载顺序不变（医疗先于武器）。
[BepInDependency("com.yourname.cu.tarkovmedicalmod", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("net.cucorelib", BepInDependency.DependencyFlags.HardDependency)]
[BepInDependency("CasualtiesMP", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string ModGuid = "com.yourname.cu.tarkovweaponmod";
    public const string ModName = "Casualties: Unknown - Tarkov-Style Weapon Mod";
    public const string ModVersion = "2.1.0";

    internal static ManualLogSource Log = null!;
    internal static Plugin Instance = null!;
    internal static WeaponCUCoreLibMode IntegrationMode = null!;

    /// <summary>可为 null：Config/ModOptionsRegistry 在 ContentReload 会话期可能抛异常，此时降级为默认配置继续启动。</summary>
    internal static WeaponConfig? Settings;

    /// <summary>
    /// 详细战利品/生成日志（默认关闭）。
    /// 世界生成时每个容器/每次生成都会打一条，开启后会有明显 I/O 开销。
    /// </summary>
    internal static bool VerboseLootLog = false;

    private WeaponUpdateNotifier _updateNotifier = null!;

    /// <summary>
    /// 已上报过的「阶段 + 异常类型」组合。Update() 每帧调用 Run()，
    /// 失败若不加节流会每帧刷一条 Error 并让 issues 无限累积（医疗 AUDIT 第三节 A 项的教训）。
    /// </summary>
    private static readonly HashSet<string> _reportedFailures = new(StringComparer.Ordinal);

    /// <summary>
    /// 有序、可观测的初始化：所有阶段各自 try/catch 并落日志，
    /// 单点失败不再让整条 Awake 静默半初始化。
    /// 对齐 CUTarkovMedicalMod v0.5.0 的 Run(stage, action) + PatchAllIsolated 契约。
    /// </summary>
    private void Awake()
    {
        Instance = this;
        Log = Logger;
        WeaponLog.Source = Logger;
        WeaponDiagnostics.Initialize(Logger);

        Run("config", () =>
        {
            Settings = new WeaponConfig(Config);
            VerboseLootLog = Settings.VerboseLootLog.Value;
        });
        if (Settings != null && !Settings.EnableMod.Value)
        {
            Log.LogInfo($"{ModName} v{ModVersion} disabled by configuration; no registration or patches.");
            return;
        }

        // 统一资源入口（AssetLoader + PNG IHDR 反算 PPU）。后续图标链路迁移到这里。
        Run("assets", () => WeaponAssets.Initialize(this));
        // 本地化已收敛到自带 WeaponLocalization：Translator 默认实现直接读插件目录
        // Lang/{lang}.json（Locale.currentLangName 检测语言，失败回退 zh_CN），不再注入医疗 I18n。

        // 音效预加载：把 Framework/Assets 下的 wav 在主菜单阶段逐帧载入缓存，
        // 避免首次生成枪械/配件时在主线程自旋解码（审查报告 4.11）。
        Run("audio preload", () => AudioClipCache.BeginPreload(this));

        // 语言切换由自带 WeaponLocalization.Reload() 处理（自行读 Lang 目录），
        // 不再把武器翻译注入医疗 mod 的 I18n。
        Run("deployment diagnostics", LogDeploymentProbe);

        // 注册武器物品到控制台生成系统和物品配置系统。
        // CUCoreLib 1.1 在"严格内容热重载"会话期间会对部分注册 API 抛异常
        // （ContentReloadSession.AssertNotActive），这里保持隔离：即使注册抛异常，
        // 也必须继续挂载后面的 Harmony 补丁，否则整个模组会失效。
        Run("item registration", () => WeaponItemRegistration.Register());

        // 方案 3：Awake 先用 owner scope 把 219 个 id 提前放进 RegisteredItems，
        // 让 Item.SetupItems 期间的图标查询能命中（消除 "No item icon was found"）。
        // 注意：CUCoreLib 的 ItemRegistryPatches.InjectItems 会把这些最小 CustomItemInfo
        // 也写进 Item.GlobalItems；因此 WeaponItemRegistryPatch.Postfix 会先清掉武器 id
        // 的旧条目再重建完整 ItemInfo —— 否则 219 个 EnsureRegisteredInItemTable() 的
        // ContainsKey 守卫全部空转，枪会变成普通物品、不能装弹匣
        // （2026-11-29 实机日志确认的回归）。OnItemsSetup() 随后用完整数值重新注册。
        Run("official registration", () =>
        {
            var result = WeaponRegistrar.RegisterAll();
            WeaponLog.Info($"[WeaponRegistrar] attempted={result.Attempted}, ok={result.Succeeded}, failed={result.Failed}");
        });

        // v3 W2 第一批（食物 11 / 背包 11 / 钥匙卡 3）：Awake 一次性官方注册完整 CustomItemInfo，
        // 不再依赖 SetupItems Postfix 的删除重建与 OnItemsSetup 的反射拷贝。
        Run("definition registration", () =>
        {
            var defs = WeaponDefinitionRegistrar.RegisterAll();
            WeaponLog.Info($"[WeaponDefinitionRegistrar] items={defs.Items}, warnings={defs.Warnings.Count}");
        });

        var harmony = new Harmony(ModGuid);

        // 逐类隔离安装：HarmonyX 2.9 的 PatchAll() 无 try/catch，
        // 一个补丁类抛异常会中断后续全部安装（医疗 v0.4.5 曾因此 36 个补丁失效）。
        Run("harmony patches", () => PatchAllIsolated(harmony));

        // 以下为「无 [HarmonyPatch] 特性 / 需显式指定重载」的手动补丁，
        // 必须保留；PatchAllIsolated 只处理带特性的类。
        Run("dual-slot armor patches", () => InstallDualSlotPatches(harmony));
        Run("wear wearable patches", () => InstallWearWearablePatches(harmony));
        Run("aim movement patch", () => InstallAimMovementPatch(harmony));
        Run("cucorelib integration", () =>
        {
            IntegrationMode = new WeaponCUCoreLibMode();
            IntegrationMode.Initialize(harmony);
        });
        Run("bunker structure patches", () => InstallBunkerStructurePatches(harmony));
        Run("bunker registrations", () =>
        {
            WeaponCacheBunker.Register();
            BlueAreaBunker.Register();
            RedAreaBunker.Register();
        });
        Run("bunker background patches", () => InstallBunkerBackgroundPatches(harmony));

        // 立即注册所有 keybind 选项（确保在 Settings.LoadSettings 之前完成，
        // 这样 DefaultSettings() 包含它们，settings.json 里保存的值能恢复）。
        Run("keybinds", RegisterKeybinds);

        Run("night vision", () =>
        {
            NightVisionController.Init();
            Log.LogInfo("[NVG] NightVisionController initialized.");
        });

        Run("update notifier", () => _updateNotifier = new WeaponUpdateNotifier());

        Run("consistency checks", () => WeaponDiagnostics.Validate());
        WeaponDiagnostics.ReportStartup(WeaponItemRegistration.WeaponItemIds.Count, 0, 0, WeaponLocalization.Count);
        Log.LogInfo($"{ModName} v{ModVersion} loaded.");
    }

    private void Update()
    {
        Run("keybind tick", () =>
        {
            NvgKeybindPatch.Tick();   // 延迟注册 NVG 键位（等待 Settings 就绪）
            GunsmithKeybindPatch.Tick();
            TacticalDeviceKeybindPatch.Tick();
            GunHotkeysKeybindPatch.Tick();
            ScopeZoomKeybindPatch.Tick();
        });
        Run("locale injector", () => ModOptionLocaleInjector.Inject());
        Run("gunsmith panel", HandleGunsmithPanelInput);
        Run("night vision tick", () => NightVisionController.Tick());
        Run("thermal tick", () => Tep300Controller.Tick());
        Run("gun hotkeys", () => GunHotkeysController.Tick());
        Run("multiplayer sync", () => WeaponMpSync.Tick());
        Run("update notifier tick", () => _updateNotifier?.Tick());
        Run("recipe locale", () => RecipePatch.InjectLiquidTranslations());
    }

    private void OnGUI()
    {
        _updateNotifier?.OnGUI();
        NightVisionController.OnGUI();
    }

    #region 阶段实现

    /// <summary>启动时核对资源/语言目录是否真的部署到位（原 ad-hoc 冒烟日志，统一进阶段）。</summary>
    private static void LogDeploymentProbe()
    {
        var assemblyDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)
                          ?? Paths.PluginPath;
        var langDir = Path.Combine(assemblyDir, "Lang");
        var iconPath = Path.Combine(assemblyDir, "Framework", "Assets", "knife", "redrebel.png");
        Log.LogInfo($"[WeaponMod] Assembly dir: {assemblyDir}");
        Log.LogInfo($"[WeaponMod] Lang dir: {langDir}, exists={Directory.Exists(langDir)}");
        if (Directory.Exists(langDir))
            Log.LogInfo($"[WeaponMod] Lang files: {string.Join(", ", Directory.GetFiles(langDir, "*.json"))}");
        Log.LogInfo($"[WeaponMod] redrebel.png: {iconPath}, exists={File.Exists(iconPath)}");
        Log.LogInfo($"[WeaponMod] WeaponLocalization.Tr(\"redrebel.name\") = \"{WeaponLocalization.Tr("redrebel.name")}\" (raw key means translations not loaded)");
    }

    /// <summary>
    /// 双槽位弹挂甲 Postfix。正式版 GetWearableBySlotID 有两个重载（string / string+Limb），
    /// 必须显式指定参数类型，否则 AccessTools.Method 抛 AmbiguousMatchException，
    /// 10 个弹挂甲的双槽位 Postfix 全部装不上。
    /// MBSS 的 MBSSDualSlotPatch 带 [HarmonyPatch] 特性，已由 PatchAllIsolated 挂载，此处不重复。
    /// </summary>
    private static void InstallDualSlotPatches(Harmony harmony)
    {
        var gwsMethod = AccessTools.Method(typeof(Body), "GetWearableBySlotID", new[] { typeof(string) });
        if (gwsMethod == null)
        {
            Log.LogWarning("[Armor] GetWearableBySlotID method not found, dual-slot lock disabled.");
            return;
        }

        var postfixes = new (Type Type, string Name)[]
        {
            (typeof(TV115ItemSystem.TV115DualSlotPatch), "Postfix"),
            (typeof(TV110ItemSystem.TV110DualSlotPatch), "Postfix"),
            (typeof(SPPCV2ItemSystem.SPPCV2DualSlotPatch), "Postfix"),
            (typeof(MK4AItemSystem.MK4ADualSlotPatch), "Postfix"),
            (typeof(SiegeRItemSystem.SiegeRDualSlotPatch), "Postfix"),
            (typeof(SixB516ItemSystem.SixB516DualSlotPatch), "Postfix"),
            (typeof(TTSKItemSystem.TTSKDualSlotPatch), "Postfix"),
            (typeof(AVSTEItemSystem.AVSTEDualSlotPatch), "Postfix"),
            (typeof(LV119ItemSystem.LV119DualSlotPatch), "Postfix"),
            (typeof(SixB45ItemSystem.SixB45DualSlotPatch), "Postfix"),
        };
        foreach (var (type, name) in postfixes)
            harmony.Patch(gwsMethod, postfix: new HarmonyMethod(type, name));

        Log.LogInfo($"[Armor] Patched Body.GetWearableBySlotID for {postfixes.Length} dual-slot locks.");
    }

    private static void InstallWearWearablePatches(Harmony harmony)
    {
        var wearMethod = AccessTools.Method(typeof(Body), "WearWearable");
        if (wearMethod == null)
        {
            Log.LogWarning("[NVG] WearWearable method not found.");
            return;
        }

        harmony.Patch(wearMethod, prefix: new HarmonyMethod(
            typeof(NightVisionController), "WearWearablePrefix"));
        // 反向双槽位锁定：穿弹挂后阻止穿弹挂甲
        harmony.Patch(wearMethod, prefix: new HarmonyMethod(
            typeof(ArmoredRigWearPatch), "Prefix"));
        Log.LogInfo("[NVG] Patched Body.WearWearable for helmet check + reverse dual-slot lock.");
    }

    /// <summary>
    /// 瞄准移动减速 Patch（Body.FixedUpdate Postfix）。
    /// 不能 patch legSpeedMult getter —— 它被 JIT 内联进 FixedUpdate 热路径，Postfix 永不执行。
    /// </summary>
    private static void InstallAimMovementPatch(Harmony harmony)
    {
        var fixedUpdate = AccessTools.Method(typeof(Body), "FixedUpdate");
        if (fixedUpdate == null)
        {
            Log.LogWarning("[AimMove] Body.FixedUpdate not found.");
            return;
        }
        harmony.Patch(fixedUpdate, postfix: new HarmonyMethod(
            typeof(AimMovementPatch), "FixedUpdatePostfix"));
        Log.LogInfo("[AimMove] Manually patched Body.FixedUpdate postfix.");
    }

    private static void InstallBunkerStructurePatches(Harmony harmony)
    {
        // 结构背景砖纯白补丁（大理石背景用于实验室风格地堡）
        PatchIfExists(harmony,
            AccessTools.Method(typeof(CUCoreLib.Registries.StructureRegistry), "SpawnBackgroundTile"),
            new HarmonyMethod(typeof(LabWhiteBackgroundPatch), "Prefix"),
            null, "[WeaponCacheBunker] SpawnBackgroundTile (lab-white)");

        // 地堡墙体替换补丁（H -> 防弹加强钢 tile 36）
        PatchIfExists(harmony,
            AccessTools.Method(typeof(CUCoreLib.Registries.StructureRegistry), "PlaceStructure"),
            new HarmonyMethod(typeof(BunkerWallTilePatch), "Prefix"),
            null, "[WeaponCacheBunker] PlaceStructure (bulletproof-steel walls)");

        // 防弹加强钢 tile 减伤补丁（当前实现承受 95% 伤害 / 减免 5%；
        // 若设计目标为承受 25%，需同步修改 BunkerTileDamagePatch.DamageMultiplier 与本注释）
        PatchIfExists(harmony,
            AccessTools.Method(typeof(WorldGeneration), "DamageBlock",
                new[] { typeof(Vector2Int), typeof(float), typeof(bool), typeof(bool), typeof(bool) }),
            new HarmonyMethod(typeof(BunkerTileDamagePatch), "Prefix"),
            null, "[WeaponCacheBunker] WorldGeneration.DamageBlock");

        // 防弹加强钢 tile 爆炸保护补丁（GenerateBlockCircle 恢复 tile 36）
        PatchIfExists(harmony,
            AccessTools.Method(typeof(WorldGeneration), "GenerateBlockCircle"),
            new HarmonyMethod(typeof(BunkerExplosionPatch), "Prefix"),
            new HarmonyMethod(typeof(BunkerExplosionPatch), "Postfix"),
            "[WeaponCacheBunker] WorldGeneration.GenerateBlockCircle");
    }

    private static void InstallBunkerBackgroundPatches(Harmony harmony)
    {
        var bgSpawn = AccessTools.Method(typeof(CUCoreLib.Registries.StructureRegistry), "SpawnBackgroundTile");
        PatchIfExists(harmony, bgSpawn,
            new HarmonyMethod(typeof(RedAreaBackgroundPatch), "Prefix"), null,
            "[RedAreaBunker] SpawnBackgroundTile");
        PatchIfExists(harmony, bgSpawn,
            new HarmonyMethod(typeof(BlueAreaBackgroundPatch), "Prefix"), null,
            "[BlueAreaBunker] SpawnBackgroundTile");
    }

    private static void PatchIfExists(Harmony harmony, MethodInfo? target,
        HarmonyMethod? prefix, HarmonyMethod? postfix, string label)
    {
        if (target == null)
        {
            Log.LogWarning($"{label} target not found; skipped.");
            return;
        }
        harmony.Patch(target, prefix: prefix, postfix: postfix);
        Log.LogInfo($"{label} patched.");
    }

    private static void RegisterKeybinds()
    {
        NvgKeybindPatch.Tick();
        TacticalDeviceKeybindPatch.Tick();
        GunsmithKeybindPatch.Tick();
        GunHotkeysKeybindPatch.Tick();
        ScopeZoomKeybindPatch.Tick(); // Awake 也补上倍率键：确保 Settings.LoadSettings 之前完成（原来仅在 Update 里）
        Log.LogInfo("[WeaponMod] Keybinds registered in Awake.");
    }

    /// <summary>改枪面板按键开关 + 面板自动关闭检查。</summary>
    private static void HandleGunsmithPanelInput()
    {
        if (Input.GetKeyDown(GunsmithKeybindPatch.CurrentKey))
            GunsmithPanel.Toggle();
        GunsmithPanel.Tick();
    }

    #endregion

    /// <summary>
    /// 每个阶段独立 try/catch；同一阶段 + 同一异常类型只上报一次，避免每帧刷屏。
    /// </summary>
    private static void Run(string stage, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            var key = stage + "|" + ex.GetType().FullName;
            if (!_reportedFailures.Add(key)) return;
            Log?.LogError($"[WeaponStartup] stage '{stage}' failed: {ex}");
            WeaponDiagnostics.AddIssue($"stage '{stage}' failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// 逐类安装 Harmony 补丁。HarmonyX 2.9 的 PatchAll() 仍是无逐类 try/catch 的遍历，
    /// 一个补丁类抛异常会中断后续全部安装（REFACTOR_PLAN.md:199 列为必须保留项）。
    /// </summary>
    private static void PatchAllIsolated(Harmony harmony)
    {
        var applied = new List<string>();
        var failed = new List<string>();

        foreach (var type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly))
        {
            if (!HasHarmonyPatchAttribute(type)) continue;
            try
            {
                harmony.CreateClassProcessor(type).Patch();
                applied.Add(type.Name);
            }
            catch (Exception ex)
            {
                failed.Add($"{type.Name}: {ex.GetType().Name}");
                Log?.LogError($"[PatchAll] patch class '{type.FullName}' failed: " +
                              $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        WeaponDiagnostics.ReportPatches(applied, failed);
    }

    private static bool HasHarmonyPatchAttribute(Type type)
    {
        if (type.GetCustomAttributes(typeof(HarmonyPatch), true).Length > 0) return true;
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance |
                                   BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var method in type.GetMethods(flags))
            if (method.GetCustomAttributes(typeof(HarmonyPatch), true).Length > 0) return true;
        return false;
    }
}
