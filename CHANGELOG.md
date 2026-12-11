# Changelog - CUTarkovWeaponMod

All notable changes to this project will be documented in this file.

## [未发布] v3.0.0（W1–W6，联机与存档语义未实机验证）

> 目标环境不变。**本节全部内容只经过 Release 构建（0 错误 / 0 警告）、静态回归（287 通过 / 0 失败）
> 与集成测试（16 通过 / 0 失败 / 1 按约定跳过）；联机与存档语义未做双端实机验证。**
>
> 「实机反馈修复」两节分别对应第一轮（9 项）与第二轮（4 项）实机验证发现的问题，**均尚未经过新一轮实机复测**；
> 其中弹匣状态、倍率切换、客机电量等联机项仍需双端日志确认。
> 第二轮的后坐力补偿只在正式版启用（Demo 版保持原版表现），上抬幅度需实机确认。

### 实机反馈修复（第二轮实机验证：4 项）

- **倍镜倍率过大**：原版没有画面放大，mod 的前瞻强度 = 原版 `HandleCameraPosition` 里的常量 5 × `ZoomFactor`，
  而原版 `autozoomgoggles` 的强度就是常量 5。旧值取「标称 × 1.5」（3x→4.5、4x→6、6x→9、8x→12）。
  现按护目镜定标：新增 `AttachmentDefs.GogglesBaselineNominal = 3f` 与 `ZoomFactorFor(nominal) => nominal / 3f`，
  3x 档与护目镜完全一致，其余按标称倍率等比（4x≈1.33、6x=2.0、8x≈2.67）。
  六个倍镜改为用标称倍率定义（hhs1 1/3、specterdr 1/4、monstr2x32 2、ta01nsn 4、razorhd 1/3/6、pm2 1/3/6/8）；
  `AttachmentDef.ZoomNominals` 只用于 HUD 档位标签，`Hhs1ZoomUiPatch` 不再硬编码 "4x" / "2x"，单档倍镜标签随之修正。
- **枪械没有上下后坐力**：两版 `GunScript.Fire` 都仍有 `gunangle += knockBack * 8f`，但正式版 `Body.HandleVisuals`
  每帧覆写持枪朝向（回正系数 25f，Demo 为 8f），把上抬直接抹平。新增 `Runtime/Presentation/GunRecoilKick`：
  开火时累计上抬角度（`knockBack × 8` 度，已含配件倍率，上限 60 度），在 `Body.HandleVisuals` 后置按
  `Time.deltaTime × 8` 回正并叠加到持枪 transform；仅在正式版启用（以 `Body.forceNoMovement` 字段是否存在区分），
  Demo 版保持原版表现，不与原版上抬叠加。
- **rk2 等配件没有名称和介绍**：Lang 里 8 个前握把（`foregrip_*`）与 2 个护木（`handguard_*`）只有带前缀的 key，
  而注册只查 `<id>.name`。新增 `Core/LocalizationKeys` 统一候选顺序，注册、语言切换与 `weapondiag` 共用
  `WeaponLocalization.TryTrItem`；不改动 Lang 数据。新增 `LocalizationCoverageTests` 锁定中英文全部可解析、
  且只有这 10 项走别名前缀。
- **M4 生成时显示带默认弹匣的贴图 / RPD 装卸弹匣同一张贴图**：CUCoreLib `ApplyGunProperties` 在 `Item.Start`、拾取、
  掉落时把 `GunScript` 的四个状态贴图字段全部重置成注册图标（带弹匣那张）；原版 `GunScript.Update` 只按
  `racked` / `hasMag` 在四张之间选，没有合成器的枪（RPD / USP / VSS / AA12 / MP133 / MP153）装卸匣不刷新世界贴图。
  新增 `GunVisuals.RestoreStateSprites(Item)`：SKS 走 `SksCurrentBaseIcon`，其余用 `BaseIcon` / `NoMagIcon`，
  并按当前 `racked` / `hasMag` 写回 `SpriteRenderer`；`SuppressorSystem.RebuildVisual` 回退分支、`GunSpriteRefreshPatch`
  非重合成分支、`GunVisualResyncPatch` 自动拾取 / 掉落补丁在不需要重合成时改为恢复状态贴图。
  `bigstick_mag` 现纳入「需重合成」的弹匣集合（上一轮曾排除），因为按定义恢复状态贴图会把它冲掉。

### 实机反馈修复（第一轮实机验证：9 项 + 弹盒世界图标）

- **世界体积（弹挂 / 头盔 / 护甲过小，钥匙卡过大）**：v3 把世界图标 PPU 统一归一化为最长边 2 个世界单位，
  与 v2.1.0 逐物品手写的 PPU 不一致。恢复显式世界图标 PPU：弹挂甲 / 护甲 / 胸挂 6、头盔 / 面罩 8.5、
  插板 32、背包 6、食物 16（MRE 8）、钥匙卡 18 / 18 / 14、弹盒 `box_*` 16。
  新增 `WeaponAssets.ResolveWorldPpu` / `GetWorldIcon`，显式值使用独立缓存变体 `"world"`（与 `"worn"` / `"icon"` 分开，
  同一张 PNG 的不同 PPU 不会互相覆盖）；注册期（`WeaponDefinitionRegistrar`）与生成期（`ItemDefinitionConfiguration`）走同一条路径。
  穿戴图 PPU 不变。钥匙卡 18 / 18 / 14 按实机「过大」反馈取较小值，不等同于 v2.1.0 注册世界图标的实际取值。
- **Glock 弹鼓贴图与卸匣掉落 17 发弹匣**：`GunLoadMagPatch` 在 v3 W2 迁移（`f300391`）时丢了类级
  `[HarmonyPatch(typeof(GunScript), nameof(GunScript.LoadMag))]`，只剩方法上的 `[HarmonyPrefix]`，
  整个装匣补丁从未被 Harmony 安装。补回类级特性后装匣链路才会写 `holder.currentMagId`，弹鼓贴图与卸匣物品随之正确。
- **客机弹匣状态**：新增客户端→服务端的 `mg` 消息（`SyncMagState` / `ServerMagState`），客机弹匣状态不再只依赖主机全量状态覆盖。
- **客机设备不耗电**：`NightVisionController.DrainBattery` 在主机 / 服务器 / 单机直接扣本机 `condition`；
  客机本地扣一份提供即时反馈，并每秒通过 `WeaponMpSync.ReportPoweredDrain` 上报主机
  （单次上限 0.05，只允许 `PoweredWearableDefs.All` 登记的物品）。主机同步时为整值覆盖，不会双倍累加。
- **手枪原版红色镭射**：新增 `Runtime/Presentation/InheritedLaserCleanup`。只清理「有 `SpriteRenderer`、
  除 `Transform` / `SpriteRenderer` 外没有其它组件、sprite 与主渲染器不同、且不属于本 mod 设备节点与枪口 / 粒子 / 抛壳关键词」的子物体，
  不处理 `item.transform` 本身；接入手枪模板配置与 `Item.Start` 后置，每个保留 / 删除决定都记日志。
- **后坐力未生效**：静态调查未找到确定根因（原版 `GunScript.Fire` 用 `knockBack` 做反冲与枪口上抬，
  CUCoreLib 1.2 的 `ApplyGunProperties` 会写 `GunProperties.KnockBack`，配件倍率是 Fire 前置临时改、Finalizer 还原）。
  加入运行时兜底：`GunConfiguration.EnsureKnockBack` 在开火前按定义值校正实例 `knockBack` 并节流记录 Warn，
  `[GunConfiguration]` 诊断日志增加 `knockBack=` 字段；下一局日志出现 `runtime repair at fire` 即可确认实例没拿到定义值。
  在拿到运行时证据前不改动原版后坐力算法。
- **主机倍率被立刻拉回**：原版 `PlayerCamera.HandleVariables` 每帧执行 `zoomTime -= Time.unscaledDeltaTime`；
  `AttachmentOpticController` 改为在目标倍率 > 0 时每帧重申 `PlayerCamera.main.zoomTime`，
  关闭时仍只在状态变化时写一次，避免覆盖原版 `autozoomgoggles`。
- **客机无法切换倍率**：客机广播路径原先只同步 `attachmentIds`，不挂 `AttachmentOpticController`；
  新增 `WeaponMpSync.SyncOpticController`，接入 `ClientAttachInstall` / `ClientAttachDetach` / `ClientFullState`，
  没有倍镜时销毁控制器，同一个倍镜已存在时保留当前档位不重置。
- **改装枪在世界中的外观不变**：`GunSpriteRefreshPatch` 的 `Item.Start` 后置改为在有配件 / 弹鼓时重新合成世界贴图；
  新增 `GunVisualResyncPatch`（`Body.AutoPickUpItem` / `Body.DropItem` 后置，`[HarmonyPriority(Priority.Last)]`）；
  `GunVisualComposer` / `M4VisualComposer` 改为先写背包图标、再写四个枪械 sprite 字段，
  避免被 CUCoreLib `SetRuntimeIconOverride` 触发的 `ApplyCustomItemRuntime` / `ApplyGunProperties` 冲掉。
  重合成触发条件：本 mod 的枪械且 `holder.attachmentIds.Count > 0`，或 `currentMagId` 为 `x47mag` / `mag560` / `g50_mag`；
  `bigstick_mag` 只换 Glock 基础贴图，不作为弹鼓触发条件。
  联机镜像枪的 `attachmentIds` 可能晚于 `Item.Start` 到达，客机上其他玩家的枪与掉落枪仍需实机复核。

### W6 收尾 + 审计剩余项（L13 / G8 / R17）

- **L13 防弹钢减伤**：`BunkerTileDamagePatch.DamageMultiplier` 由 `0.95f` 改为 `0.25f`
  （承受 25% 伤害 / 减免 75%），由用户决定按设计意图取值；常量与三处注释同步。
- **G8 护木前提提示**：`GetForegripMissingPrereq` 不再返回 3 个代表 ID，改为返回标记
  `SuppressorSystem.AnyHandguardPrereq`；改枪面板命中标记时统一显示「需先安装任一改装护木」
  （新增 `wm.gunsmith.reason.need_any_handguard` 中英文案）。安装 / 隐藏判定不变。
- **R17 死字段**：删除 `WeaponMpSync` 的 `LastFullStateJson` / `LastFullStateSent` 及其 `Clear()`。
- **死代码清理**：删除 `Framework/GunPrefabCleanup.cs`（`RemoveInheritedLaser` 无任何调用方）。
  普查口径：去注释后按类型名统计全库引用；带 `[HarmonyPatch]` 特性的类由 `PatchAllIsolated` 自动挂载，
  一律保留；`Core/Net48Polyfills.cs` 是编译器 polyfill，保留。
- **纯逻辑模块接回生产路径**：`Core/WeaponLootMath.ResolveSpawnFrequency` 此前只在测试里被引用，
  现接回 `LootTuning.ResolveFrequency`（`Mathf.Clamp` 对 NaN 不生效，CUCoreLib 又拒绝 NaN / Infinity）；
  有限值行为不变。
- 版本号升 3.0.0（csproj / `Plugin.ModVersion` / 静态测试断言 / `make_release.ps1` 默认值）；
  README 头部与依赖说明更新（v3 起不再硬依赖医疗 mod），ITEMS.md 头部注明数值来源已迁移到 `Core/Defs`。
- 客机起始钥匙卡保持现状（用户确认：客机本来就不需要）。

### W5 存档补齐

- 存档 key 换成 `cutarkovweapon.item.v3`；旧 key `cutarkovweapon.runtime` 不再注册，v2.1 旧档
  只会得到 CUCoreLib 的一条 unknown provider 警告，不报错、不迁移。
- `WeaponItemSaveProvider` 改为全量 schema：`currentMagId` / `attachments` / `noBattery` 与四个设备电量
  即使为空也写入，Restore 先清空再填。关闭审计 R22（读档后已拆配件凭空回来）；
  R20（旧 v1 档缺 `feedType` / `magCapacity` 丢子弹）随旧档不再读取一并关闭。
- 掉落记录从进程级实例 id 静态集合改为世界状态 `Runtime/Simulation/WorldDropLedger`：
  每张新世界开始生成（`WorldGeneration.InstantiateWorld`）时换世界序号，标记写在掉落点对象上；
  记录只在本世界内有效，读档后的新世界重新掷骰。删除 `_processedContainers` / `_processedMedcrates` /
  `MaxProcessedInstanceTrack` 与死代码 `MedcrateCalls` / `MedcrateSkippedDup`。
- **不注册世界存档 provider**：原版 `SaveSystem.SaveGame` 只存身上的物品，存档只发生在换层（`SaveAndExit`），
  读档时世界整张重新随机生成；CUCoreLib 的世界 provider 只存自定义建筑的位置 / 血量。
  地上 / 容器里的枪读档后不存在，因此不做跨层保留（用户决定，不改平衡）。

### W4 联机分层

- 传输收敛：`Runtime/Compat/TogetherTransport` 成为唯一传输，删除 `Framework/TogetherMpTransport.cs`
  与 CUCoreLib `MultiplayerApi` 备用通道；注册重试 120 次后写 Error，会话缓存上限 16 并淘汰最旧。
- 回调角色：新增 `Core/Rules/InvocationRules` + `Runtime/Invocation/Invocation`。
  三种角色（本机 / 权威 / 重放）都落地状态；音效 / 提示只在本机操作者机器上播放；
  世界物品创建与物品镜像销毁只在权威端。
- 配件装卸：`AttachToGun` / `DetachCascade` / `DetachSingle` 改为角色感知单一路径，
  客户端不再提前 return、主机不再替客机出声；`SuppressLocalInventoryDrop` 删除。
- 装匣链路：新增 `Core/Rules/MagazineRules` 与 `Runtime/Compat/MagazineCombinePatch`，
  处理 Together 接管 `Body.CombineItems` 之后 `GunScript.LoadMag` 不执行的问题
  （匣型白名单、弹药盒、SKS 弹仓守卫、`magCapacity` / `currentMagId` 补齐、夹取弹量）。
- 卸弹 / 退膛：表现按操作者分离；拉栓退膛改为客户端上报、主机校验口径后生成。
- 地堡 / 守卫：读卡器、医疗包、装备箱、子弹箱、守卫掉落只在权威端执行，客户端发请求。
- 开火：效果按 Together tracker 的持枪 Body 计算；加长枪管扳机拦截只对本机玩家生效。

### 复核 W3 时修掉的问题

