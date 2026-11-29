using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using CUCoreLib.Saving;
using CUTarkovMedicalMod.Framework;
using CUTarkovWeaponMod.Core;
using CUTarkovWeaponMod.Framework;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CUTarkovWeaponMod.Integration;

/// <summary>
/// CUCoreLib 集成模式（CUCoreLib 为硬依赖）。
///
/// - 不注册 QoLSaveFix，由 CUCoreLib CustomInstantiate 原生处理存档加载
/// - 构建 CustomItemInfo 注册到 CUCoreLib ItemRegistry
/// - 注册 IItemSaveProvider 持久化武器运行时状态（弹药数、弹匣状态）
///
/// 武器特有问题及解决方案：
/// CUCoreLib ChooseTemplateId 只认识 waterbottle/bandage/smallpack/flashlight 模板，
/// 不认识 rifle/pistol/shotgun 等武器模板。
/// 解决：在 OnItemsSetup 中预先创建正确的武器模板（基于 rifle/pistol/shotgun 等基础预制体），
/// 通过反射注入 CustomInstantiate._templateCache，使 GetOrCreateTemplate 直接返回正确模板，
/// 绕过 ChooseTemplateId。
///
/// 存档加载流程：
/// 1. CUCoreLib Transpiler 拦截 Resources.Load("akm") -> null -> GetOrCreateTemplate("akm")
/// 2. GetOrCreateTemplate 在 _templateCache 找到预创建的 rifle 模板 -> 返回
/// 3. InstantiateSavedItem 创建实例并激活
/// 4. Item.Start() -> CUCoreLib ApplyCustomItemRuntime（应用图标/缩放）
/// 5. SaveCoordinator.ApplyPendingRestore -> WeaponItemSaveProvider.Restore
///    -> 调用 ConfigureCustomItem 设置 GunScript 等 -> 恢复弹药/弹匣状态
///
/// KrokMP 多人联机图标修复：
/// 注册到 ItemRegistry 时通过反射调用各 ItemSystem 类的 TryLoadIcon() 获取图标 Sprite。
/// 客户端通过 KrokMP 同步创建的物品在 Item.Start() 时由 ApplyCustomItemRuntime
/// 用此图标替换精灵图，避免显示为原版步枪/弹匣外观。
/// 同时将图标设置到预创建模板的 SpriteRenderer 上作为即时外观。
/// </summary>
public sealed class WeaponCUCoreLibMode
{
    public void Initialize(Harmony harmony)
    {
        // 新版事实：CUCoreLib 1.1 的 SaveRegistry.RegisterItemProvider / MultiplayerApi 首行
        // 都有 ContentReloadSession.AssertNotActive，任一抛异常会跳过后面全部注册；
        // 每个调用各自 try/catch + 失败带目标名（对应医疗 Core/MedicalDiagnostics 分段隔离）。

        // 注册武器运行时状态保存提供者（弹药数、弹匣状态）
        try
        {
            SaveRegistry.RegisterItemProvider("cutarkovweapon.runtime", new WeaponItemSaveProvider());
            Plugin.Log.LogInfo("[WeaponCUCoreLib] Registered WeaponItemSaveProvider (ammo/mag state).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning(
                $"[WeaponCUCoreLib] SaveRegistry.RegisterItemProvider('cutarkovweapon.runtime') failed: {ex}");
        }

        // 注册独立 vanillablock 控制台命令（原版物品拦截管理：list/on/off/[物品] true|false）
        try
        {
            VanillaCommand.Register();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponCUCoreLib] VanillaCommand.Register() failed: {ex}");
        }

