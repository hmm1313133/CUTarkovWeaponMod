using System;
using System.Collections.Generic;
using System.Reflection;
using CUCoreLib.Data;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using CUCoreLib.Saving;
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
        WeaponTemplateFactory.Invalidate();

        // W3：219 个完整 CustomItemInfo 已在 Awake 一次注册；这里只补运行时模板字段。
        Runtime.Simulation.AmmoTemplateFields.Apply();
        Runtime.Simulation.GunTemplateFields.Apply();

        // 纯客机不预创建 219 个 GameObject，避免 worldgen 期间消耗全局 RNG。
        if (WeaponExecution.IsClientOnly) return;

        int templatesInjected = 0;
        bool previousSetup = CustomSpawnPatch.InTemplateSetup;
        CustomSpawnPatch.InTemplateSetup = true;
        try
        {
            foreach (var id in WeaponItemRegistration.WeaponItemIds)
                if (CustomInstantiate.GetOrCreateTemplate(id) != null) templatesInjected++;
        }
        finally
        {
            CustomSpawnPatch.InTemplateSetup = previousSetup;
        }

        var sample = CustomInstantiate.GetOrCreateTemplate("akm");
        bool hasSample = sample != null && sample.GetComponent<GunScript>() != null;
        Plugin.Log.LogInfo($"[WeaponCUCoreLib] Definition registration complete; templates={templatesInjected}, sample akm complete={hasSample}.");
        if (!hasSample)
            Plugin.Log.LogError("[WeaponCUCoreLib] CRITICAL: the AKM template is missing GunScript after template setup.");

        VanillaPrefabFallback.LogSummary();
        try { WeaponCacheBunker.Register(); }
        catch (Exception ex) { Plugin.Log.LogError($"[WeaponCUCoreLib] WeaponCacheBunker.Register() failed: {ex}"); }
    }
}