- 开火时漏掉「瞄准进度 → 散布倍率」（所有枪散布回到基础值，准星却仍显示瞄准后的锥角），已恢复。
- 删除每发子弹写日志的临时 `GunFireDiagnosticPatch`。
- `AttachmentVisuals.Texture` 改为按 itemId 缓存（此前每次装卸泄漏贴图）。
- `sks_a5_mag` 重新占 Magazine 槽（弹匣槽互斥此前失效）。
- 图标 PPU 回归：约 38 个配件的背包图标与 4 个 AKM 后托的世界图标与 v2.1.0 不一致。
  已从 HEAD 的 81 个 `*ItemSystem.cs` 逐项提取旧 PPI，写进 `AttachmentDefs.LegacyIconPpu`（88 项）
  并统一写回注册图标与世界图标；静态测试逐项锁定。

### W4 收尾（审计剩余小项）

- 删除 `SuppressorSystem` 里 6 个已无引用的效果常量与 `AttachmentVisuals.Sound`（无调用者）。
- `GetBurstGunAngleDelta` 单行包装合并进 `CalculateBurstGunAngleDelta`。
- `AttachmentOpticController.IsZoomed` 补括号（可达状态下行为不变）。
- `WeaponDefinitionRegistrar.ResolveFrequency` 启动期 O(n²) 改为注册前一次分类权重快照。
- `WeaponItemSaveProvider` 删除 hhs1 专用控制器恢复块（已由「变倍瞄具」通用循环覆盖）。
- 头盔兼容维持现状：`gpnvg18` / `pvs31a` 不兼容 `6b47`，与 v2 的有效门控一致。
- 文档：计划文档补记加长枪管恢复边界的有意差异，附录 A 补两条「注释 / 文案与代码不一致」。

> 本节验证：Release 构建 0 错误 / 0 警告；静态回归 **280 通过 / 0 失败**；
> 集成测试 16 通过 / 0 失败 / 1 跳过。联机语义仍未实机验证。

## [2.1.0] - 2026-11-29（架构对齐，进行中）

> 目标环境：Casualties: Unknown **v1.0.2** / Unity 2022.3.62 / BepInEx 5.4.23.5 /
> CUCoreLib **1.1** / Together-CasualtiesMP **5.5.5** / HarmonyX **2.9**。
> 按 `CUTarkovMedicalMod` v0.5.0 的 `Core/` 契约做架构对齐。
> **验证方式**：静态分析 + `dotnet build -c Release`（0 Error）+ 静态回归测试库；
> 未做实机联机验证。Harmony 实际安装顺序 / ContentReload 时序 / 双端同步仍需实机日志复核。

### 构建链（此前在本工作区完全无法编译）

- `CUTarkovWeaponMod.csproj` 的三条 `../TKF_medical/...` 引用修正为当前布局；
  未入库的 `CUCoreLibRef` 桩项目改为直接 `<Reference>` 真实 `$(BepInExDir)/plugins/CUCoreLib.dll`，
  与医疗 v0.5.0 保持同一编译期引用形态。
- 新增 `<Compile Remove="tests/**/*.cs" />`：独立的 net8.0 测试工程不再被 SDK 默认 glob 收进主插件。
- 版本号 `2.0.0.2` → `2.1.0`（`Plugin.ModVersion` 与 csproj 一致）。

### 架构：新增 `Core/`（14 + 1 个文件）

按医疗 v0.5.0 移植 10 个领域无关基础设施并参数化为 `cutarkovweapon` 前缀：
`WeaponIconSizing`（PNG IHDR→PPU 归一化）、`WeaponLootMath`（小数掉落频率）、
`WeaponExecution`（单一权威判定 → `CUCoreLib.Networking.MultiplayerApi`）、
`WeaponSync`（`SyncEnvelope v3` 单通道）、`WeaponAssets`（官方 `AssetLoader`）、
`WeaponLocalization`（官方 `LocaleRegistry`）、`WeaponConfig`（`ModOptionsRegistry`）、
`WeaponDiagnostics`、`WeaponStateSerializer`、`WeaponUseAttribute`，
以及 `WeaponIds` / `WeaponLog` / `WeaponMoodles` / `Net48Polyfills`。
新增 `Core/WeaponItemSpec.cs`：由脚本从 `Framework/` 只读扫描生成的 **219 条单一物品表**，
作为所有 id 清单的唯一事实来源（详见 `docs/ITEM_SPEC_AUDIT.md`）。
`Core/` 零反向依赖：不引用 `CUTarkovMedicalMod`、`Framework/`、`Integration/` 或 `Plugin.Log`。

### 启动：`Plugin.cs` 重写

- 12 个具名 `Run(stage, action)` 阶段，各自 try/catch 并把失败汇入启动自检；
  同一阶段+异常类型只上报一次，避免 `Update()` 每帧刷屏。
- `PatchAllIsolated`：逐类 `CreateClassProcessor(type).Patch()` + 各自 try/catch，
  替代裸 `harmony.PatchAll()`（HarmonyX 2.9 下一个补丁类抛异常会中断后续全部安装，
  医疗 v0.4.5 曾因此 36 个补丁失效）。19 次手动 patch 全部保留，整理为 5 个 `Install*` 方法。
- 接入 `WeaponConfig` 总开关（构造失败降级为默认配置而非禁用整个 mod）、
  `WeaponAssets.Initialize`、`WeaponLocalization.Translator`、`WeaponDiagnostics.ReportStartup/Validate`。

### P0：确定性新版断供与已确认 bug

- 删除 `WeaponTemplateFactory.cs` 的 `<Stats>k__BackingField` 反射（v1.0.2 `Item.Stats` 是计算属性，恒 no-op）。
- `WeaponItemSaveProvider` 找 `ConfigureCustomItem` 改为 `BindingFlags.Public` 优先 + `NonPublic` 回退
  （医疗 v0.5.0 已把该方法改为 `public static`；原写法导致读档不重配枪械）。
- 补 3 处 `SetTags()`：`BlueAreaKeycardItemSystem` / `WeaponRoomKeycardItemSystem` / `LeathermanItemSystem`
  —— 医疗日志中 `[HasTag] actualTags is null` ×646 的根因。
- 删除 `WeaponMpSync` 的 `KrokoshaCasualtiesMP` 死 fallback（5.5.5 无此程序集），解析失败改为带目标名告警。
- `WeaponCUCoreLibMode.Initialize()` 三段隔离；三个地堡 `Register()` 加幂等守卫
  （应对 `ContentReloadSession.AssertNotActive` 与重复注册）。
- 清理全库空 `catch {}`，失败必须留痕。
- 修正 `WModLoc` 两处空 catch。

### 验证

- 新增 `tests/CUTarkovWeaponMod.Tests/`：net8.0 控制台 runner，零 NuGet 包；
  纯逻辑层直接 `<Compile Link>` 主项目 `Core/WeaponIconSizing.cs` / `WeaponLootMath.cs`，
  静态规则层锁定上述全部架构不变量。
- `dotnet build -c Release` = **0 Error / 286 Warning**（均为既有 nullable 告警，
  集中在 `WeaponCUCoreLibMode.cs` / `WeaponMpSync.cs`；`Core/` 零告警）；
  `dotnet run --project tests/... -c Release` = **30 passed / 0 failed（ALL GREEN）**。

### 注册时机：方案 3（owner scope 幂等重放）

- 新增 `Core/WeaponRegistrar.cs`：BepInEx `Awake` 用
  `using (ItemRegistry.BeginOwnerRegistration(WeaponIds.OwnerGuid))` 把 219 个 id 提前放进
  `RegisteredItems`，让 CUCoreLib 的 `ItemRegistry.TryGetIcon` 在 `Item.SetupItems` 期间即可命中
  （`No item icon was found` ×219 的结构性修复，`InjectSingleItem` 会自动补 `SetTags()`）。
  只使用代码确证的 `Id`/`Prefab`/`IconFile`；`SpriteScale` 依赖 `CustomItemInfo` 字段默认 `1f`，
  频率传 `0f` 中性占位 —— **推断数值不进入任何运行时结构**。
- `Plugin.cs` 新增 `Run("official registration", ...)` 阶段。**旧路径已移除**：
  goal round 5 按「不用保留旧路径」删除了 `Advanced.EnableOfficialRegistration` 回退开关，
  官方注册为唯一路径，不再有「关掉官方注册、退回纯 Postfix」的双轨。
- **Postfix 注册链路零行为改动**：`Framework/WeaponItemRegistration.cs` 的 208 次
  `EnsureRegisteredInItemTable()` 与 `WeaponCUCoreLibMode.OnItemsSetup()` 的全部玩法数值逻辑原样保留，
  仍用 `LootTuning.TryRegisterWithFrequency` 以真实数值重新注册并重新预热模板。
  曾评估「差集跳过重复 Register」，但那会让 `RegisteredItems[id]` 永远停留在最小 `CustomItemInfo`、
  真实数值只留在 `GlobalItems` 的普通 `ItemInfo`，而双轨谁最终胜出静态不可判定 —— 已撤销，
  并在 `tests/` 加静态回归规则锁定。
- 完整分析、候选方案对比与回退判据见 `docs/REGISTRATION_TIMING_AUDIT.md`。

### 已知边界

- 图标链路已收敛到 `WeaponAssets`（官方 `AssetLoader` + PNG IHDR 反算 PPU），但 115 段旧反射白名单与
  `TryLoadBasePrefabSprite` 保留为安全网；2 个插板图标名藏在运行时插值，`IconFile` 仍为空。
- 仍保留对 `CUTarkovMedicalMod` 的 `HardDependency` 与约 200 处 `using CUTarkovMedicalMod.Framework`
  （过渡期，与医疗 v0.5.0 自身保留 `I18n`/`KrokMpHelper` 一致）；MedicalMod 本身保持不动。
- **必须实机日志确认**（静态不可判定）：`Bulk injected N items` 是否覆盖 219、
  `No item icon was found` 是否归零、读档后枪械 `GunScript`/弹匣恢复、联机双端、
  两个 `Item.SetupItems` Postfix 的先后、ContentReload 热重载重放、物品/背包图标尺寸。
  回退判据见 `docs/REGISTRATION_TIMING_AUDIT.md` §5。

### 玩法逻辑审查与修复（详见 `docs/GAMEPLAY_AUDIT.md`）

三个只读子代理分块审查 245 个生产 `.cs`，共发现 **50 条**可静态判定的逻辑问题
（Critical 6 / High 13 / Medium 31）。另经反编译 `Assembly-CSharp/Item.cs:21/202/80` 核实
`Item.condition` 是 **0~1**，推翻了 `JamChancePatch` 里「怀疑 0~100」的误判——
「60 耐久几乎全卡」的真因是 `JamChanceFinalPatch.Postfix` 覆写，不是量纲。

按「静态可安全修 / 需实机日志 / 需产品决策」三档处理，本轮修复 **34 个生产文件（+369/−144）**：
- **Critical**：`JamChanceFinalPatch.Postfix` 缺 `InFire` 守卫导致每发 3 次卡壳判定（实际 `1-(1-p)^3`）；
  专用服务器 `!IsHost` 误判（地堡不掉战利品、退弹幽灵子弹、NVG/弹挂校验被绕过）。
- **High**：中文 8 条前握把开镜描述整组旧值、合成画布未算 `Scale` 裁切贴图、
  `RecipeSpritePatch` 任意缓存图标屏蔽正确兜底 + 漏 5 个配方产物、
  三个地堡 `Register()` 幂等整体复位导致重复注册、TEP-300 音量每帧累乘发散、
  跨体守卫吞掉维修套件、5 个键位改键不持久化、蓝/红区以外的 `!IsHost` 统一。
- **Medium（节选）**：`LootTuning` 旧版 int 回退把 <0.5 小数频率压成 0、`CustomMagIds` 缺 3 个弹匣、
  `WeaponPartIds` 漏 `pdc`（8 个光学瞄具前提）、蓝卡扣 5% 而描述 2%、
  配方追加无重入防护、NVG 静态状态跨局残留、瞄准缓存满 256 清空正在开镜的枪、
  键位恢复一次性失败永久禁用、scopezoom 翻译/持久化缺失。

**只登记不改（需实机双端日志）**：`ci`/`mg` 消息与 `ReportConsumeItem` 死链、
`SuppressorSystem.cs:1606` 全局提前 return（联机物品复制）、`IsTogetherInstalled` 晚加载、
30s 全量 `fs` 漏字段、卸配件电量、Together 重连/会话缓存、蓝红区多人门控、AA-12 `feedType` 口径。
**需产品决策**：存档 schema 版本策略、防弹钢减伤目标值（`0.95f` 还是 `0.25f`）。

新增 `tests/CUTarkovWeaponMod.Integration/`（net8.0、零 NuGet）：用 `Assembly.Load(byte[])` +
`AssemblyResolve` 真实加载 7 个游戏/依赖程序集，做**程序集级契约校验**——官方 API 签名、
56 个 Harmony/AccessTools 目标、`CustomItemInfo.SpriteScale` 默认值 `1f`、219 条物品表，
**13 passed / 0 failed / 1 skipped**。边界写进 README：这是契约校验，不是运行时功能验证，
不能实例化 `MonoBehaviour`/`Item`、不能执行 Harmony patch、不能跑 `Update`/联机双端。

合并后统一复跑：`dotnet build -c Release` **0 Error / 284 Warning**；
静态测试 **30 passed / 0 failed**；集成测试 **13 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### P1：本地化链路收敛到自带 Core + 官方 LocaleRegistry

- `Core/WeaponLocalization.cs` 新增 `Tr(string)` 统一入口（内部走注入的 `Translator`）、
  `Count`、以及 `RegisterSafe`（逐项异常隔离，避免单次注册失败中断 219 个物品）。
- 批量把 **163 个文件 / 401 处** `I18n.Tr(...)` 收敛为 `WeaponLocalization.Tr(...)`，
  并补 `using CUTarkovWeaponMod.Core;`；3 处全限定
  `CUTarkovMedicalMod.Framework.I18n.Tr` 一并消除。`Plugin.Awake` 仍把 `Translator`
  注入为医疗 `I18n.Tr`，因此**行为零变化**；后续切到自带 `Lang/` 实现时这 163 个调用点无需再改。
- `Integration/WeaponCUCoreLibMode.cs` 在 I18n 直写名称之后**增量**调用
  `WeaponLocalization.RegisterSafe(itemId, customInfo)`，把翻译后的名称/描述发布到
  CUCoreLib 官方 `LocaleRegistry`（语言切换与联机快照交由官方处理）。
  **保留** `ItemI18nRegistry.CaptureItemInfo` 与 I18n 直写作为过渡期兜底，避免运行时回归。
  已核对 `LocaleRegistry.Register`（反编译 `LocaleRegistry.cs:58-83`）只写字典、
  无 `ContentReloadSession.AssertNotActive`；医疗 v0.5.0 的 `MedicalLocalization.Register` 同签名。
- 静态测试新增一条规则锁定「禁止直接 `I18n.Tr(` + 必须接官方 LocaleRegistry」。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；
静态测试 **31 passed / 0 failed**；集成测试 **13 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### P1 状态核对与键位 / 配置稳健性收敛