        // 注册实机自检指令 weapondiag：游戏内输入后触发只读自检并落盘报告，
        // 覆盖静态验证无法覆盖的运行时事实（图标 / 配方 / 键位 / 多人 / 地堡等）。
        // ConsoleCommandRegistry.Register 首行有 ContentReloadSession.AssertNotActive，
        // 与上面的命令一样逐项隔离：失败只告警，不阻断后续多人通道注册。
        try
        {
            WeaponDiagCommand.Register();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponCUCoreLib] WeaponDiagCommand.Register() failed: {ex}");
        }

        // 注册交互触发指令 weapontest（有副作用：生成物品 / 发测试同步消息）。
        // 与上面两个命令一样逐项隔离，AssertNotActive 失败不阻断多人通道注册。
        try
        {
            WeaponTestCommand.Register();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponCUCoreLib] WeaponTestCommand.Register() failed: {ex}");
        }

        // 注册多人同步通道（退弹/地堡/配件操作的服务器权威同步）
        try
        {
            WeaponMpSync.Register();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[WeaponCUCoreLib] WeaponMpSync.Register() failed: {ex}");
        }
    }

    public void OnItemsSetup()
    {
        if (Item.GlobalItems == null) return;

        // 多人纯客户端只保留「查表型」注册（ItemRegistry 图标 / LocaleRegistry 名称）——
        // 客机必须靠它们显示服务器同步过来的自定义物品。但掉落频率、219 个模板实例化、
        // 结构重复注册属于主机专属：客机每次 Item.SetupItems 都重跑会改写 loot pool
        // （2026-11-29 双端日志实测客机 LootPool injected 28 vs 主机 4）、在 worldgen
        // 窗口实例化 219 个 GameObject 并消耗全局 RNG，导致 Together 的 seed 重放与
        // body 放置握手失败（客机卡在 WorldMP 等待循环，服务器持续重发 BodyTeleportPacket）。
        // 单机 / 主机 / 专用服务器 IsClientOnly=false，行为不变。
        bool isClientOnly = WeaponExecution.IsClientOnly;

        WeaponTemplateFactory.Invalidate();

        // 构建 itemId -> ItemSystem 类型的映射，用于反射调用 TryLoadIcon()
        var itemTypeMap = BuildItemTypeMap();

        // 设置模板预创建标志，防止 CustomSpawnPatch 的世界生成逻辑在模板 Instantiate 时触发
        CustomSpawnPatch.InTemplateSetup = true;

        var registered = 0;
        var templatesInjected = 0;
        var iconMissing = 0;
        var iconMissingIds = new List<string>();

        // 战利池预统计：按"归属分类"计数，用于把目标份额反算成每个物品的注入频率。
        // 旧实现是每个容器 7 次独立追加（叠加）；现在改为参与原版池抽取（替换）。
        var lootWeights = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in WeaponItemRegistration.WeaponItemIds)
        {
            if (!Item.GlobalItems.TryGetValue(id, out var lootInfo) || lootInfo == null) continue;
            if (LootTuning.IsExcluded(id)) continue;

            float lootWeight = LootTuning.GetWeight(id);
            if (lootWeight <= 0f) continue;

            var lootCategory = LootTuning.ResolveCategory(id, lootInfo.category);
            lootWeights[lootCategory] = lootWeights.TryGetValue(lootCategory, out var sum) ? sum + lootWeight : lootWeight;
        }

        // 实机回归修复（2026-11-29 日志）：Awake 的 WeaponRegistrar 把 219 个最小
        // CustomItemInfo 放进 RegisteredItems，CUCoreLib 的 InjectItems 会把它们也写进
        // Item.GlobalItems。WeaponItemRegistryPatch.Postfix 现在先清掉这些空壳条目、
        // 用 EnsureRegistered* 重建完整 ItemInfo，此处再反射拷贝真实玩法数值
        // （useAction / tags / weight / value / 频率）注册到官方 ItemRegistry；
        // 因 RegisteredItems 已有该 id，Register 会走 replaceExisting=true 把完整
        // CustomItemInfo 写回 GlobalItems，枪械行为得以保留。
        // **勿改回「差集跳过」实现**：跳过会丢失真实数值。
        // 详见 docs/REGISTRATION_TIMING_AUDIT.md §3 #15 与 docs/GAMEPLAY_AUDIT.md。

        foreach (var itemId in WeaponItemRegistration.WeaponItemIds)
        {
            try
            {
                if (!Item.GlobalItems.ContainsKey(itemId)) continue;
                var plainInfo = Item.GlobalItems[itemId];
                if (plainInfo == null) continue;

                // --- 1. 构建 CustomItemInfo ---
                var customInfo = new CustomItemInfo();
                foreach (var field in GetPublicInstanceFields(plainInfo.GetType()))
                    field.SetValue(customInfo, field.GetValue(plainInfo));
                customInfo.capacity = 0;
                customInfo.autoFill = false;
                customInfo.defaultContents = null;

                // --- 2. 解析图标（必须给出有效图标，绝不能留 null）---
                // CUCoreLib 1.0.4+ 的 ItemRegistry.GetIcon()/NormalizeIcon() 会把 null 或无效图标替换成
                // "MissingItem" 占位图，并由 ItemRegistryPatches.ApplyCustomItemVisuals() 直接写进物品的
                // SpriteRenderer；GetInventorySprite() 也优先返回这张占位图。
                // 结果：物品在背包和世界里都显示成占位图
                // （实测症状：弹匣/子弹背包与世界贴图都错、枪械背包预览错乱，但功能全部正常）。
                Sprite icon = null;
                if (itemTypeMap.TryGetValue(itemId, out var itemSystemType))
                {
                    icon = ResolveIcon(itemSystemType, itemId);
                }
                // 单一物品表兜底：itemTypeMap 只映射「一个 id 对应一个 ItemSystem」的条目，
                // 10 个 box_* 弹药盒共用 AmmoBoxItemSystem，映射不到会直接掉到 base prefab
                // 占位图。这些 spec.IconFile 的 PNG 用官方 AssetLoader 能正常加载
                // （weapondiag icons 实测 217/219 成功），这里补一次官方路径。
                if (icon == null && WeaponItems.TryGet(itemId, out var iconSpec)
                    && !string.IsNullOrEmpty(iconSpec.IconFile))
                {
                    var officialIcon = WeaponAssets.GetIcon(iconSpec.IconFile);
                    if (officialIcon != null) icon = officialIcon;
                }
                if (icon == null)
                {
                    // 兜底：用基础预制体自身的贴图，也绝不把 null 交给 CUCoreLib
                    icon = TryLoadBasePrefabSprite(itemId);
                    var iconFileForLog = WeaponItems.TryGet(itemId, out var spec) ? spec.IconFile : "<no spec>";
                    Plugin.Log.LogWarning(
                        $"[WeaponCUCoreLib] Icon is null for '{itemId}' (IconFile='{iconFileForLog}'), falling back to base prefab sprite (found={icon != null}).");
                }

                // --- 3. 预创建正确的武器模板：移到 ItemRegistry.Register 之后执行 ---
                // CUCoreLib 1.0.4+ 的 ItemRegistry.Register 在"重复注册同一 ID"时会调用
                // CustomInstantiate.ClearTemplateCache(id) 清掉该 ID 的模板缓存，
                // 因此模板必须在注册之后再注入（见下方步骤 5），否则第二次 Item.SetupItems 起
                // 注入会被立刻清空 → GetOrCreateTemplate 回退到 CUCoreLib 自己的模板选择，
                // 生成出来的枪械/弹药盒外观错误且缺少 GunScript/AmmoScript 配置。

                // --- 4. 注册到 CUCoreLib ItemRegistry ---
                // 所有物品都传入解析到的图标（不能留 null，见步骤 2 的说明）；
                // 护甲/胸挂等装备另行覆盖为各自的图标并设置 WornSprite。
                Sprite registerIcon = icon;
                // 护甲插板 / 弹药盒：图标按物品 ID 区分，ItemSystem 里的 TryLoadIcon 带参数，
                // 通用 ResolveIcon（只反射无参 TryLoadIcon）拿不到 → 之前 CUCoreLib 侧 Icon 为 null，
                // 物品回退到基础预制体贴图（贴图错误）。这里逐个显式解析。
                if (itemId == ArmorPlateItemSystem.CheapPlateKey)
                {
                    registerIcon = ArmorPlateItemSystem.TryLoadCheapIconPublic();
                    ArmorPlateItemSystem.RegisterCheapPlateWithCUCoreLib(customInfo);
                }
                else if (itemId == ArmorPlateItemSystem.AdvancedPlateKey)
                {
                    registerIcon = ArmorPlateItemSystem.TryLoadAdvancedIconPublic();
                    ArmorPlateItemSystem.RegisterAdvancedPlateWithCUCoreLib(customInfo);
                }
                else if (itemId.StartsWith("box_", StringComparison.OrdinalIgnoreCase))
                {
                    registerIcon = AmmoBoxItemSystem.TryLoadIconPublic(itemId);
                }
                else if (itemId == MBSSItemSystem.ItemKey)
                {
                    registerIcon = MBSSItemSystem.TryLoadIconPublic();
                    MBSSItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == TV115ItemSystem.ItemKey)
                {
                    registerIcon = TV115ItemSystem.TryLoadIconPublic();
                    TV115ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == TV110ItemSystem.ItemKey)
                {
                    registerIcon = TV110ItemSystem.TryLoadIconPublic();
                    TV110ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SPPCV2ItemSystem.ItemKey)
                {
                    registerIcon = SPPCV2ItemSystem.TryLoadIconPublic();
                    SPPCV2ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MK4AItemSystem.ItemKey)
                {
                    registerIcon = MK4AItemSystem.TryLoadIconPublic();
                    MK4AItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SiegeRItemSystem.ItemKey)
                {
                    registerIcon = SiegeRItemSystem.TryLoadIconPublic();
                    SiegeRItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SixB516ItemSystem.ItemKey)
                {
                    registerIcon = SixB516ItemSystem.TryLoadIconPublic();
                    SixB516ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == TTSKItemSystem.ItemKey)
                {
                    registerIcon = TTSKItemSystem.TryLoadIconPublic();
                    TTSKItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == AVSTEItemSystem.ItemKey)
                {
                    registerIcon = AVSTEItemSystem.TryLoadIconPublic();
                    AVSTEItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == LV119ItemSystem.ItemKey)
                {
                    registerIcon = LV119ItemSystem.TryLoadIconPublic();
                    LV119ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SixB45ItemSystem.ItemKey)
                {
                    registerIcon = SixB45ItemSystem.TryLoadIconPublic();
                    SixB45ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == IDEAItemSystem.ItemKey)
                {
                    registerIcon = IDEAItemSystem.TryLoadIconPublic();
                    IDEAItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == BankRobberItemSystem.ItemKey)
                {
                    registerIcon = BankRobberItemSystem.TryLoadIconPublic();
                    BankRobberItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Type56ItemSystem.ItemKey)
                {
                    registerIcon = Type56ItemSystem.TryLoadIconPublic();
                    Type56ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == WTChestRigItemSystem.ItemKey)
                {
                    registerIcon = WTChestRigItemSystem.TryLoadIconPublic();
                    WTChestRigItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == LBCRItemSystem.ItemKey)
                {
                    registerIcon = LBCRItemSystem.TryLoadIconPublic();
                    LBCRItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == CommandoItemSystem.ItemKey)
                {
                    registerIcon = CommandoItemSystem.TryLoadIconPublic();
                    CommandoItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == UmkaItemSystem.ItemKey)
                {
                    registerIcon = UmkaItemSystem.TryLoadIconPublic();
                    UmkaItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == BlackRockItemSystem.ItemKey)
                {
                    registerIcon = BlackRockItemSystem.TryLoadIconPublic();
                    BlackRockItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == PACAItemSystem.ItemKey)
                {
                    registerIcon = PACAItemSystem.TryLoadIconPublic();
                    PACAItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MFUNItemSystem.ItemKey)
                {
                    registerIcon = MFUNItemSystem.TryLoadIconPublic();
                    MFUNItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == DRDItemSystem.ItemKey)
                {
                    registerIcon = DRDItemSystem.TryLoadIconPublic();
                    DRDItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == ThorItemSystem.ItemKey)
                {
                    registerIcon = ThorItemSystem.TryLoadIconPublic();
                    ThorItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == TrooperItemSystem.ItemKey)
                {
                    registerIcon = TrooperItemSystem.TryLoadIconPublic();
                    TrooperItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SixB13ItemSystem.ItemKey)
                {
                    registerIcon = SixB13ItemSystem.TryLoadIconPublic();
                    SixB13ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == HPCItemSystem.ItemKey)
                {
                    registerIcon = HPCItemSystem.TryLoadIconPublic();
                    HPCItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == GzhelKItemSystem.ItemKey)
                {
                    registerIcon = GzhelKItemSystem.TryLoadIconPublic();
                    GzhelKItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == RedutT5ItemSystem.ItemKey)
                {
                    registerIcon = RedutT5ItemSystem.TryLoadIconPublic();
                    RedutT5ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SlickItemSystem.ItemKey)
                {
                    registerIcon = SlickItemSystem.TryLoadIconPublic();
                    SlickItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == HGridItemSystem.ItemKey)
                {
                    registerIcon = HGridItemSystem.TryLoadIconPublic();
                    HGridItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SixB43ItemSystem.ItemKey)
                {
                    registerIcon = SixB43ItemSystem.TryLoadIconPublic();
                    SixB43ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                // cheapplate/advancedplate 已在链首（:177-186）命中，此处为永久不可达的重复分支，已删除。
                else if (itemId == RysTItemSystem.ItemKey)
                {
                    registerIcon = RysTItemSystem.TryLoadIconPublic();
                    RysTItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == ExfilItemSystem.ItemKey)
                {
                    registerIcon = ExfilItemSystem.TryLoadIconPublic();
                    ExfilItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == UlachItemSystem.ItemKey)
                {
                    registerIcon = UlachItemSystem.TryLoadIconPublic();
                    UlachItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == B47ItemSystem.ItemKey)
                {
                    registerIcon = B47ItemSystem.TryLoadIconPublic();
                    B47ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Ssh68ItemSystem.ItemKey)
                {
                    registerIcon = Ssh68ItemSystem.TryLoadIconPublic();
                    Ssh68ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == CalmanItemSystem.ItemKey)
                {
                    registerIcon = CalmanItemSystem.TryLoadIconPublic();
                    CalmanItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == LK3FItemSystem.ItemKey)
                {
                    registerIcon = LK3FItemSystem.TryLoadIconPublic();
                    LK3FItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == FastMtItemSystem.ItemKey)
                {
                    registerIcon = FastMtItemSystem.TryLoadIconPublic();
                    FastMtItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Pvs14ItemSystem.ItemKey)
                {
                    registerIcon = Pvs14ItemSystem.TryLoadIconPublic();
                    Pvs14ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Gpnvg18ItemSystem.ItemKey)
                {
                    registerIcon = Gpnvg18ItemSystem.TryLoadIconPublic();
                    Gpnvg18ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Pvs31aItemSystem.ItemKey)
                {
                    registerIcon = Pvs31aItemSystem.TryLoadIconPublic();
                    Pvs31aItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == T7ThermalItemSystem.ItemKey)
                {
                    registerIcon = T7ThermalItemSystem.TryLoadIconPublic();
                    T7ThermalItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Tep300ItemSystem.ItemKey)
                {
                    registerIcon = Tep300ItemSystem.TryLoadIconPublic();
                    Tep300ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == ProFlexItemSystem.ItemKey)
                {
                    registerIcon = ProFlexItemSystem.TryLoadIconPublic();
                    ProFlexItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == CrackersItemSystem.ItemKey)
                {
                    registerIcon = CrackersItemSystem.TryLoadIconPublic();
                    CrackersItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == CroutonsItemSystem.ItemKey)
                {
                    registerIcon = CroutonsItemSystem.TryLoadIconPublic();
                    CroutonsItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SlickersItemSystem.ItemKey)
                {
                    registerIcon = SlickersItemSystem.TryLoadIconPublic();
                    SlickersItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == TarkerItemSystem.ItemKey)
                {
                    registerIcon = TarkerItemSystem.TryLoadIconPublic();
                    TarkerItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == AlyonkaItemSystem.ItemKey)
                {
                    registerIcon = AlyonkaItemSystem.TryLoadIconPublic();
                    AlyonkaItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SugarItemSystem.ItemKey)
                {
                    registerIcon = SugarItemSystem.TryLoadIconPublic();
                    SugarItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == IskraItemSystem.ItemKey)
                {
                    registerIcon = IskraItemSystem.TryLoadIconPublic();
                    IskraItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MreItemSystem.ItemKey)
                {
                    registerIcon = MreItemSystem.TryLoadIconPublic();
                    MreItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == PeasItemSystem.ItemKey)
                {
                    registerIcon = PeasItemSystem.TryLoadIconPublic();
                    PeasItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == NoodlesItemSystem.ItemKey)
                {
                    registerIcon = NoodlesItemSystem.TryLoadIconPublic();
                    NoodlesItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == CookedNoodlesItemSystem.ItemKey)
                {
                    registerIcon = CookedNoodlesItemSystem.TryLoadIconPublic();
                    CookedNoodlesItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == TkFastMtItemSystem.ItemKey)
                {
                    registerIcon = TkFastMtItemSystem.TryLoadIconPublic();
                    TkFastMtItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == FastVisorItemSystem.ItemKey)
                {
                    registerIcon = FastVisorItemSystem.TryLoadIconPublic();
                    FastVisorItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == FastVisor2ItemSystem.ItemKey)
                {
                    registerIcon = FastVisor2ItemSystem.TryLoadIconPublic();
                    FastVisor2ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == HexagonAKMSuppressorItemSystem.ItemKey)
                {
                    registerIcon = HexagonAKMSuppressorItemSystem.TryLoadIconPublic();
                    HexagonAKMSuppressorItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MoeAkmItemSystem.ItemKey)
                {
                    registerIcon = MoeAkmItemSystem.TryLoadIconPublic();
                    MoeAkmItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == HexagonAkHandguardItemSystem.ItemKey)
                {
                    registerIcon = HexagonAkHandguardItemSystem.TryLoadIconPublic();
                    HexagonAkHandguardItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Rk3ItemSystem.ItemKey)
                {
                    registerIcon = Rk3ItemSystem.TryLoadIconPublic();
                    Rk3ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Mg47ItemSystem.ItemKey)
                {
                    registerIcon = Mg47ItemSystem.TryLoadIconPublic();
                    Mg47ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Ags74ItemSystem.ItemKey)
                {
                    registerIcon = Ags74ItemSystem.TryLoadIconPublic();
                    Ags74ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Td120001ItemSystem.ItemKey)
                {
                    registerIcon = Td120001ItemSystem.TryLoadIconPublic();
                    Td120001ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == StarkArrgItemSystem.ItemKey)
                {
                    registerIcon = StarkArrgItemSystem.TryLoadIconPublic();
                    StarkArrgItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MiadItemSystem.ItemKey)
                {
                    registerIcon = MiadItemSystem.TryLoadIconPublic();
                    MiadItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == F1st2pcItemSystem.ItemKey)
                {
                    registerIcon = F1st2pcItemSystem.TryLoadIconPublic();
                    F1st2pcItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == ErgoItemSystem.ItemKey)
                {
                    registerIcon = ErgoItemSystem.TryLoadIconPublic();
                    ErgoItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Rotor43ItemSystem.ItemKey)
                {
                    registerIcon = Rotor43ItemSystem.TryLoadIconPublic();
                    Rotor43ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Nt4ItemSystem.ItemKey)
                {
                    registerIcon = Nt4ItemSystem.TryLoadIconPublic();
                    Nt4ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SakerItemSystem.ItemKey)
                {
                    registerIcon = SakerItemSystem.TryLoadIconPublic();
                    SakerItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Kx3ItemSystem.ItemKey)
                {
                    registerIcon = Kx3ItemSystem.TryLoadIconPublic();
                    Kx3ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Vp09ItemSystem.ItemKey)
                {
                    registerIcon = Vp09ItemSystem.TryLoadIconPublic();
                    Vp09ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Rotor43762ItemSystem.ItemKey)
                {
                    registerIcon = Rotor43762ItemSystem.TryLoadIconPublic();
                    Rotor43762ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Vipermod1ItemSystem.ItemKey)
                {
                    registerIcon = Vipermod1ItemSystem.TryLoadIconPublic();
                    Vipermod1ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == CtrItemSystem.ItemKey)
                {
                    registerIcon = CtrItemSystem.TryLoadIconPublic();
                    CtrItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Ds150fdeItemSystem.ItemKey)
                {
                    registerIcon = Ds150fdeItemSystem.TryLoadIconPublic();
                    Ds150fdeItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == AcsItemSystem.ItemKey)
                {
                    registerIcon = AcsItemSystem.TryLoadIconPublic();
                    AcsItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MoefgItemSystem.ItemKey)
                {
                    registerIcon = MoefgItemSystem.TryLoadIconPublic();
                    MoefgItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MoefdeItemSystem.ItemKey)
                {
                    registerIcon = MoefdeItemSystem.TryLoadIconPublic();
                    MoefdeItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MoesgItemSystem.ItemKey)
                {
                    registerIcon = MoesgItemSystem.TryLoadIconPublic();
                    MoesgItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == PdcItemSystem.ItemKey)
                {
                    registerIcon = PdcItemSystem.TryLoadIconPublic();
                    PdcItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MrsItemSystem.ItemKey)
                {
                    registerIcon = MrsItemSystem.TryLoadIconPublic();
                    MrsItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Eotech553ItemSystem.ItemKey)
                {
                    registerIcon = Eotech553ItemSystem.TryLoadIconPublic();
                    Eotech553ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Hhs1ItemSystem.ItemKey)
                {
                    registerIcon = Hhs1ItemSystem.TryLoadIconPublic();
                    Hhs1ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SpecterDrItemSystem.ItemKey)
                {
                    registerIcon = SpecterDrItemSystem.TryLoadIconPublic();
                    SpecterDrItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Monstr2x32ItemSystem.ItemKey)
                {
                    registerIcon = Monstr2x32ItemSystem.TryLoadIconPublic();
                    Monstr2x32ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Ta01nsnItemSystem.ItemKey)
                {
                    registerIcon = Ta01nsnItemSystem.TryLoadIconPublic();
                    Ta01nsnItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == RazorHdItemSystem.ItemKey)
                {
                    registerIcon = RazorHdItemSystem.TryLoadIconPublic();
                    RazorHdItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Pm2ItemSystem.ItemKey)
                {
                    registerIcon = Pm2ItemSystem.TryLoadIconPublic();
                    Pm2ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == OpforAak7ItemSystem.ItemKey)
                {
                    registerIcon = OpforAak7ItemSystem.TryLoadIconPublic();
                    OpforAak7ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == KochergaItemSystem.ItemKey)
                {
                    registerIcon = KochergaItemSystem.TryLoadIconPublic();
                    KochergaItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == ZhukovSItemSystem.ItemKey)
                {
                    registerIcon = ZhukovSItemSystem.TryLoadIconPublic();
                    ZhukovSItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Cqr47ItemSystem.ItemKey)
                {
                    registerIcon = Cqr47ItemSystem.TryLoadIconPublic();
                    Cqr47ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == LasTac2ItemSystem.ItemKey)
                {
                    registerIcon = LasTac2ItemSystem.TryLoadIconPublic();
                    LasTac2ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == Klesch2UItemSystem.ItemKey)
                {
                    registerIcon = Klesch2UItemSystem.TryLoadIconPublic();
                    Klesch2UItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == BaldrProItemSystem.ItemKey)
                {
                    registerIcon = BaldrProItemSystem.TryLoadIconPublic();
                    BaldrProItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == TblItemSystem.ItemKey)
                {
                    registerIcon = TblItemSystem.TryLoadIconPublic();
                    TblItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == UmpOemItemSystem.ItemKey)
                {
                    registerIcon = UmpOemItemSystem.TryLoadIconPublic();
                    UmpOemItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == LeathermanItemSystem.ItemKey)
                {
                    registerIcon = LeathermanItemSystem.TryLoadIconPublic();
                    LeathermanItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == ReadyPackItemSystem.ItemKey)
                {
                    registerIcon = ReadyPackItemSystem.TryLoadIconPublic();
                    ReadyPackItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == PartizanItemSystem.ItemKey)
                {
                    registerIcon = PartizanItemSystem.TryLoadIconPublic();
                    PartizanItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == DayPackItemSystem.ItemKey)
                {
                    registerIcon = DayPackItemSystem.TryLoadIconPublic();
                    DayPackItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == BerkutItemSystem.ItemKey)
                {
                    registerIcon = BerkutItemSystem.TryLoadIconPublic();
                    BerkutItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == ScavPackItemSystem.ItemKey)
                {
                    registerIcon = ScavPackItemSystem.TryLoadIconPublic();
                    ScavPackItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == MysteryRanch2DayItemSystem.ItemKey)
                {
                    registerIcon = MysteryRanch2DayItemSystem.TryLoadIconPublic();
                    MysteryRanch2DayItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == PilgrimItemSystem.ItemKey)
                {
                    registerIcon = PilgrimItemSystem.TryLoadIconPublic();
                    PilgrimItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SsoAttack2ItemSystem.ItemKey)
                {
                    registerIcon = SsoAttack2ItemSystem.TryLoadIconPublic();
                    SsoAttack2ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == SH118ItemSystem.ItemKey)
                {
                    registerIcon = SH118ItemSystem.TryLoadIconPublic();
                    SH118ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                else if (itemId == LBT2670ItemSystem.ItemKey)
                {
                    registerIcon = LBT2670ItemSystem.TryLoadIconPublic();
                    LBT2670ItemSystem.RegisterWithCUCoreLib(customInfo);
                }
                // 图标统计：用于日志汇总。registerIcon 为 null 时 CUCoreLib 一定会写入 MissingItem 占位图，
                // 玩家截图里的"图标丢失"就对应这一项 > 0。
                if (registerIcon == null)
                {
                    iconMissing++;
                    if (iconMissingIds.Count < 12) iconMissingIds.Add(itemId);
                    var iconFileForLog = WeaponItems.TryGet(itemId, out var spec) ? spec.IconFile : "<no spec>";
                    Plugin.Log.LogWarning(
                        $"[WeaponCUCoreLib] registerIcon is null for '{itemId}' (IconFile='{iconFileForLog}'); CUCoreLib will use MissingItem placeholder.");
                }

                // --- 战利池归属与注入频率（替代旧的"每个容器额外掉落"）---
                // category 决定进哪个原版池；FractionalSpawnFrequency 决定每世代注入几个条目。
                customInfo.category = LootTuning.ResolveCategory(itemId, plainInfo.category);
                float lootWeightSum = lootWeights.TryGetValue(customInfo.category, out var weightSum) ? weightSum : 0f;
                float lootFrequency = LootTuning.ResolveFrequency(itemId, customInfo.category, lootWeightSum);

                // CUCoreLib 1.2：优先用公开的 Register(string, ItemInfo, Sprite, float) 重载，
                // 一次性完成"写分数频率 + 注册"；旧版本没有该重载时再退回反射写字段 + 三参 Register。
                // 这里用 SetupItems Postfix 重建出的完整 ItemInfo 注册，
                // 覆盖 Awake + CUCoreLib InjectItems 注入的空壳 CustomItemInfo。
                if (isClientOnly)
                {
                    // 客机不写掉落频率（主机权威），但仍注册图标供 CUCoreLib 运行时替换 Sprite，
                    // 保证服务器同步过来的自定义物品显示正常。
                    ItemRegistry.Register(itemId, customInfo, registerIcon);
                }
                else
                {
                    bool registeredWithFrequency = LootTuning.TryRegisterWithFrequency(
                        itemId, customInfo, registerIcon, lootFrequency);
                    if (!registeredWithFrequency)
                    {
                        if (!LootTuning.TrySetSpawnFrequency(customInfo, lootFrequency) && lootFrequency > 0f)
                        {
                            Plugin.Log.LogWarning($"[Loot] Cannot set spawn frequency for '{itemId}' (CUCoreLib too old?); pooled loot disabled.");
                        }

                        ItemRegistry.Register(itemId, customInfo, registerIcon);
                    }
                }

                // --- 5. 注册之后再注入模板（顺序关键，勿调换）---
                // CUCoreLib 1.0.4+ 在"重复注册同一 ID"时会 ClearTemplateCache(id)，
                // 先注入会被清掉；注册后注入才能留在缓存里供 GetOrCreateTemplate 使用。
                if (!isClientOnly && CustomInstantiate.GetOrCreateTemplate(itemId) != null)
                    templatesInjected++;

                // 注册到 ItemI18nRegistry 并捕获 CustomItemInfo 引用，
                // 使语言切换时 RefreshAll() 能更新名称和描述
                WeaponLocalization.CaptureInfo(itemId, customInfo);

                // 直接设置翻译名称：RefreshAll() 只在语言变化时运行，
                // 武器模组在医疗模组之后加载，RefreshAll() 已跑过不会重跑。
                var regName = WeaponLocalization.Tr(itemId + ".name");
                var regDesc = WeaponLocalization.Tr(itemId + ".desc");
                if (regName != itemId + ".name")
                {
                    plainInfo.fullName = regName;
                    customInfo.fullName = regName;
                }
                if (regDesc != itemId + ".desc")
                {
                    plainInfo.description = regDesc;
                    customInfo.description = regDesc;
                }

                // P1 本地化链路：把翻译后的名称/描述同步注册到 CUCoreLib 官方
                // LocaleRegistry（语言切换与联机快照交由官方处理）。物品引用由上面的
                // WeaponLocalization.CaptureInfo 自带捕获，不再走医疗 ItemI18nRegistry。
                // Register 内部无 ContentReload 断言，RegisterSafe 再做逐项异常隔离。
                WeaponLocalization.RegisterSafe(itemId, customInfo);

                registered++;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning(
                    $"[WeaponCUCoreLib] Failed to register item '{itemId}': {ex.Message}");
            }
        }

        CustomSpawnPatch.InTemplateSetup = false;

        {
            var sampleId = AKMItemSystem.ItemKey;
            var sample = CustomInstantiate.GetOrCreateTemplate(sampleId);
            var hasSample = sample != null && sample.GetComponent<GunScript>() != null;
            Plugin.Log.LogInfo(
                $"[WeaponCUCoreLib] Registered {registered} items, injected {templatesInjected} templates, " +
                $"icons resolved {registered - iconMissing}/{registered}. Sample '{sampleId}' complete: {hasSample}.");
            if (iconMissing > 0)
            {
                // 这些物品会被 CUCoreLib 换成 MissingItem 占位图（玩家反馈的"图标丢失"）
                Plugin.Log.LogWarning(
                    $"[WeaponCUCoreLib] {iconMissing} item(s) registered WITHOUT a valid icon " +
                    $"(will show MissingItem placeholder): {string.Join(", ", iconMissingIds)}" +
                    (iconMissing > iconMissingIds.Count ? ", ..." : ""));
            }
            if (templatesInjected > 0 && !hasSample)
            {
                // 说明注入的模板被清掉了（例如 CUCoreLib 变更了 ClearTemplateCache 时机）。
                // 此时 GetOrCreateTemplate 会回退到 CUCoreLib 自己的模板选择，
                // 生成出来的枪械/弹药盒会外观错误且缺少 GunScript/AmmoScript 配置。
                Plugin.Log.LogError(
                    "[WeaponCUCoreLib] CRITICAL: injected templates are missing from _templateCache right after registration. " +
                    "Custom guns/ammo boxes spawned through CUCoreLib (console/F7 spawn menu/save load/KrokMP) will fall back to the wrong base prefab.");
            }
        }

        // 原版基础预制体可用性汇总（Wine/模拟器/精简安装排查用）：
        // 只要这里报告 missing，弹匣/枪械就会被 CUCoreLib 退化成绷带模板。
        VanillaPrefabFallback.LogSummary();

        // 注册武器配件地堡 + 武器物资箱（世界生成）
        // 结构定义两端由 Plugin.Awake 的 bunker registrations 阶段各注册一次（必须一致），
        // 客机不需要在每次 SetupItems 的 worldgen 窗口里再重复调用一次。
        if (!isClientOnly)
        {
            try
            {
                WeaponCacheBunker.Register();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[WeaponCUCoreLib] WeaponCacheBunker.Register() failed: {ex}");
            }
        }
    }

    /// <summary>
    /// 遍历类型层级（从 type 到 ItemInfo）获取所有公共实例字段，去重。
    /// 与 CUCoreLib ItemRegistry.ToCustomItemInfo 的 GetPublicInstanceFields 逻辑一致。
    /// </summary>
    private static IEnumerable<FieldInfo> GetPublicInstanceFields(Type type)
    {
        var seen = new HashSet<string>();
        for (var current = type;
             current != null && typeof(ItemInfo).IsAssignableFrom(current);
             current = current.BaseType)
            foreach (var field in current.GetFields(
                         BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                if (seen.Add(field.Name))
                    yield return field;
    }

    /// <summary>
    /// 扫描武器模组程序集中所有带有 public const string ItemKey 字段的类型，
    /// 构建 itemId -> Type 映射，用于反射调用 TryLoadIcon()。
    /// </summary>
    private static Dictionary<string, Type> BuildItemTypeMap()
    {
        var map = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        var assembly = typeof(WeaponCUCoreLibMode).Assembly;
        foreach (var type in assembly.GetTypes())
        {
            var keyField = type.GetField("ItemKey",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            if (keyField == null || !keyField.IsLiteral) continue;
            var itemId = keyField.GetRawConstantValue() as string;
            if (!string.IsNullOrEmpty(itemId))
                map[itemId] = type;
        }
        return map;
    }

    /// <summary>
    /// 图标兜底：取基础预制体自身的 SpriteRenderer 贴图。
    /// 用于 ItemSystem 没有可解析图标的情况，避免 CUCoreLib 把 null 图标替换成 MissingItem 占位图。
    /// </summary>
    private static Sprite TryLoadBasePrefabSprite(string itemId)
    {
        if (!ConsoleSpawnPatch.CustomItemPrefabs.TryGetValue(itemId, out var basePrefabId))
            return null;

        var prefab = VanillaPrefabFallback.Load(basePrefabId);
        if (prefab == null) return null;

        var sr = prefab.GetComponent<SpriteRenderer>();
        return sr != null ? sr.sprite : null;
    }

    /// <summary>
    /// 通过反射调用 ItemSystem 类的 TryLoadIcon() 方法获取图标 Sprite。
    /// 镜像医疗模组 MedicalItemDef.ResolveIcon() 的实现。
    /// 注意：只匹配**无参**重载——部分 ItemSystem（护甲插板/弹药盒）的 TryLoadIcon 带参数，
    /// 若用 GetMethod 取到带参版本再以 null 参数调用会抛异常，导致图标静默丢失。
    /// </summary>
    private static Sprite ResolveIcon(Type itemSystemType, string itemId)
    {
        // 单一物品表 + 官方 AssetLoader：按 PNG 尺寸归一化 PPU，取代 330 处手工 Sprite.Create。
        if (WeaponItems.TryGet(itemId, out var spec) && !string.IsNullOrEmpty(spec.IconFile))
        {
            var officialIcon = WeaponAssets.GetIcon(spec.IconFile);
            if (officialIcon != null) return officialIcon;
            // 找不到时继续走下面的旧反射回退，但必须留痕
            Plugin.Log?.LogWarning($"[WeaponAssets] icon '{spec.IconFile}' for '{itemId}' not found; falling back to legacy TryLoadIcon.");
        }
        try
        {
            var method = itemSystemType.GetMethod("TryLoadIcon",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                null, Type.EmptyTypes, null);
            return method?.Invoke(null, null) as Sprite;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning(
                $"[WeaponCUCoreLib] Failed to resolve icon for '{itemId}': {ex.Message}");
            return null;
        }
    }
}