- **纠正此前不准确表述**：核对后确认「键位」「存档」两条链路**早已在官方 API 上**——
  `ModOptionKeybindHelper.cs:26-27` 用 `ModOptionDefinition.Keybind` + `ModOptionsRegistry.Register`
  （方式 1）再手动 `Settings.settings.Add`（方式 2，与医疗 v0.5.0 `NightmareSettings` 同机制）；
  `WeaponCUCoreLibMode.cs:49` 用 `SaveRegistry.RegisterItemProvider` + 官方 `IItemSaveProvider`。
  P1 真正剩下的只有 **配方**（`RecipeRegistry.Register` 全库 0 引用）与
  **多人**（`Core/WeaponSync.cs` 运行时 0 调用点）两条。逐条证据见 `docs/P1_LINK_STATUS.md`。
- `Core/WeaponIds.cs` 新增 5 个键位 id 常量；5 个 `*KeybindPatch.cs` 的 `SettingName`
  改从 `WeaponIds` 读取（单一事实来源，消除两处硬编码漂移）。
- `Core/WeaponConfig.cs` 的 6 个 `ModOptionsRegistry.Register` 改为 `TryRegister` 逐项
  try/catch 隔离 + 失败留痕。已核对 `ModOptionsRegistry.Register` 首行是
  `ContentReloadSession.AssertNotActive`（反编译 `ModOptionsRegistry.cs:27-29`），
  逐项隔离避免整个 Config 构造失败导致 `Settings=null` 级联降级。
- 静态测试新增一条规则锁定「5 个键位 id 归 `WeaponIds` + Config 逐项隔离」。
- 已核对 `RecipeRegistry.Register`（反编译 `RecipeRegistry.cs:34-66`）无 `AssertNotActive`、
  `InjectSingleRecipe`(`:100-129`) 对已存在配方按 key 去重、`NormalizeRecipeIngredients`(`:226-245`)
  只做无害规范化 → 配方链路可沿用「保留旧路径 + 增量官方注册 + 逐项隔离」模式安全接入（下一轮）。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态 **32 passed / 0 failed**；
集成 **13 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### P1 配方链路增量接入官方 RecipeRegistry（goal round 4）

- `Framework/RecipePatch.cs` 的 4 个 add 路径（`AddRecipe` / `AddArmorRecipe` /
  `AddRepairRecipe` / `sugarwater` 直写）在 `recipes.Add(recipe)` 之后统一调新增的
  `RegisterOfficial(recipe, resultId)` → `RecipeRegistry.Register(recipe)`。
- **保留旧路径兜底**：原 `recipe.index = recipes.Count; recipes.Add(recipe);`、
  `_recipesAdded` 重入守卫与 `LogInfo` 全部不变。已核对
  `InjectSingleRecipe`（`RecipeRegistry.cs:100-129`）按 `BuildRecipeKey` 对
  `Recipes.recipes` 里已存在的配方去重，不会重复注入；`Register`（`:34-66`）无
  `AssertNotActive`；`NormalizeRecipeIngredients`（`:226-245`）只做无害规范化。
- **逐项隔离**：每次 Register 单独 try/catch，单次失败只记 Warning，不影响其余约 50 条配方。
- **旧路径已移除**：goal round 5 按「不用保留旧路径」删除了 `EnableOfficialRecipes`
  回退开关；`RecipeRegistry.Register` 为唯一官方注册路径，不再有开关可关闭。
- 静态测试新增一条规则锁定「官方接入 + 保留兜底 + 可回退开关」。
- 未静态确认：`ValidateRecipeReferences` 对自定义 ingredient id 的判定（官方拒绝时
  原 Postfix 路径仍生效，玩法不变，可用开关关闭）。未使用 `BeginOwnerRegistration`：
  `Register` 内部读 ambient owner 而非 scope owner，见 `docs/P1_LINK_STATUS.md`。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态 **33 passed / 0 failed**；
集成 **13 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### 依赖收敛 + 旧路径清理（goal round 5，按「不用保留旧路径」）

- **`KrokMpHelper` 全量直接替换**：24 个生产文件、97 处调用改为自带
  `Core/WeaponExecution`（`IsMultiplayer` / `IsAvailable` / `IsHost` / `IsServer` /
  `ShouldApplyUseEffect` / `ShouldSpawnLoot`），**不保留任何医疗门面调用或兼容双轨**。
  为语义对齐，`Core/WeaponExecution.cs` 新增 `IsServer`（转发 `MultiplayerApi.IsServer`）与
  `ShouldSpawnLoot`（`!IsMultiplayer || IsHost || IsServer`）——已逐方法核对医疗
  `Framework/KrokMpHelper.cs` 的实现，语义一致。
- **删除两个「保留旧路径」开关**：`Advanced.EnableOfficialRegistration` 与
  `EnableOfficialRecipes`（字段 / `Config.Bind` / `ModOptionsRegistry` 选项 / `Plugin.cs` 分支 /
  `RecipePatch.RegisterOfficial` 判断）全部移除。官方注册与官方配方注册现在是唯一路径。
- **配方数据源保留 `recipes.Add`**：这不是兼容兜底，而是当前唯一确定生效的配方来源——
  官方 `InjectSingleRecipe` 对自定义 result/ingredient id 有严格引用校验
  （`ValidateRecipeReferences(..., deferVanillaValidation: false)`，`RecipeRegistry.cs:261-312`），
  静态无法确认 100% 通过；删掉会让约 50 条配方有消失风险。
- 静态测试改配方规则为「禁用回退开关」，新增一条规则锁定
  「禁用 `KrokMpHelper.` / 禁用两个开关 / `WeaponExecution` 必须提供 `IsServer` + `ShouldSpawnLoot`」。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态 **34 passed / 0 failed**；
集成 **13 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### 实机自检指令 `weapondiag`

静态验证覆盖不到运行时事实，新增游戏内可触发的只读自检指令，替代「只能等日志里碰运气」：

- 新增 `Framework/WeaponDiagCommand.cs`，用 CUCoreLib `ConsoleCommandRegistry.Register`
  注册 `weapondiag`（与既有 `vanillablock` 同一机制）。在游戏内控制台输入
  `weapondiag` / `weapondiag <组>` / `weapondiag help` 即可触发。
- **9 组只读自检**：`items` / `icons` / `recipes` / `keybinds` / `localize` /
  `multiplayer` / `save` / `bunkers` / `startup`。触发的是真实代码路径：
  `WeaponAssets.GetIcon`（AssetLoader + PPU）、
  `ItemRegistry.TryGetIcon / TryGetItemInfo / TryGetCustomInfo / GetRegisteredItemIds`、
  5 个 `CurrentKey` getter、219 条 `WeaponLocalization.Tr`、
  `WeaponExecution` / `MultiplayerApi` 各标志、`Recipes.recipes` 与 `Settings.settings` 查询，
  以及反射导出 `WeaponMpSync` / `TogetherMpTransport` / 三个地堡的静态注册状态。
- **日志**：BepInEx 每行 `[WeaponDiag] [组] key=value`；游戏控制台只输出摘要 + 文件路径；
  每次运行落盘 `weapondiag_<组>_<yyyyMMdd_HHmmss>.txt` 到插件 DLL 同目录。
- **只读 + 隔离**：不生成物品、不修改设置、不发联机消息、不改动地堡；
  每组独立 try/catch，一组异常不影响其余组；反射查询失败一律降级为 `n/a`。
- 注册接入 `Integration/WeaponCUCoreLibMode.Initialize()`，与 `VanillaCommand` 一样逐项
  try/catch（`ConsoleCommandRegistry.Register` 有 `AssertNotActive`）。
- 静态回归新增一条规则锁定「指令注册 / 9 组覆盖 / 落盘 / 只读约束」；
  真实程序集集成测试新增 2 条契约检查（`ConsoleCommandRegistry.Register` 签名、
  `Command+Action` 委托）。
- 用法与「子命令 ↔ 待验证项」映射表见 `README.md` 控制台命令章节。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**（新增文件零告警）；
静态 **35 passed / 0 failed**；集成 **15 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### 交互触发指令 `weapontest`（有副作用）

`weapondiag` 只读，只能看状态；`weapontest` 主动触发「必须靠玩家动作才会跑到」的代码路径：

- 新增 `Framework/WeaponTestCommand.cs`，用 `ConsoleCommandRegistry.Register` 注册
  `weapontest`（与 `weapondiag` / `vanillablock` 同一机制），接入
  `WeaponCUCoreLibMode.Initialize()` 逐项 try/catch。
- **7 个用例**：`spawn [id]` / `spawnall [n]` / `sync` / `attach` / `save` /
  `keybinds` / `bunkers`，外加 `all` 与 `help`。
- 触发的真实代码：`ConsoleSpawnPatch.TrySpawnCustomItem`（配置器全链路）、
  `WeaponMpSync.Tick` + `ReportBunkerBox`（发 `t=bb` 测试消息）、
  `CanSync` / `SuppressLocalInventoryDrop` / `ReportAttachInstall`、
  `WeaponItemSaveProvider.Capture` + `Restore`、5 个键位 `Tick()`、
  三个地堡二次 `Register()`。
- **副作用明确声明**：地面上多出 1~20 个自定义物品、1 条测试同步消息、二次注册、
  `Restore` 改刚生成 Item 的运行时字段（不改存档文件）。启动日志与 `help` 都提示
  「测试世界 / 测试存档使用」；批量生成硬上限 `MaxBatchSpawn = 20`。
- `SaveRestoreContext` 构造函数是 `internal(Body, PlayerCamera, WorldGeneration)`，
  用反射按真实签名构造，失败则跳过 `Restore` 并留痕；真实 DLL 契约已由集成测试核对。
- 日志 `[WeaponTest] [用例] key=value` + 游戏控制台摘要 + 落盘
  `weapontest_<用例>_<时间戳>.txt`；每组独立 try/catch。
- 静态回归新增一条规则锁定「指令注册 / 7 组 / 批量上限 / 副作用声明 / 必须触发的真实 API」；
  集成测试新增 1 条 `SaveRestoreContext` 构造签名契约检查。
- 用法与「用例 ↔ 待验证项」映射见 `README.md` 控制台命令章节。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**（新增文件零告警）；
静态 **36 passed / 0 failed**；集成 **16 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### 实机回归修复：枪械被当普通物品（2026-11-29 日志，Critical）

用户实机反馈：枪械拿在手上像普通物品、不能装弹匣、改装/检查弹匣等按钮不显示、
把弹匣拖到枪上直接消失。三份日志（`weapondiag_all` / `weapontest_all` / `LogOutput.log`）
定位到「id 存在但 ItemInfo 是空壳」——原先 `weapondiag items` 只报 `tryGetItemInfo=219`，
不校验内容，所以启动报告全绿却漏掉了这个问题。

**根因链**（反编译 + 日志证据）：

1. `WeaponRegistrar.RegisterAll()`（Awake）用 `new CustomItemInfo { ID = spec.Id }`
   把 219 个**最小** info 注册进 `ItemRegistry.RegisteredItems`。
2. CUCoreLib `ItemRegistryPatches.InjectItems`（`Item.SetupItems` Postfix，
   `ItemRegistryPatches.cs:85-107`）遍历 `RegisteredItems` 调
   `ItemRegistry.InjectSingleItem`（`ItemRegistry.cs:1257-1289`），
   **直接写 `Item.GlobalItems[id] = info`** → 日志 `Bulk injected 261 items.`（42 医疗 + 219 武器）。
3. `WeaponItemRegistryPatch.Postfix` 里 219 个 `EnsureRegisteredInItemTable()` 开头都是
   `if (Item.GlobalItems.ContainsKey(ItemKey)) return false;`（如 `AKMItemSystem.cs:127`），
   key 已被空壳占用 → **全部空转**，完整 `ItemInfo`（`useAction` / `tags="cangetwet,gun"` /
   `usableWithLMB` / `autoAttack` / `category`）从未写入。
4. `WeaponCUCoreLibMode.OnItemsSetup()` 从 `GlobalItems` 反射拷贝出的 `customInfo` 同样是空壳，
   再注册回官方表也修不回来。`Item.Stats => GetItem(id)`（`Item.cs:82`）最终返回空壳，
   游戏按普通物品处理 → 不能装弹匣、按钮不显示、拖拽被当成普通合成消耗。

**修复**：

- `Framework/WeaponItemRegistration.cs` 的 `WeaponItemRegistryPatch.Postfix` 在 219 个
  `EnsureRegisteredInItemTable()` **之前**先 `foreach (var id in WeaponItems.Ids)
  Item.GlobalItems.Remove(id)`，清掉 CUCoreLib 注入的空壳，强制重建完整 ItemInfo。
- 同一 Postfix 末尾的 `OnItemsSetup()` 从完整 `Item.GlobalItems` 反射拷贝真实数值；
  因 `RegisteredItems` 已有该 id，`ItemRegistry.Register` 走 `replaceExisting=true`
  → `InjectSingleItem(..., true)` 把**完整 CustomItemInfo** 写回 `GlobalItems`，
  保留 CUCoreLib 运行时补丁依赖的 `CustomItemInfo` 语义。
- **保留 Awake 的 `WeaponRegistrar`**：它负责 `Item.SetupItems` 期间的图标查询命中，
  并保证 `RegisteredItems` 里已有 id 以触发 `replaceExisting=true`。曾评估直接删除它，
  但那会让 `GlobalItems[id]` 变成普通 `ItemInfo`、改变
  `TryGetCustomInfo(ItemInfo)` 的 `as CustomItemInfo` 语义，静态无法确认无回归，故采用最小修复。
- 静态回归规则改为锁定「Postfix 必须 `Item.GlobalItems.Remove(` 强制刷新 + 必须照常
  `TryRegisterWithFrequency` 重新注册 + 禁止差集跳过」。
- `weapondiag items` 新增**内容校验**：统计 219 条 `withUseAction` / `withGunTag` /
  `usableWithLMB` / `customInfoShells`，并打印 `sample.akm` 的
  `type / useAction / tags / usableWithLMB / autoAttack / category`。
  下一轮实机跑一次 `weapondiag items` 即可确认修复是否生效（期望
  `withUseAction≈219`、`sample.akm.useAction` 非 NULL、`tags` 含 `gun`）。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态 **36 passed / 0 failed**；
集成 **16 passed / 0 failed / 1 skipped**；`git diff --check` clean。
**仍需实机复验**：重新部署后进世界跑 `weapondiag items` + `weapontest spawn`，
确认能装弹匣、按钮出现、拖弹匣不再消失。

### 第二轮实机日志：装弹匣后的两个「不是 bug」现象 + 测试指令补强

`weapondiag items`（18:02）确认上一轮修复生效：`sample.akm.useAction=Use`、
`tags=cangetwet,gun`、`usableWithLMB=True`、`autoAttack=True`、`category=utility`、
`failures=0`；日志也出现 `[AKM] Registered 'akm' (cloned from 'rifle')`，
说明 219 个 `EnsureRegisteredInItemTable()` 不再空转。用户反馈能装弹匣了。

两个新现象经核对均属设计，不是玩法回归：

1. **「无法上弹开枪」**：各 `*MagItemSystem.ConfigureSpawnedItem` 把控制台生成的
   弹匣设为空（`ammo.rounds = 0`，注释「世界生成时由 `SpawnCustomItemAt` 随机装弹」）。
   `weapontest` 走控制台生成 → 装上去 `roundsInMag=0`，日志
   `[HHS-1] Check mag: 空.` / `[GunMagPatch] Unloaded custom magazine 'akm_mag' ..., rounds=0.`
   印证。开枪需要子弹物品（`55645fmj` 等，走 `AmmoScript.LoadRound()`），
   而旧 `weapontest all` 只生成枪 + 空弹匣，没有子弹。
2. **「装弹匣后物品栏图标不变」**：确实设计了 `akm_magout.png`（无弹匣）与
   `akm.png`（有弹匣），`AKMItemSystem` 分别设到 `gun.normalSpriteNoMag` /
   `normalSprite`；原版 `GunScript.cs:268` 按 `hasMag` 切换的是世界/手上的
   `SpriteRenderer.sprite`。物品栏槽位图标来自 `ItemRegistry` 的静态 icon，
   不随弹匣状态变化。

**测试指令补强**（`Framework/WeaponTestCommand.cs`）：

- 新增 `weapontest ammo`：生成枪 + **预装满的弹匣**（`ammo.rounds = ammo.maxRounds`，
  只在测试指令里改，不动任何生产逻辑）+ 2 种子弹物品，并输出 `mag.maxRounds` /
  `preloadedRounds` / `ammoType` / `itemType`。
- 新增 `weapontest gun`（只读）：扫描场上自定义枪的 `GunScript`，导出
  `hasMag` / `roundsInMag` / `magCapacity` / `feedType` / `ammoType` / `racked` /
  `triggerPressed` / `normalSprite` / `normalSpriteNoMag` / `spriteRenderer`。
- `all` 包含 `ammo` 与末尾的 `gun` 只读检查；静态回归规则改为覆盖 9 组，并锁定
  「弹匣必须预装」「gun 转储必须只读」。
- 复验流程见 `README.md`：`weapontest ammo` → 拖满弹匣上枪 → `weapontest gun`
  确认 `hasMag=True` / `roundsInMag>0` → 左键开枪。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态 **36 passed / 0 failed**；
集成 **16 passed / 0 failed / 1 skipped**；`git diff --check` clean。

### 第三轮：日志残留项收敛（无需实机日志，静态可判定）

用户确认单机全流程（装弹匣 / 上弹 / 开枪）正常，不再需要单机日志；剩余联机
R1/R2/R3/R5/R6/R7/R23/R24 仍需双端日志。本轮把日志里剩下几项**静态就能判定**
的残留收掉，全部零玩法语义改动：

1. **两个插板图标为空**：`Framework/Assets/equipment/advancedplate.png` 与
   `cheapplate.png` 实际存在，但 `Core/WeaponItemSpec.cs` 里 `IconFile = ""`，
   导致 `WeaponRegistrar` / `OnItemsSetup` 都打 "icon is null" 并回退占位图。
   已补上相对路径，219 条 spec 现在 `IconFile` 全非空，静态规则锁定。
2. **10 个 `box_*` 弹药盒图标走 base prefab 兜底**：路径本身正确（PNG 均为合法
   PNG，`weapondiag icons` 实测 `assetLoader.loaded=217 / failed=0`）。根因是
   `OnItemsSetup` 只在 `itemTypeMap.TryGetValue(itemId, ...)` 命中时才调
   `ResolveIcon` → 官方 `WeaponAssets.GetIcon`；而 10 个 box 共用
   `AmmoBoxItemSystem`，映射不到就直接掉到 `TryLoadBasePrefabSprite`。
   现补一层兜底：`itemTypeMap` 未命中时仍按 `spec.IconFile` 走官方 AssetLoader。
3. **键位重复注册**：`ModOptionKeybindHelper.RegisterKeybind` 每次调用都无条件
   `ModOptionsRegistry.Register(option)`；Awake 时 `Settings.settings == null`
   返回 false，调用方每帧重试 → 日志 `Ignored duplicate mod option 'cutarkovweapon.gunhotkey_checkammo'`。
   现用 `_officialRegistered` 集合保证官方注册只做一次，重试仅补 `Settings.settings`。
4. **`weapondiag localize` 误报 10 个未翻译 key**：8 个前握把在 Lang 里用
   `foregrip_<id>.name/.desc`，`b10mb19` / `wasr` 用 `handguard_<id>.name/.desc`，
   而自检只查 `<id>.name/.desc`。实际显示名由各 ItemSystem 的 `DisplayName` 提供，
   本来就是对的。现改为按 `id` → `foregrip_id` → `handguard_id` 依次回退，
   并新增 `aliasKeyHits` 统计；期望下一轮 `name.untranslated=0 / desc.untranslated=0`。

新增静态规则 `cleanup:` 锁定以上四点（`WeaponItemSpec.cs` 是被索引排除的大数据表，
走 `ReadProjectFile`）。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态
**37 passed / 0 failed**；集成 **16 passed / 0 failed / 1 skipped**；
`git diff --check` clean。**仍建议实机跑一次 `weapondiag icons` + `localize`**
确认 10 个 box 图标不再 fallback、`name.untranslated=0`，但这不阻塞后续工作。

### 依赖收敛（阶段 1-3）：医疗命名空间 199 → 7 个文件

用户选定「依赖收敛」方向，MedicalMod 保持不动，分三阶段推进，每阶段 0 Error：

**阶段 1：发放请求类型自带化（199 → 16 文件）**

- 新增 `Core/WeaponGrantRequest.cs`，字段与医疗 `MedicalGrantRequest` 一一对应
  （`ItemKey` / `DisplayName` / `Count` / `Source` / `GameItemId` / `SpawnItemId`）。
- 182 个 ItemSystem / 生成点的签名批量替换为自带类型；13 个文件补
  `using CUTarkovWeaponMod.Core;`（其余 190 个本来就有）。
- `Framework/WeaponItemRegistration.cs` 的 `ExternalItemConfigurer` 改为 lambda
  适配：医疗委托仍是 `MedicalGrantRequest`，在边界转成自带请求后进入 219 个配置器。
  **这是全库唯一保留医疗类型编译期推断的位置**。
- 3 处 `ConsoleSpawnPatch.ConfigureCustomItem(item, request)` 与
  `WeaponItemSaveProvider` 的反射重配改为直接调 `WeaponItemRegistration.ConfigureWeaponItem`，
  并等价保留医疗旧路径的 `item.id` / `SetCondition` 兜底。
  （反射路径会把自带请求传给医疗方法，运行时抛 `ArgumentException` 被 catch 吞掉
  → 读档不重配，静态规则已改为锁定自带调用。）
- 183 个文件的 `using CUTarkovMedicalMod.Framework;` 删除。

**阶段 2-3：本地化 / Hover / 剩余 using 收敛（16 → 7 文件）**

- `Plugin.cs` 去掉 `Run("localization", ... I18n.Tr)` 与
  `Run("external language dir", ... I18n.RegisterExternalLangDir)`；
  `WeaponLocalization` 的 `Translator` 默认实现本就自带 `Lang/{lang}.json` 读取，
  `I18n.Count` → `WeaponLocalization.Count`。
- `Core/WeaponLocalization.cs` 新增 `CurrentLanguage`（替代 `I18n.CurrentLanguage`）与
  `CaptureInfo`（替代 `ItemI18nRegistry.CaptureItemInfo`）。
- `UnifiedHoverPatch` 的 `HoverDescriptionHelper.StripEffectsWhenNotExpanded` 是空实现，
  直接删掉这次 no-op 调用。
- 6 个只因原版 `FreshItemDrop` 组件而残留的 using 删除。

**收敛结果**：`using CUTarkovMedicalMod.*` 从 **199 个文件降到 7 个**，
且这 7 个全部是 `ConsoleSpawnPatch.CustomItemPrefabs` / `TrySpawnCustomItem` /
`ExternalItemConfigurer` 的**生成链边界**——医疗 mod 提供游戏控制台 `spawn` 命令的
自动补全与生成入口，去掉会让用户无法在游戏里生成武器，因此保留。
`MedicalGrantRequest` / `I18n` / `ItemI18nRegistry` / `HoverDescriptionHelper` 全库 0 引用。
`HardDependency` 与 `ProjectReference` 保留（边界仍需医疗程序集编译期类型）。

新增静态规则 `deps:` 锁定「医疗命名空间只允许 7 个边界文件 + 全库禁止 MedicalGrantRequest」。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态
**38 passed / 0 failed**；集成 **16 passed / 0 failed / 1 skipped**；
`git diff --check` clean。父仓库 MedicalMod 零改动。

### 本地化复验支撑：weapondiag localize 增加自带 Lang 加载诊断

依赖收敛把 `Plugin.cs` 的 `I18n.Tr` 注入换成 `WeaponLocalization` 自带的
`Lang/{lang}.json` 读取。这是本轮唯一有运行时行为变化的地方，静态验证覆盖不到
「字典到底加载成功没有」，因此给 `weapondiag localize` 补只读诊断：

- `lang.detected`：自带检测到的语言名（`Locale.currentLangName`，失败回退 `zh_CN`）
- `lang.loadedCount`：自带翻译字典条目数（**必须为 > 0**）
- `sample.akm.name` / `sample.akm.nameIsRawKey` / `sample.akm.descIsRawKey` /
  `sample.akm.descLength`：直接看 `Tr("akm.name")` 有没有拿到中文
- 若 `loadedCount=0` 或 `nameIsRawKey=True` 则记 failure

复验步骤见 `README.md`。本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；
静态 **38 passed / 0 failed**；集成 **16 passed / 0 failed / 1 skipped**；
`git diff --check` clean。

### Critical（联机）：客机无法进入世界 —— worldgen 钩子的客户端权威守卫

用户主客机双端日志 + **卸载 WeaponMod 后客机即可正常进入** 的对照实验，确认问题在本 mod。
WeaponMod 双端零 Error / 零 Warning（`61 patches 0 failed`、`219/219 图标`），
不是异常崩溃，而是**静默的 worldgen / body 状态冲突**。

**双端日志证据**（两份日志存在固定时钟偏移 +37.7s，客机快；两次尝试一一对应）：

- 客机 `已连接！` → `STARTING GAME` → `GenerateWorld` → `CLIENT: Finished worldgen`；
  主机也确实收到 `SERVER: Received WorldPlacePlayer` / `Received FinishedWorldgen`。协议握手完成。
- 但客机从 `CLIENT: Waiting at WorldPlacePlayer` 起出现
  `BodyTeleportPacket NB NB(ID:28/82, PLRID:1, ...)` **每 0.5s 一次、共 241 次、约 60s**，
  主机 0 条，最终主机判定客机断开。
- `BodyTeleportPacket NB` 来自 Together 本体 `SyncBody.cs:624`（每收到一个
  `CLIENT_BodyTeleportPacket` 打一行），发送端是 `Server_RemindPlayersCurrentState()`；
  客机卡在 `WorldMP.cs:601-610` 的 `FinishWorldGeneration` 等待循环出不来。
- 可量化的双端不对称：主机 `LootPool injected 4`（2 次）、客机第 2 次连接 `28`；
  主机 `[WeaponCUCoreLib] Registered 219 items` 1 次、客机 2 次；
  主机 `Bulk injected 261` 1 次、客机 2 次；`VanillaBlock` 销毁世界物品主机 13 次、客机 32 次。

**根因**：`Core/WeaponExecution.cs` 的 `IsClientOnly` / `ShouldSpawnLoot` 权威判定
没有覆盖三条 worldgen 钩子，客机执行了主机专属的事：

1. `Framework/KeycardStartGrantPatch.cs` 的 `FinishWorldGeneration` Postfix 在客机
   `Utils.Create` 3 张自定义钥匙卡 + `body.AutoPickUpItem`。Together 用 Prefix 完全替换了
   `FinishWorldGeneration`，本 Postfix 精确落在 `WorldPlacePlayer` → `[join] world clear`
   → `Finished worldgen` 的握手窗口内；客户端多出 3 件服务器不知道的物品，
   让 `FixRejoinBaseline` / inventory sync 永不收敛。
   （医疗 mod 已删除同类 `FinishWorldGeneration` 发放，且世界生成都过 `ShouldSpawnLoot`。）
2. `Framework/WeaponItemRegistration.cs` 的 `WeaponItemRegistryPatch.Postfix` 末尾无条件调
   `Plugin.IntegrationMode?.OnItemsSetup()`；后者每次 `Item.SetupItems` 都重跑 219 次
   `LootTuning.TryRegisterWithFrequency` / `CustomInstantiate.GetOrCreateTemplate` /
   `WeaponCacheBunker.Register()`。客机因断线重连跑了 2 次，改写 loot pool（28 vs 4）、
   在 worldgen 窗口实例化 219 个 GameObject 并消耗全局 `Random.Range`，破坏 seed 重放。
3. `Framework/VanillaBlockPatch.cs` 的 `ItemStartBlockPatch` 在客机每个 `Item.Start`
   销毁世界物品，与 Together 的 `[join] world clear` 重复清理，场景对象集合不一致。

**修复**（统一用 `WeaponExecution.IsClientOnly`；单机 / 主机 / 专用服务器均 false，行为不变）：

- `KeycardStartGrantPatch.Postfix` 开头 `if (IsClientOnly) return;`。
- `VanillaBlockPatch.ItemStartBlockPatch.Postfix` 开头 `if (IsClientOnly) return;`
  （世界物品交由 `[join] world clear` 按服务器基线统一处理）。
- `WeaponCUCoreLibMode.OnItemsSetup()` 计算 `bool isClientOnly`：
  - 客机**保留** `ItemRegistry.Register(id, info, icon)`（无频率）与
    `WeaponLocalization.RegisterSafe` —— 这是 CUCoreLib 运行时给同步物品换图标/名称的查表，必须留。
  - 客机**跳过** `TryRegisterWithFrequency` / `TrySetSpawnFrequency`、
    219 次 `GetOrCreateTemplate`、`WeaponCacheBunker.Register()` 重复调用。
  - 结构定义仍由 `Plugin.Awake` 的 bunker registrations 阶段在**两端各注册一次**（必须一致），
    不做成「主机有客机无」。
- 新增静态规则 `mp:` 锁定三条守卫 + 主机频率注册 + 客机图标查表注册都不被误删。

**验证方法（需实机双端）**：重新部署后进世界，客机日志
`CLIENT: Finished worldgen, sending message to server.` 之后应**不再出现**
`BodyTeleportPacket NB`（或仅 2-3 个），并出现 `[join] starter apply begin/end`；
双端 `LootPool injected` 都应回到 `4`；客机 `[WeaponCUCoreLib] Registered 219 items` 只 1 次。
单机回归：新开一局仍拿到 3 张钥匙卡、219 物品可生成、图标正常。

**已知取舍**：修复后纯客户端暂时拿不到 3 张起始钥匙卡（原设计是「每位客户端各自发放」）。
彻底修法应由主机在 `FinishWorldGeneration` 对 `ScavPlayer.AllPlayers` 的 body 发放，
或通过 `WeaponMpSync` 下发；这是后续改动，不影响本轮「客机能进世界」的判定。

本阶段验证：`dotnet build -c Release` **0 Error / 284 Warning**；静态
**39 passed / 0 failed**；集成 **16 passed / 0 failed / 1 skipped**；`git diff --check` clean。

**剩余链路（P2）**：多人链路收敛到 `WeaponSync` / `MultiplayerApi`（涉及联机时序，
需实机双端日志后再动；玩法审查 R1/R2/R3/R5/R6/R7/R23/R24 已登记在
`docs/GAMEPLAY_AUDIT.md`）。P1 的注册 / 图标 / 本地化 / 配方 / 键位 / 存档至此全部走官方 API。

**剩余依赖**：仍有 198 个文件 `using CUTarkovMedicalMod.Framework`
（`MedicalGrantRequest` 182 文件、`KrokMpHelper` 24 文件、`ConsoleSpawnPatch` 9 文件、
`ItemI18nRegistry` 1 文件、`HoverDescriptionHelper` 1 文件），以及 `Plugin.cs` 的
`I18n.RegisterExternalLangDir` / `I18n.Count`。`Core/` 17 个文件已零依赖。
在「MedicalMod 保持不动」约束下彻底解耦需另建配置回调链（见 `docs/P1_LINK_STATUS.md`），
属 P2 工程。

---

## [未发布] - 2026-11-27

### 瞄准 / 精度重平衡（玩家反馈：开镜时间过长、武器精度过低）

- **基础开镜时间整体下调**（`AimSystem.AimTimeMap`）：
  - AKM / M4A1 1.6s → **0.55s**；SKS 1.6s → 0.55s；VSS 1.2s → 0.60s
  - RPD 2.5s → 0.85s；AXMC 2.0s → 0.90s；DVL-10 1.3s → 0.75s
  - 手枪 0.5/0.8s → 0.35/0.45s；冲锋枪 1.1/1.0s → 0.45/0.40s；霰弹枪 1.6~2.0s → 0.60~0.65s
- **配件开镜影响压缩**：正向 ×0.35、负向 ×0.50（如 NT-4 +1.0s → +0.35s、CQR47 -1.2s → -0.60s、Razor HD +0.5s → +0.17s）。
- **开镜时间夹紧 0.30~1.00s**：任何配装都不会再出现 3~4 秒开镜；`GetAimTime` 同时修复了 Tapco 动态值重复维护的问题。
- **标准弹匣不再影响开镜时间**：`akm_mag` / `m4a1_mag` 由 +0.2s → 0s；弹鼓/加长弹匣保留惩罚（X-47 +0.15s、MAG5-60 +0.18s、Big Stick +0.05s、G50 +0.25s）。
- **开镜精度收益**：`AimedSpreadMult` 由固定 ×1.0 改为按枪械类型 ×0.50~×0.70；开镜满进度真正收紧散布，不再是"只取消腰射惩罚"。
- **散布收敛改为 ease-out**：`1-(1-p)²`，前 50% 开镜时间获得约 75% 精度提升，减少"读条大半程还在飘"。
- **腰射散布收窄**：AKM 0.50→0.24、M4A1 0.45→0.22、SKS 0.42→0.23、RPD 0.66→0.30、AXMC 0.75→0.42、DVL-10 0.65→0.38、P90 0.36→0.17、UMP45 0.40→0.17、手枪/霰弹 0.20~0.40→0.19~0.30、AA-12 0.40→0.30。
- **消音器/制退器不再降低精准度**：NT-4、SAKER、DTK-4M、DTKP、Hexagon AKM、Hexagon SKS 的 `SpreadMult` 由 1.01~1.05 改为 1.00；中英文描述同步移除"精准度 -X%"。
- **准星显示当前实际散布**：`AimCrosshair` 改用 `AimSystem.GetCurrentSpread`（含配件散布乘算），不再只显示裸枪散布；悬停面板新增"开镜精度"，原"精度"改为"基础精度"。
- **切枪不再保留开镜进度**：手槽物品变化时清除旧枪的 `AimProgressMap` 条目（切枪/收枪/丢枪/捡回都会重置），修复"按住右键切枪再切回来直接满精度"的问题。
- **文档同步**：`GUN_AIM_AND_MAG_AIM.md`、`README.md`、中英文 `Lang/*.json` 的配件开镜数值全部按新表更新。

### 构建

- `CUTarkovWeaponMod.csproj` 补充排除 `_tmp_qol_decomp/**` 与 `_compat_reference/**`，避免本地反编译参考源码被 SDK 默认 glob 收进编译。

## [2.0.0.2] - 2026-10-02

> 本版为 **CUCoreLib 1.0.4 / 1.0.5 适配版**：修复了物品图标被替换成 MissingItem 占位图、
> 模板缓存被 CUCoreLib 清空导致生成物出错、以及贴图打包遗漏等一批问题。建议所有用户更新。

### 联机健壮性 / 性能 / 维护性（2026-10-04 补充 · 仅做单机可验证且不改变现有联机语义的改动）

> 说明：本轮无法做多人实测，因此**只做**了"单机行为不变、联机路径更稳"的改动；
> 需要实测才能确认的联机重构（弹匣装卸时序、服务器输入校验、钥匙卡/箱子的服务器权威化）**未改动**，见文末待办。

**联机安全修复**
- **退弹被 KrokMP 重放 → 子弹 1 发变 3 发**（`CaliberPatch.AmmoUnloadRoundPatch`）：
  增加"该弹匣必须确实在本地玩家身上"的守卫（`KrokMpHelper.ShouldApplyUseEffect`，单机恒为 true → 单机行为完全不变），
  远程重放的 useAction 直接吞掉；主机侧权威处理仍走 `ur` 消息。
- **装弹匣后地上多出一个同样弹匣**（`GunMagPatch` 装弹分支）：销毁弹匣前调用
  `WeaponMpSync.SuppressLocalInventoryDrop()` 清掉 KrokMP 本地槽位快照（该函数内部自带 MP 判断，单机/主机是空操作）。
- **专用服务器不广播全量枪械状态**：`WeaponMpSync.Tick()` 的守卫由 `IsHost` 改为 `IsHost || IsServer`
  （KrokMP 的 DedicatedServer 是 `is_server=true / is_host=false`）。
- **反射解析只尝试一次、失败即永久禁用**：`ResolveReflection` / `ResolveRawMessaging` 改为只在
  **全部解析成功**时置位标志；原始消息通道在会话内限频重试（每 5 秒、最多 5 次，避免无 KrokMP 时刷日志）。
  同时把 `_rawRegistered` 提前置位——KrokMP 的接收器注册表用 `Dictionary.Add`，重复注册同一 msgid 会抛异常并
  **打断 KrokMP 自己那轮注册**，宁可失败后不重试也不能重复注册。
- **大箱/可选箱开锁上报在服务器上找不到箱子**：`bb` 消息新增建筑 ID（旧客户端不带该字段时自动回退逐个尝试
  三种箱子 ID），`DestroyBoxAt` 依次尝试 小箱/大箱/可选箱；去重键由"位置(0.1 精度)"改为"箱子ID+位置"并加容量上限。

**性能 / 体感**
- **15 把枪的开/闭栓音效不再每次生成都重新解码**：原先每次 `ConfigureSpawnedItem` 都同步阻塞式加载两个 WAV
  且 AudioClip 永不回收（世界生成、读档、每轮模板注入都会触发）。现改为静态缓存（`_cachedRackOpenSound/_cachedRackCloseSound ??=`），
  与既有的 `_cachedFireSound` 一致。
- **读档时同一把枪只重建一次贴图**：`UpdateSuppressorVisual/UpdateHandguardVisual/UpdateMagVisual` 三个入口
  实现完全相同，原先连调三次（3 次全量贴图合成），现只调一次。
- **修复 HHS-1 倍率标签必然 NRE**：新建 Label 的分支漏了把 `labelGo.transform` 赋回局部变量，
  下一行 `GetComponent` 必定抛异常并被吞掉 → 该帧倍率文字为空，且同一 `try` 块内后续的
  检查弹匣按钮 / 弹药量 / 拦截提示全部被跳过。
- **移除悬停面板每帧两条调试日志**（按住 Shift 时每帧刷屏 + 主线程写盘）。

**数值/面板一致性**
- 8 件配件实战生效但汇总面板未登记（Glock ViperCut/PS-9/G3Port/LW9/Osprey9/SRD9、P90 Attenuator、M4 加长枪管）
  → 已补进 `ApplyAttachmentStatEffects`，数值与实战分支逐项一致。
- `akm_mag` / `m4a1_mag` 的"瞄准时间 +0.2s"（描述已声明）补进 `AimSystem.MagazineAimTimeDelta`。
- 补 4 条英文缺失键（`handguard_b10mb19` / `handguard_wasr` 的 name/desc），中英键数恢复一致（585/585）。
- `GunToMagMap` 两份完全相同的表合并为一份（新增弹匣时曾漏改其中一份，正是格洛克加长弹匣口径缺失的成因）。
- 删除 `RedAreaBunker` 中从未被引用的 4 个静态掉落池（实战用的是 `EquipmentCrateDrop` 里的内联表）；
  删除仓库里 0 字节的 `Framework/GlockAttachmentsItemSystem.cs`。

### 数值/掉落/公式修复（2026-10-04 补充 · 依据全面代码审查）

- **卡壳率公式段内方向写反（Critical）**：`JamChancePatch` 五段 `Body.Remap` 的端点写反，
  导致"段内越新越卡"并在 0.8/0.6/0.5/0.2 四个边界产生 4~20 倍断层（79% 耐久 1.93%、61% 耐久 0.58%）。
  现已对调端点，曲线回到设计值：**100%→0%、80%→0.5%、60%→2%、50%→10%、20%→30%、0%→60%**（单调、无断层）。
- **10 件格洛克配件/弹匣名称显示为原始 key（Critical）**：代码请求 `glock_vipercut.name` 等 20 个键，
  但中英语言文件里的键是无前缀的 `vipercut.name` 等 → 背包/列表显示 `glock_xxx.name`。已改为无前缀键。
- **消音器 HexagonAKM 的面板数值未在实战生效**：`后坐力 -1.5%` 与 `每发耐久损耗 +10%`
  此前只在属性汇总面板里乘，实战 `GunScript.Update` 分支没有应用。现已在实战路径补上（含状态保存/恢复）。
- **6 件枪口装置的"精准度 -X%"未实装**：NT-4、SAKER、DTK-4M、DTKP、Hexagon SKS、Hexagon AKM
  的 `SpreadMult` 之前被置为 `1f`（描述/面板却写着减益），现已按描述填回
  `1.01 / 1.022 / 1.02 / 1.045 / 1.05 / 1.05`。
- **世界生成的枪械"有弹匣但无名"**：只设了 `hasMag`，未写 `GunAttachmentHolder.currentMagId`
  → HHS-1 查弹匣恒显示"空"、弹匣瞄准时间惩罚不生效。现按 `GunToMagMap` 写入默认弹匣 ID。
- **格洛克加长弹匣未登记口径**：`bigstick_mag` / `g50_mag` 缺失于 `CaliberPatch.MagToAmmoMap`
  → 可把 .45 ACP / .50 AE 压进 9x19 弹匣；退弹走原版被封禁的 `9mmround` 而拿不到子弹。已补两条 9x19 映射。
- **空投舱 / 空投胶囊掉率与设计差约 10 倍**：按注释恢复为
  空投舱 20%枪/25%弹挂/20%头盔/6%背包/8%夜视；空投胶囊 29%枪/32%弹挂/17%头盔(1~2个)/16%背包/10%夜视
  （此前夜视 0%、头盔上下限写死 1 个）。
- **尸体掉落分布与设计不符**：注释为 53% 无物品 / 37% 1 件 / 10% 2 件，实测为 73.1%/12.9%/14.0%
  （两次独立 roll、单次 14.5%）。现改为先定件数再按原类型权重抽类型，且同一尸体不重复类型。
- **瞄具电量死代码清理**：MRS / EOTech 553 / HHS-1 均**不消耗电量**（用户指定），
  但代码里保留了只写不读的 `mrsCharge/eotechCharge/hhs1Charge` 字段、两个电量控制器与自相矛盾的注释。
  现已删除字段、`MrsController` / `Eotech553Controller`、`DrainPerSecond` 常量及相关存档读写（HHS-1 倍率控制器保留）。
- **文案与代码对齐（以代码为准）**：AA12 弹丸伤害 44→**41**；Glock17 50→**32**（并补上缺失的中文伤害行）；
  P90 45→**50**；RPD 87/67→**100/70**；TEP-300 续航 15→**20 分钟**。

### 数值与配件规则调整（2026-10-04 补充）

- **霰弹枪（MP133 / MP153 / AA12）暂时不支持安装任何配件**：`SuppressorSystem.AttachToGun` 直接拦截，
  改枪面板对应配件显示为"霰弹枪暂不支持安装配件"（中英双语 `wm.gunsmith.reason.shotgun_no_attachments`）。
  注：弹匣的**装填**（把弹匣装进枪里）走的是另一条路径，不受此限制影响。
- **单倍瞄准镜瞄准时间调整**（`AimSystem.AttachmentAimTimeDelta`，负值=更快）：
  MRS `mrs` 由 +0.1s 改为 **-0.1s**；EOTech 553 `eotech553` 由 +0.2s 改为 **-0.2s**；
  DeltaPoint `dp`、ACRO P-1 `acrop1` 新增 **-0.15s**（此前无瞄准时间影响）。中英文描述同步更新。
- **所有配件重量统一为 0.1**：76 个配件类物品（瞄准镜/枪口/护木/后托/握把/前握把/战术设备/防尘盖/枪管/套筒/基座）
  的 `Weight` 常量由 0.35 改为 0.1；弹匣、食物、装备、头盔、工具等非配件物品重量不变。
- **修复悬浮面板不显示 6 款瞄准镜的精度加成**：`SuppressorSystem.GetEffectiveStats` 此前只登记了
  `mrs / eotech553 / hhs1 / specterdr`，导致 DeltaPoint、ACRO P-1、Monstr 2x32、TA01NSN、Razor HD、PM II
  在实战中生效（`verticalSpread` 补丁）但 Shift 悬浮面板的"精准度"不显示；现已补齐。

### 图标/MissingItem 占位图修复

- **弹匣/子弹的背包与世界贴图错误、枪械背包预览错乱（功能正常）**
  - 现象：弹匣与子弹在背包和世界里都显示错误贴图，但装填/射击功能完全正常；AKM 的背包预览贴图错乱（世界贴图正常、可正常使用）。
  - 原因：我们注册物品时对"枪械/弹匣/弹药/近战"**故意不传 Icon**（想回退到 `sr.sprite`），
    但 CUCoreLib 1.0.4+ 的 `ItemRegistry.GetIcon()` → `NormalizeIcon()` 会把 **null/无效图标替换成 `Data.MissingItem.png` 占位图**，
    随后 `ItemRegistryPatches.ApplyCustomItemVisuals()` 把这张占位图**直接写进物品的 SpriteRenderer**，
    背包 UI（`GetInventorySprite`）也优先返回它 → 物品在背包与世界里都变成占位图。
    枪械因为我们的合成器（`GunVisualComposer`）稍后会重写 `sr.sprite`/`GunScript` 贴图，所以只有背包预览保留占位图（表现为"预览错乱、世界正常"）。
    日志佐证：`[Warning: CUCoreLib] No item icon was found for '<全部 218 个物品>'`。
  - 修复：**所有物品都注册有效图标**（不再传 null）——默认使用各 ItemSystem 解析出的本物品贴图，
    解析失败时回退到基础预制体自身的 SpriteRenderer 贴图；护甲/胸挂等仍按原逻辑覆盖专属图标与 WornSprite。
  - 顺带修复：合成贴图更新时**同步模板贴图**（`CustomInstantiate._templateCache[id]`）。
    原先合成器会销毁旧合成贴图，而模板仍指向它，导致之后新生成的同类枪械会继承一张已销毁的贴图
    （`GunScript.Update` 每帧用它覆盖 `sr.sprite` → 世界渲染乱码）。
  - 顺带修复：合成后调用 `CUCoreUtils.SetItemSprite()` 设置实例级图标覆盖，
    让**背包预览跟随配件**（原先依赖"CUCoreLib 回退模板贴图"已不再成立）。
  - 二次修正（同日）：背包图标必须与世界贴图保持**同一弹匣状态**。上一版统一用"有弹匣"合成图做图标，
    导致**所有枪在背包里都显示成装了默认弹匣的样子**。现在按 `GunScript.hasMag` 选择有弹匣/无弹匣贴图
    （`SyncTemplateAndInventoryIcon` / 新增 `ApplyStateInventoryIcon`），并在
    ①物品生成与配置（`WeaponItemRegistration.ConfigureWeaponItem`）、
    ②装/卸弹匣与配件变化（`SuppressorSystem.RebuildVisual`，含 MP133/MP153/RPD/USP/VSS/AA12 等
    没有配件合成器的枪械）、③读档恢复（`UpdateMagVisual`）三条路径上同步刷新。

### CUCoreLib 1.0.4 / 1.0.5 适配

- **严重：CUCoreLib 1.0.4+ 新增 `ClearTemplateCache`，会把我们预注入的武器模板清掉**
  - 现象（玩家用 F7 刷物品终端生成的物品）：枪械贴图错误、拿在手里无法开火/无法操作弹匣；弹药盒贴图错误且取不出子弹；配件贴图正常但耐久显示为负数几万。
  - 玩家日志中的决定性证据：同一次游戏会话里两次注册，第一次
    `Registered 218 items, injected 218 templates. Cache now has 218 entries. Sample 'akm' in cache: True.`，
    第二次 `... Cache now has 0 entries. Sample 'akm' in cache: False.` —— 注入的模板被清空了。
  - 原因：CUCoreLib 1.0.5 的 `ItemRegistry.Register` 在**重复注册同一 ID** 时调用
    `CustomInstantiate.ClearTemplateCache(id)`（1.0.3 及其之前没有这个调用）。
    而游戏每次 `Item.SetupItems` 都会触发我们的重注册，且我们的顺序是"先注入模板 → 再 `ItemRegistry.Register`"，
    于是从第二次注册起，刚注入的模板被立刻清掉。之后 `GetOrCreateTemplate(id)` 找不到模板，
    就回退到 CUCoreLib 自己的 `ChooseTemplateId`（只认 waterbottle/bandage/smallpack/flashlight），
    因此通过 CUCoreLib 路径（控制台生成 / F7 刷物品终端 / 读档 / KrokMP 同步）产出的物品会建立在错误的基础预制体上：
    枪械没有 `GunScript` 配置（不能开火、弹匣无响应）、弹药盒没有 `AmmoScript` 配置（取不出子弹）、
    配件图标由 CUCoreLib 运行时补上（所以外观正常）但耐久等属性来自错误模板（显示为异常负数）。
  - 修复：模板注入改为**在 `ItemRegistry.Register` 之后**执行（提取为 `TryInjectTemplate()`，循环内的步骤 5），
    这样 `ClearTemplateCache` 先发生、注入后保留；同时保留"注入前销毁同 ID 旧模板"以避免每轮泄漏 218 个模板对象。
  - 另加防御性日志：注册结束后若抽查 `akm` 不在模板缓存中，直接输出 `CRITICAL` 错误日志，避免此类回归再次静默发生。
- **注册流程异常隔离**：CUCoreLib 1.0.4+ 新增 `ContentReloadSession.AssertNotActive`，在"严格内容热重载"会话期间
  `ModOptionsRegistry.Register` / `SaveRegistry.RegisterItemProvider` / `MultiplayerApi.Register*` /
  `StructureRegistry.RegisterFromJson` 等会抛 `InvalidOperationException`；`Plugin.Awake` 的
  `WeaponItemRegistration.Register()` 与 `Item.SetupItems` Postfix 里的 `OnItemsSetup()` 均已加 try/catch 隔离，
  避免异常导致 Harmony 补丁整体不挂载。
- **护甲插板 / 弹药盒图标在 CUCoreLib 路径下丢失（贴图错误）**
  - 现象：CUCoreLib 报告 `[WeaponCUCoreLib] Icon is null for 'cheapplate' / 'advancedplate' / 'box_*'，will keep base prefab sprite`。
  - 原因：`ResolveIcon()` 只反射**无参** `TryLoadIcon()`，而 `ArmorPlateItemSystem.TryLoadIcon(string)` /
    `AmmoBoxItemSystem.TryLoadIcon(string)` 都是带参版本 → 取到带参重载后以 null 参数调用抛异常 → 图标为 null。
    （贴图其实一直存在：`Framework/Assets/equipment/cheapplate.png`、`guns/ammobox/boxof*.png`。）
  - 修复：插板走各自的公开 helper（`TryLoadCheapIconPublic` / `TryLoadAdvancedIconPublic`），
    弹药盒新增 `AmmoBoxItemSystem.TryLoadIconPublic(boxId)` 并在注册分支中使用；
    `ResolveIcon` 改为只匹配无参重载（`Type.EmptyTypes`），防止再次静默丢图标。

### 打包修复（2.0.0.1 补丁包起生效）

- **发布包缺少耳机贴图，导致 TEP-300 / ProFlex DX5 贴图错误**
  - 现象：两个耳塞的物品图标丢失，CUCoreLib 回退到基础预制体贴图，看起来像"配件贴图错误"。玩家日志可见：
    `[TEP300] Icon not found: ...\plugins\CUTarkovWeaponMod_v2.0.0.1\Framework\Assets\headset\TEP300.png` → `[TEP300] CUCoreLib: Icon=False`。
  - 原因：`CUTarkovWeaponMod.csproj` 的资源拷贝是**逐目录白名单**，漏了 `Framework/Assets/headset/`，因此构建部署目录与发布 zip 都没有这两个贴图（2.0.0.0 / 2.0.0.1 都受影响，所有用户都会缺）。
  - 修复：资源改为**按目录递归打包与部署**（`Framework\Assets\**\*.png|*.webp|*.wav`，仅排除 `*_preview.png` 预览图与已废弃的 `guns\工具钳\`），以后新增任何资源子目录都会自动包含；同时清理部署目录里历史遗留的预览图与构建残留 `jpg`。
  - 已重新构建并重打补丁包：新增 `Framework/Assets/headset/TEP300.png`、`headset/ProFlex.png`、`weaponmods/taclight.png`，包内 DLL 与构建产物哈希一致。

### 地堡物件贴地偏移公式修正

- **`rechargingstation`（武器区地堡充电站）自动贴地偏移失效，一直退回兜底值**
  - 现象：日志持续出现 `[WeaponCacheBunker] GetFloorOffsetY('rechargingstation') suspicious offset 63.5; using fallback 1.5.`。
  - 原因：公式把 `Sprite.pivot.y`（单位是**像素**）直接乘精灵的**世界单位高度**，量纲不一致；
    小贴图凑巧落在安全钳范围内（如 16px 贴图算出 7.5），充电站这类大贴图直接算出 63.5，被钳子拦下退回兜底 1.5。
  - 影响：该偏移只决定物件**摆放高度**（精灵底边是否落在地板格线上）。偏小 → 贴图插进地板、交互判定点下移；
    偏大 → 物件悬空、碰撞体挡在半空。因为一直退回兜底 1.5，实际游戏中未见明显异常。
  - 修复：先归一化 pivot（`pivot.y / rect.height`）再乘世界高度，与门/箱子使用的硬编码值出自同一套算法；
    并新增 Info 日志输出实测偏移与精灵尺寸/pivot/scale，方便继续核对。

## [2.0.0.1] - 2026-09-29

### 修复

- **M4A1 加长枪管未装护木时的开火拦截不彻底**
  - 现象：装上加长枪管但不装护木时，扣扳机仍会退出一发**实弹**（带初速飞出、可造成撞击伤害），看起来像"打出了弹道并造成伤害"，而弹匣弹药数不变。
  - 原因：原先只在 `GunScript.Fire` 的 Prefix 里 `return false`，膛内那发实弹会一直留在膛内；玩家拉栓退弹时，`GunPatch` 会把膛内实弹作为**实弹**弹出（`[CaliberPatch] Ejected custom round`），造成"枪还是打出去了"的观感。
  - 修复：新增 `M4LongBarrelTriggerBlockPatch`（`GunScript.Update` Prefix），在扳机层直接吞掉 `triggerPressed`，开火路径（扳机声/火光/弹道/后坐/耐久）完全不会触发；`Fire` Prefix 保留为兜底拦截，并把日志节流到每秒 1 条。
  - 修复：自伤/自杀（`Fire(suicide: true)`）不再被该拦截挡住，`SelfHarmer` 的枪械自杀流程恢复正常。
  - 新增 UI 提示：拦截时在枪械 UI 上方显示「加长枪管需先安装护木才能开火」（`wm.hud.need_handguard`，中英双语）。
  - 加长枪管物品描述补充"必须安装护木后才能开火"的说明（中英双语）。
- **EXFIL 头盔无法安装夜视仪**
  - 原因：`NightVisionController.IsCompatibleHelmetId`（手动 Harmony Patch 的 `Body.WearWearable` Prefix）的白名单缺少 `exfil`，而 PVS-14 / GPNVG-18 / PVS-31A 各自的 Prefix 已放行 EXFIL，两者取交集后穿戴被拦下。
  - 修复：头盔兼容白名单集中为 `StandardNvgHelmetIds`（6B47 / Calman / FAST MT / TK Fast MT / EXFIL）与 `HighEndNvgHelmetIds`（GPNVG-18 / PVS-31A，不含 6B47），EXFIL 现已可佩戴全部三款夜视仪；同时也修复了摘下 EXFIL 头盔时夜视仪会被误判为不兼容而掉落的问题。
- **夜视仪物品描述与代码不一致**
  - PVS-14 描述写「中型电池约能使用 6 分钟」，但代码 `StandardDrainRate = 1/600` 实为 **10 分钟**（6 分钟是 GPNVG-18 的数值），已修正为中/英双语 10 分钟。
  - GPNVG-18 描述缺少续航说明，已补「中型电池约能使用 6 分钟」；三款夜视仪描述现在都写明兼容头盔（含 EXFIL / TK Fast MT）与续航。
  - EXFIL 头盔描述新增「【夜视仪兼容】可佩戴 PVS-14 / GPNVG-18 / PVS-31A」。
  - README / ITEMS 文档同步补充三款夜视仪的兼容头盔与续航数值。
- **钥匙卡刷新规则调整（用户指定）**
  - 三种钥匙卡（武器室 `weaponroom_keycard` / Blue Area `bluearea_keycard` / Red Area `redarea_keycard`）**只在尸体旁刷新，每种独立 1% 判定**；物资箱不再刷新钥匙卡（原为 Blue Area 4.5% + 武器室 7%），尸体原本的 2.8% 武器室房卡判定改为三种各 1%（新增 `TrySpawnRedAreaKeycard`，Red Area 钥匙卡此前没有世界刷新来源）。
  - **每局开局发放**：新增 `KeycardStartGrantPatch`，在 `WorldGeneration.FinishWorldGeneration` 时给本地玩家直接发放三张钥匙卡（武器室 / Blue Area / Red Area 各一张）。判定与原版起始补给一致：仅本局第一层（`totalTraveled == 0` 且非教程/覆盖场景、非调试起始深度）、仅新开一局（`SaveSystem.loadedRun == false`，`LoadRun` 读取存档不补发）、每局只发一次（`WorldGeneration.Start` 重置标记）；多人模式下每位客户端给自己发放，因此每位玩家都会拿到。
  - 物品生成走 `Utils.Create`（CUCoreLib 已打补丁支持自定义物品）+ `Body.AutoPickUpItem`（背包满则落在脚边），与医疗模组本地玩家物品创建的写法一致。
- **武器物资箱掉落调整（按文档对齐代码）**
  - **大型武器箱**：随机枪械由「30% 概率掉 1 把」改为**必掉 1 把**（`WeaponGunIds` 池 15 把等权重），配件仍为 2~4 个。
  - **同一箱子内去重**：新增 `WeaponCacheBunker.PickUnique(pool, used)`，小箱的 1~2 个配件、大箱的 2~4 个配件 + 1 把枪在**同一次开箱内不会重复掉落同一件**（跨箱子仍可重复）。
  - 配件耐久维持**满耐久 100%**（`SetCondition(1f)`，按你的要求不改代码，改为修正 ITEMS.md 中「50%~100% 随机」的旧描述）。
  - 移除 ITEMS.md 中已不存在的「测试附件生成器（TestAttachmentSpawner）」描述（该测试功能已删除，不再实现）。
  - 结果：单地堡期望从 6.75 个配件 + 0.3 把枪变为 **6.75 个配件 + 1 把枪**；一整局（7 个地堡）期望约 **47 个配件 + 7 把枪**。

## [2.0.0.0] - 2026-09-03

> 自 1.2.1 后的下一个正式版本即 2.0，以下为相对 1.2.1 的全部更新。

### 新增

- **配件系统全面扩展**
  - Leatherman 多功能工具钳（`leatherman`）：重量 0.5u，价值 20，可合成
  - Magpul MOE AKM 护木（`moeakm`）：后坐力 -1%、每发耐久损耗 -3%，需工具钳，是握把/战术灯/激光安装前提
  - TDI AKM-L 护木（`akml`）：瞄准速度 -0.35s、每发耐久损耗 -3%，需工具钳
  - Spike Tactical Dynacomp（`dynacomp`）：后坐力 -8%、瞄准速度 +0.05s
  - Zenit DTK-1（`dtk1`）：后坐力 -12%、瞄准速度 +0.1s、无枪口火光
  - AKM/M4/SKS/Glock/P90/UMP 多系列护木、枪口、瞄具、战术设备、握把、枪托、基座、套筒等配件与局部叠加视觉
- **配件工具钳与前提机制**
  - `ToolSystem` 提供工具钳检测、配件依赖前置管理
  - 改枪面板无工具/缺前提时按钮禁用并显示提示
  - 拖拽安装同样校验工具钳
- **配件视觉局部叠加**
  - 透明背景配件局部贴图，任意数量配件可同时显示
- **武器配件地堡**
  - Weapon Area：35x12 实验室地堡，刷卡进入，室内小/大武器箱，大箱 30% 掉枪、掉 2~4 配件
  - Blue Area：医疗地堡，SMU06 医疗包、食物箱、自动医疗系统
  - Red Area：高级装备地堡，大型武器箱、装备物资箱、子弹箱
  - 双层防弹加强钢墙体，防爆/防切割补丁，第五地层不刷新
- **独立 `vanillablock` 控制台命令**
  - `list / on / off / [物品] true|false`
  - 支持 Tab 自动补全与单物品覆盖
- **多人同步重做**
  - 配件安装/卸下双向同步，客户端与主机互相可见
  - 自定义弹匣 `currentMagId` 同步，主机装弹匣后客户端不再显示默认贴图/空弹匣
  - 战术手电/激光开关与档位同步，他人可看到灯光/激光
  - 主机每 3 秒广播全量枪械状态，重连/后加入玩家可恢复改装、弹匣、电量
  - 存档扩展：原版/QoL 存档保存配件、弹匣、弹药数、电量、无电池标记
- **瞄准速度面板精确显示**
  - 改枪面板/悬停显示瞄准时间精确到 0.01s

### 变更

- **瞄准速度平衡调整**
  - AKM 30 发弹匣瞄准 +0.2s（变慢）
  - X-47 50 发弹鼓 +0.5s（变慢）
  - TBL +0.1s、Klesch-2U +0.25s、Baldr Pro +0.18s、LAS/TAC 2 +0.15s
  - Razor HD +0.5s、PM II +0.7s（由加快改为变慢）
- **弹匣价值差异化**
  - 按容量计价，不再统一为 2
- **配件视觉**
  - 改为局部叠加方案，多配件可同时显示
- **数值与文案修正**
  - 枪械重量、伤害、噪音等按 2.0 当前版本校准
  - AKM 战术灯贴图不再误套手枪偏移
  - UMP45 文案修正为“可装 UMP OEM 消音器”

### 修复

- 多人：
  - 客户端卸配件不再掉到主机脚边
  - 普通配件卸下后不再变成 1% 耐久
  - 主机装弹匣后客户端显示正确弹匣贴图/弹匣检查
  - 他人手上的激光不再反向
  - 重连/后加入玩家枪械不再丢失配件
- 配件视觉、弹匣贴图、战术灯位置
- 存档恢复后控制器与枪械视觉重新挂载
- 合成、世界生成、语言切换、背包/护甲/头盔耐久等多项问题

## [1.2.1.0] - 2026-08-08

### 新增

- **Ops-Core FAST 护目罩**（`fastvisor`）：保护眼部免受弹片、化学液体等伤害，5% 减伤，30% 免疫眼部失明，重量 0.2u，价值 20，智力要求 8，耐久损耗 0.65，仅可安装在 FAST MT / TK Fast MT 头盔上
- **Ops-Core FAST 多重打击防弹面罩**（`fastvisor2`）：特殊高强度防弹面罩，6% 减伤，40% 免疫眼部失明，25% 免疫下颚缺失，重量 0.35u，价值 32，智力要求 8，耐久损耗 0.4，仅可安装在 FAST MT / TK Fast MT 头盔上
- **Rys-T 头部保护机制**（`RysTHeadProtectionPatch`）：45% 免疫下颚脱位，50% 免疫下颚缺失/毁容，75% 免疫眼部失明
- **FAST 面罩/护目罩保护机制**（`FastVisorHeadProtectionPatch` / `FastVisor2HeadProtectionPatch`）
- **头部受伤免疫辅助**（`HeadInjuryProtectionHelper`）：同一伤害事件内多次 RemoveEye 调用合并为一次免疫判定，使失明免疫百分比与介绍一致
- **药物副作用失明不受免疫**（`NeuralBoosterImmunitySuppression`）：NeuralBooster 第二次使用导致的双目失明不享受头盔/面罩免疫
- **EXFIL 头盔加入夜视仪兼容列表**：PVS-14 / GPNVG-18 / PVS-31A 现可在 EXFIL 头盔上佩戴

### 变更

- **卡壳概率公式重做**（`JamChancePatch`）：替换原版两段式公式为多段式线性映射——100%~80%：0%~0.5%；80%~60%：0.5%~2%；60%~50%：2%~10%；50%~20%：10%~30%；20%~0%：30%~60%。潮湿不再影响卡壳率
- **枪械伤害调整**：RPD 生物伤 87→100、方块伤 67→70；AA-12 单弹丸 44→41；P90 生物伤 45→50；格洛克17 生物伤 50→32
- **弹药配方调整**：.338 UCW 增加 2 钛棒 + 1 热源要求；5.7x28 SB193 废料管 2→4；7.62x51 BPZ 增加 2 废料板 + 1 废料管
- **武器维修套件重量**：8.5u → 4.5u
- **FAST 面罩/护目罩加入夜视仪刷新池**：PVS-14（70）/ FAST护目罩（40）/ GPNVG-18（30）/ FAST面罩（30）
- **摘盔掉落面罩**：摘下 FAST MT 系列头盔时，眼睛槽位的护目罩/防弹面罩自动掉落到地上
- **免疫数值整体下调 5%**：所有头盔/面罩的失明、下颚缺失、下颚脱位免疫各减 5%

### 修复

- **煮熟的方便面合成后立即销毁**：`Item.Start` 拦截中世界容器子物体生成的隐藏物品销毁，合成产物（父级为玩家身体）与控制台生成正常保留
- **食物箱刷煮方便面**：三层防护——战利池初始化过滤 + `RandomFromPool`/`AllItemsFromPool` 访问过滤 + `Item.Start` 世界容器销毁
- **失明免疫体感低于数值**：多路径（断肢、药物等）同一事件连续调用两次 `RemoveEye` 导致免疫被稀释，现合并为一次判定

### 文案

- **Rys-T / FAST 面罩介绍**：新增彩色免疫数值说明
- **方便面介绍**：新增"可用热水做成煮方便面"说明
- 移除面罩介绍中的减伤数值行

## [1.2.0.7] - 2026-08-03

### 新增

- **AA-12 自动霰弹枪**（`aa12`）：MPS Auto Assault-12 Gen 1，12g 口径，全自动，20 发弹鼓供弹，一次射出 8 发弹丸，散布 0.22，生物伤 44×8，方块伤 30，噪音 3.3，后坐力 6，重量 2.5u，价值 48
- **AA-12 弹鼓**（`aa12_mag`）：20 发容量，基于 `riflemagazine` 预制体，价值 25，重量 1.2u，可合成（5 废料板 + 1 废料管 + 3 弹匣基座 + 20ml 生化流体 + 切割 + 锤打）

### 变更

- **枪械价值调整**：批量更新 15 把枪械和 2 把近战武器价值（AXMC=59, VSS=50, RPD=55, AA12=48, DVL=46, AKM=45, M4A1=44, P90=42, UMP45=35, M2=33, MP153=37, MP133=27, 沙鹰=21, SKS=20, 格洛克=13, USP=14, 冰镐=40）
- **背包/弹挂衰减类型调整**：21 件背包和弹挂的 DecayType 改为 `NoDecayWhenNotWorn | NoDecayWhenStill`（仅穿戴且移动时衰减），与原版背包行为一致
- **RPD 弹鼓配方更新**：材料改为与 AA-12 弹鼓一致（5 废料板 + 1 废料管 + 3 弹匣基座 + 20ml 生化流体 + 切割 + 锤打）

### 修复

- **食物箱生成煮熟方便面**：`VanillaBlockPatch` 的 `Item.Start` 补丁现在始终销毁 `HiddenFromLootPoolIds` 中的隐藏物品，通过 `IsCraftingHiddenItem` 标志位区分合成路径，防止食物箱从 `Item.GlobalItems` 中错误生成隐藏的合成中间物品
- **AA-12 弹匣装填/卸下问题**：基础预制体从 `shotgun` 改为 `rifle`，原生继承 `feedType=Mag` 和 `firingMode=Auto`，解决无 UI、无法装填/卸下弹匣、弹匣按钮状态不更新等问题
- **AA-12 枪口/枪管位置调整**：barrel 和 muzzleParticle 同时偏移以保持弹道起点和火光效果一致

## [1.2.0.5] - 2026-07-31

### 新增

- **夜视仪键位设置**（`NvgKeybindPatch`）：NVG 开关键位不再硬编码为 N，改为从游戏 Settings → Input 读取，支持自定义改键。通过 Locale 注册 + UI 刷新确保设置界面显示 "Night Vision Toggle" 键位栏

### 变更

- **弹匣价值差异化**：不再统一按 2 计价，改为按容量差异化：7发=11、10发=17~20、12发=30、17发=25、25发=35、30发=25~30、50发=40、100发=50
- **弹匣默认空弹**：配置时 `rounds=0`，世界生成时才随机装弹（0~满弹），合成产出保持 0 发
- **子弹价值调整**：.338 UCW / .50 AE 铜弹基础价值从 1 改为 2
- **AKM 图标 pivot 微调**：0.30→0.35，手持位置更准确
- **MP133/MP153 贴图更新**

### 修复

- **语言切换修复**：`ItemI18nRegistry` 改用 `CaptureItemInfo` 替代 `Register`，确保自定义物品名称和描述在语言切换时正确刷新
- **Slickers 空白行清理**

## [1.2.0] - 2026-07-30

### 新增

- **食物系统**（11 种自定义食物）
  - 军用饼干（`crackers`）：不腐坏，一次吃完，+3 饱食/-1 水分/+0.5 心情
  - 黑麦面包块（`croutons`）：不腐坏，一次吃完，+6 饱食/-3 水分/+1 心情
  - 士力架能量棒（`slickers`）：4小时腐坏，2次吃，+7 饱食/-3 水分/+2 心情/+22 患病
  - 塔克肉干（`tarker`）：不腐坏，3次吃，+6 饱食/-2 水分/+1.3 心情
  - Alyonka 巧克力棒（`alyonka`）：2.5小时腐坏，5次吃，+5 饱食/-3 水分/+1.8 心情/+19 患病
  - 一包糖（`sugar`）：10小时腐坏，8次吃，+6 饱食/-4 水分/-0.2 心情/+2 患病
  - Iskra 单兵口粮（`iskra`）：不腐坏，3次吃，+23 饱食/+5 水分/+2 心情
  - MRE 个人即食口粮（`mre`）：不腐坏，3次吃，+20 饱食/+3 水分/+1.5 心情
  - 豌豆罐头（`peas`）：15小时腐坏，3次吃，+6 饱食/+4 水分/+0.2 心情
  - 方便面（`noodles`）：24小时腐坏，2次吃，+10 饱食/-5 水分/+0.2 心情
  - 煮熟的方便面（`cookednoodles`）：2小时腐坏，仅合成获取，2次吃，+13 饱食/+7 水分/+1.5 心情
- **糖水液体**（`sugarwater`）：通过合成获取（一包糖+100ml水），每100ml +3 饱食/+7 水分/+0.6 心情
- **TK Fast MT 头盔仿制品**（`tkfastmt`）：仅合成获取，数值与 bikehelmet 一致，兼容所有夜视仪
- **弹挂甲双向锁定**（`ArmoredRigWearPatch`）：先穿弹挂再穿弹挂甲也被阻止
- **防弹插板物资箱生成**：物资箱 10%（70%普通/30%高级）
- **尸体生成上限提升**：最多 2 种不同类型
- **商人售卖自定义物品**：每类型最多 1 件
- **合成配方翻译注入**：合成界面正确显示自定义物品名称和描述
- **WornSprite 修复**：NVG/耳机/TK Fast MT 卸下后拖拽恢复正常

### 变更

- **cangetwet 清理**：移除所有非枪械物品的 cangetwet
- **近战属性调整**：冰镐 hammering 50、战术剑 cutting 70
- **头盔减伤调整**：所有头盔减伤 +25 个百分点
- **头盔生成权重调整**：SSh-68=8、6B47=6、Caiman=5、Exfil/FAST MT/Ulach=3、Rys-T=2
- **手枪图标统一**：Glock17/USP PPU/Pivot 与 Deagle 一致
- **耳机续航 20 分钟**，无电音量 -13/-14dB
- **耳机降噪**（SoundCutoff ×0.4/×0.3）
- **冰镐攀爬体力消耗翻倍**
- **合成配方分类**：护甲修复->材料栏、弹匣->实用物品、食物->食物栏、ScavPack->实用物品
- **背包 category 改为 custom**
- **食物使用原版战利池生成**

### 修复

- **item.cont 绑定缺失**：30 件容器物品耐久条/衰减异常
- **item.battery 绑定缺失**：5 件电池物品无法卸下电池
- **世界生成链式反应**：IsSpawning 锁 + Item 组件检查
- **VSS 和所有自定义物品被原版战利池生成**
- **原版背包出现在合成列表**
- **玩家出生点生成物品**
- **夜视仪 AmbientLight 换层后失效**：重新查找
- **夜视仪 overlay 换层后消失**：自动重建
- **多人模式客户端无法穿戴夜视仪/耳机**：WearWearable Prefix 添加 KrokMP 守卫
- **食物多次使用耐久异常**：改用原版 destroyAtZeroCondition
- **医疗物品 PPU**：6 件物品图标过小

## [1.1.5] - 2026-07-25

### 新增

- **战术耳塞系统**（2件，新 `ear` 槽位）
  - Peltor TEP-300（`tep300`）：入耳式电子防护耳机，小型电池供电，满电 15 分钟
  - CENS ProFlex DX5（`proflextac`）：高端版本，更强降噪和听力增强
  - 有电：听力损伤降低 60%/70%，听距 +20%/+40%，环境音量 +5/+5.5dB，主动降噪（SoundCutoff ×0.4/×0.3）
  - 无电：听力损伤降低 50%/60%，听距 -60%/-75%，环境音量 -10/-11dB
  - 通用：减轻声波炮视觉/听觉影响（鱼眼上限、静音时间缩短）
  - 世界生成：物资箱 5%/3%、空投舱 5%/3%、空投胶囊 8%/5%、尸体 2%/1%、崩溃舱 1%/0.5%
- **防弹插板世界生成**：物资箱 10% 概率生成插板（70% 普通 / 30% 高级）
- **尸体生成上限提升**：从最多 1 种改为最多 2 种不同类型物品
- **商人售卖自定义物品**：每类型最多 1 件（枪/护甲/弹挂/头盔/夜视仪/耳机/背包/近战/维修套件）
- **弹挂甲反向锁定**：`ArmoredRigWearPatch` 阻止先穿弹挂再穿弹挂甲

### 变更

- **cangetwet 标签清理**：移除所有非枪械物品的 cangetwet（头盔 7 + 近战 2 + 夜视仪 3 + 维修套件 1），仅枪械保留
- **近战属性调整**：Red Rebel 冰镐 hammering 18 -> 50，M-2 战术剑 cutting 30 -> 70
- **头盔生成权重调整**：SSh-68=8、6B47=6、Calman=5、Ulach=4、Exfil=4、FAST MT=4、Rys-T=2
- **手枪图标统一**：Glock17 PPU 22->27、USP PPU 24->27/Pivot X 0.35->0.30，与 Deagle 一致
- **背包分类调整**：category 从 "container" 改为 "custom"，不再出现在合成列表
- **合成配方分类调整**：护甲/弹挂甲修复配方 -> 材料栏，弹匣合成配方 -> 实用物品栏
- **冰镐攀爬体力消耗**：StaminaPerJump 1.0 -> 2.0（翻倍）

### 修复

- **item.cont 绑定缺失**：30 件容器物品（11 背包 + 8 弹挂 + 11 弹挂甲）的 `item.cont` 为 null，导致耐久条不随重量变化、衰减时间显示异常
- **item.battery 绑定缺失**：5 件电池物品（3 夜视仪 + 2 耳机）的 `item.battery` 为 null，导致无法卸下电池
- **世界生成链式反应**：自定义物品的 Container.Awake 触发更多物品生成，添加 `IsSpawning` 锁和 `Item` 组件检查
- **VSS 被原版战利池生成**：加入 `HiddenFromLootPoolIds`
- **所有自定义物品被原版战利池生成**：`IsHiddenFromLoot` 新增 `WeaponItemIds` 检查
- **原版背包出现在合成列表**：`RecipePatch` 新增 `HiddenFromLootPoolIds` 配方移除
- **玩家出生点生成物品**：`Item.Start` 补丁添加 5 米距离检查
- **尸体物品过多**：从 8 个独立概率调用改为互斥单选（后改为最多 2 种）
- **generatingWorld 阻止加载存档生成**：移除检查，改用 `Item` 组件检查区分世界容器和物品容器

## [1.1.2] - 2026-07-23

### 优化

- **帧率优化 - 空 Harmony 补丁移除**：注释 71 个空 `[HarmonyPatch(typeof(PlayerCamera)...ItemHoverDescription)]` Postfix 补丁，消除每帧 83 次空调用开销（即使方法体只有 `return;`，注册的补丁仍每帧执行）
- **帧率优化 - 夜视仪系统**：
  - 缓存 NVG 引用和耗电率，每 30 帧刷新一次（替代每帧 3 次 GetComponent/查找）
  - 预创建 4 张噪声 Sprite 轮换替代每帧 `Texture2D.GetPixels()`/`SetPixels()`/`Apply()`，消除每帧 GC 数组分配
  - 移除 `_noiseWorkTex` 工作纹理字段
- **帧率优化 - 瞄准镜**：ScopeZoomPatch 先检查 `body.GetItem(body.handSlot)`，仅持 AXMC 时才调用 `HasWearable("autozoomgoggles")`
- **帧率优化 - 护甲耐久**：ArmorConditionPatch 添加快速路径 `if (__result <= 0f) return;`，耐久归零时跳过 `GetLimbWearables()` 遍历

### 变更

- **移除耐久百分比显示**：删除 `ConditionNamePatch.cs`，新增 `FullNameConditionPatch` 拦截 `Item.get_fullName` 移除游戏原生的 `(XX%)` 耐久后缀（游戏在 `fullName` 属性中始终追加 condition 百分比，非模组添加）
- **VSS 枪口火光禁用**：整体式消音器不应有枪口火光，`muzzleParticle.Stop()` + `emission.enabled=false` + `SetActive(false)`
- **cangetwet 标签清理**：移除 23 件防弹衣和 2 件近战武器（Red Rebel / M-2 战术剑）的 `cangetwet` tag

### 修复

- **MBSS 世界体积过小**：`RegisterWithCUCoreLib` 缺少 `customInfo.Icon` 赋值且未设置 `SpriteScale`。MBSS 图标 PPU=22.5（其他装备为6），需设置 `SpriteScale=3.75f` 补偿 3.75 倍尺寸差异
- **Pilgrim/SsoAttack2/6SH118 背包不显示衰减倒计时**：`EnsureRegisteredInItemTable` 中缺少 `rotSpeed`/`decayMinutes`/`decayInfo` 字段，游戏从模板读取而非实例，存档加载后不显示衰减倒计时

## [1.1.1] - 2026-07-22

### 修复

- **夜视仪电池丢失**：存档加载后 BatteryItem 组件丢失导致按 N 无反应，新增 `EnsureNVGBattery` 动态补上组件，电量判断改为 `condition <= 0f`
- **语言切换不生效**：刀、护甲、背包切换英文后仍显示中文，新增 `I18nRefreshPatch` Prefix 在悬停时刷新 `ItemInfo.fullName/description`；移除 18 个文件中缓存的 `marker.displayName`
- **背包缺少可撕裂属性**：11 个背包添加 `rippable` tag 和 `CraftingQuality`，amount 匹配各背包 `WearableHitDurabilityLossMultiplier`（LK3F=5, SH118=10 等）
- **背包衰减速度异常**：`decayMinutes` 未设置导致 UI 显示"30多分钟损坏"，现设置 `decayMinutes = (1/DecayRatePerSecond)/60`
- **背包 Container 组件丢失**：CUCoreLib 覆盖 ItemInfo 后 Container 配置丢失，在 `ConfigureSpawnedItem` 中重新确保 `maxWeight/maxWeightPerItem/encumberanceMult`
- **夜视仪噪声纹理损坏**：`_noiseImg.sprite.texture.SetPixels` 原地修改原始纹理数组，改用独立 `_noiseWorkTex` 工作副本
- **维修套件耐久归零不销毁**：添加手动 `Destroy(item.gameObject)`
- **USP 弹匣 tags 错误**：`cangetwet` -> `belttool`
- **7 种弹匣缺少悬停描述补丁**：Deagle/Glock17/M4A1/P90/UMP45/RPD/USP
- **退弹日志显示 0 发**：先保存 `roundsInMag` 再清零
- **夜视仪路径回退值为空字符串**：改为 `BepInEx.Paths.PluginPath`
- **RecipePatch 日志配方数量错误**：8->10 弹药，10->11 弹匣

### 变更

- **M-2 战术剑重量**：1.3u -> 0.8u
- **Red Rebel 冰镐重量**：1.1u -> 1.0u
- **SFMP 背包容量**：14u -> 10u
- **6B516 down 贴图**：从复制 6b516.png 改为 1x1 透明占位（6B516 非头盔）
- **武器维修套件分类**：从医疗分类改为 custom（不再显示为瘀伤治疗包）
- **VSS 无弹匣贴图**：153x41 修正为 100x30（与有弹匣一致）
- **VSS 弹匣贴图**：去除多余旋转
- **csproj**：添加 `equipment/*.wav` 包含规则

### 新增

- **武器维修套件世界生成**：物资箱 7%、空投胶囊 12%、尸体 3%、崩溃舱 1%
- **I18nRefreshPatch.cs**：语言切换后刷新自定义物品本地化文本

### 贴图文件修复（12项）

| 原文件名 | 新文件名 | 说明 |
|---------|---------|------|
| `2DayAssault.png` | `mysteryranch2day.png` | 两日突击背包显示为瘀伤治疗包 |
| `Day Pack.png` | `daypack.png` | 文件名空格 |
| `Attack 2.png` | `ssoattack2.png` | 文件名空格 |
| `6B47.png` | `6b47.png` | 大小写 |
| `LK3F.png` | `lk3f.png` | 大小写 |
| `Partizan.png` | `partizan.png` | 大小写 |
| `Pilgrim.png` | `pilgrim.png` | 大小写 |
| `ReadyPack.png` | `readypack.png` | 大小写 |
| `trigge.wav` | `trigger.wav` | 夜视仪开关音效不触发 |
| 新建 | `6b516_down.png` | 透明占位 |
| 新建 | `6lbt2670.png` | 从 SFMP.png 复制 |
| 新建 | `deagle/glock/usp_magout.png` | 无弹匣图标 |

## [1.1.0] - 2026-07-22

### 新增

- **夜视仪系统**（3件）
  - GPNVG-18 四目全景夜视仪（`gpnvg18`）- 全景视野，仅兼容 FAST MT / Galvion Calman
  - PVS-14 单目夜视仪（`pvs14`）- 兼容 FAST MT / Galvion Calman / 6B47
  - PVS-31A 双目夜视仪（`pvs31a`）- 仅兼容 FAST MT / Galvion Calman
  - 需先佩戴兼容头盔，装备后按 N 键开关，附带开关音效
  - 暗角遮挡修复（sortingOrder=-1），低温屏幕边缘提示不再被遮挡
  - 噪声纹理使用独立工作副本，避免原地修改损坏原始纹理

- **VSS "绞丝机" 特种狙击步枪**（`vss`）
  - 9x39 口径全自动消音狙击步枪，整体式消音器（响度 0.32）
  - 30 发弹匣，动物伤害 105，结构伤害 88，后坐力 2.8
  - 专用 VSS 弹匣（`vss_mag`，30 发，配方同 AKM 弹匣）
  - 专用 9x39mm SP-5 特种弹药（`939sp5`，亚音速钢芯弹）
  - 枪械/弹匣/子弹不在世界生成，仅可通过合成或控制台获取

- **武器维修套件**（`weaponrepairkit`）
  - 可使用 4 次，手持枪械右键使用即可将耐久回满
  - 重量 8.5u（随耐久消耗线性减少），价值 52
  - 世界生成：物资箱 7%、空投胶囊 12%、尸体 3%、崩溃舱 1%

- **夜视仪世界生成**
  - 物资箱 10%、空投胶囊 10%、空投舱 8%
  - PVS-14 权重 70% / GPNVG-18 权重 30%

- **夜视仪开关音效**（`trigger.wav`）

### 变更

- **枪械耐久消耗调整**：所有 14 把枪械耐久消耗提高 0.2
  - AKM: 0.10→0.30、M4A1: 0.12→0.32、UMP45: 0.13→0.33、RPD: 0.16→0.36
  - USP: 0.20→0.40、P90: 0.08→0.28、VSS: 0.30→0.50、MP153: 0.30→0.50
  - SKS: 0.40→0.60、DVL10: 0.40→0.60、Glock17: 0.50→0.70、AXMC: 0.50→0.70
  - MP133: 0.60→0.80、Deagle: 0.70→0.90

- **SFMP 背包容量调整**：6LBT-2670 容量从 14u 调整为 10u

- **README 更新**：新增夜视仪、VSS、维修套件章节，更新功能概览和世界生成表

### 修复

- **贴图文件名修复**（12项）
  - `2DayAssault.png` → `mysteryranch2day.png`（两日突击背包显示为瘀伤治疗包）
  - `Day Pack.png` → `daypack.png`、`Attack 2.png` → `ssoattack2.png`
  - `6B47.png` → `6b47.png`、`LK3F.png` → `lk3f.png`、`Partizan.png` → `partizan.png`
  - `Pilgrim.png` → `pilgrim.png`、`ReadyPack.png` → `readypack.png`
  - `trigge.wav` → `trigger.wav`（夜视仪开关音效不触发）
  - 新建透明占位 `6b516_down.png`（6B516 非头盔，down 用空白占位）
  - 新建 `6lbt2670.png`（从 `SFMP.png` 复制）
  - 新建 `deagle_magout.png`、`glock_magout.png`、`usp_magout.png`（无弹匣图标）
  - csproj 添加 `equipment/*.wav` 包含规则

- **Bug 修复**
  - 夜视仪噪声纹理原地修改损坏问题（创建独立 `_noiseWorkTex`）
  - USP 弹匣 tags 错误（`cangetwet` → `belttool`）
  - 7 种弹匣缺少悬停描述补丁（Deagle/Glock17/M4A1/P90/UMP45/RPD/USP）
  - 维修套件耐久归零不销毁问题（添加手动 `Destroy`）
  - USP 弹匣缺少 `ResizeColliderToSprite` 方法和调用
  - 退弹日志始终显示 0 发（先保存再清零）
  - 夜视仪路径回退值为空字符串（改为 `BepInEx.Paths.PluginPath`）
  - RecipePatch 日志配方数量错误（8→10 弹药，10→11 弹匣）

### 内部

- `KrokMpHelper.IsMultiplayer` 多人模式守卫（维修套件 useAction）
- 维修套件加入 `ConditionNamePatch` 耐久显示列表
- VSS 无弹匣贴图尺寸修正（153x41 → 100x30）
- VSS 弹匣贴图比例修正（去除多余旋转）

## [1.0.0] - 初始版本

- 13 把自定义枪械（AKM/M4A1/SKS/DVL10/AXMC/MP133/MP153/Deagle/Glock17/P90/UMP45/USP/RPD）
- 2 把近战武器（Red Rebel 冰镐 / M-2 战术剑）
- 12 件防弹背心、11 件插板胸挂、8 件战术胸挂
- 6 件防弹头盔、11 件背包、2 种防弹插板
- 9 种自定义弹药、10 个自定义弹匣
- 口径隔离系统、世界生成系统、合成配方系统
