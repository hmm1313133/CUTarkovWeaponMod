# CUTarkovWeaponMod v3.0 重构方案

**日期**：2026-12-01
**状态**：实施中（2026-12-01 确认方案；W0–W2 已实施，W3 代码与自动检查完成，实机验收待做）
**起点**：分支 `refactor/v2.1.0-cucorelib1.1` @ `759082e`，278 个生产 `.cs`、78,379 行；Release 构建 0 错误 284 警告（全部是可空性警告）；测试 39 条（静态）+ 16 条（加载真实 DLL 的集成测试）
**依据**：本仓库源码、`docs/` 下四份审计、Together 5.5.5 / CUCoreLib 1.1 反编译源码，以及医疗 mod v0.6 的重写经验（`../docs/ARCHITECTURE_V2.md`、`../docs/REWRITE_PLAN_V0.6.md`）

本文件只定方案，不改生产代码。实施中发现与本文件不符的事实，先改本文件再改代码。

---

## 一、现状

### 1. 规模

| 项 | 数量 |
|---|---|
| 物品（`Core/WeaponItemSpec.cs`） | 219 |
| `Framework/*ItemSystem.cs` | 174 个文件；另有 35 个物品的类塞在 `GunMagPatch.cs`（14 种枪匣）、`AmmoItemSystem.cs`（10 种子弹）、M4 多类文件里 |
| 手写 `Item.GlobalItems[...] =` | 175 个文件、252 处 |
| `File.ReadAllBytes` / `Sprite.Create` | 142 / 174 个文件；共享的 `WeaponAssets` 加载器 0 处使用 |
| 每个文件一份 `ResizeColliderToSprite` | 157 份 |
| 最大的共享文件 | `SuppressorSystem.cs` 3,647 行、`GunMagPatch.cs` 3,007、`GunVisualComposer.cs` 1,832、`AmmoItemSystem.cs` 1,684、`WeaponMpSync.cs` 1,569 |

### 2. 注册：每次 `Item.SetupItems` 注册三遍

1. `Plugin.Awake` → `WeaponRegistrar`：219 个物品向 CUCoreLib `ItemRegistry` 注册**只有 id 的空壳**（`WeaponRegistrar.cs:86-98`）。物品表里的重量、价值、识别度是推断值，不敢写进去。
2. CUCoreLib 的 `InjectItems` 把空壳写进 `Item.GlobalItems`。
3. `WeaponItemRegistryPatch`（`WeaponItemRegistration.cs:663`）先把 219 个 id 从 `GlobalItems` 删掉，再调用 208 次 `EnsureRegisteredInItemTable`（每个文件用 `CloneItemInfo` 手写一份 `ItemInfo`），最后 `WeaponCUCoreLibMode.OnItemsSetup` 反射复制字段、按物品 id 走约 30 个 `if` 分支补图标，再注册一次。

原因是**真实数值只存在 175 个 `CloneItemInfo` 方法体里**，物品表与代码已经漂移（例：`6b45` 表里重量 0.1、价值 10，`6B45ItemSystem.cs:37-40` 实际是 4.4、64；65 个物品用的是默认重量/价值）。`docs/REGISTRATION_TIMING_AUDIT.md` 推荐的「Awake 一次性官方注册」因此一直做不了。

### 3. 配件数据分散在四个地方

一个配件的数值在自己的 `*ItemSystem.cs`（1–5 个 `const` 倍率），但它的槽位、与哪把枪兼容、开火效果、贴图偏移分别硬编码在：

- `SuppressorSystem.cs`：14 个 `HashSet<string>` 槽位表（`:264-743`）、5 个按枪的兼容函数（`:839-1057`）、`FireEffectsPatch` 里 79 段 `if (HasAttachment(X.ItemKey)) knockBack *= X.KnockBackMult`，引用 98 个物品类型。
- `GunVisualComposer.cs`：86 处物品 id、104 次贴图加载、写死的像素偏移。
- `M4VisualComposer.cs`：58 处物品 id。
- `CaliberPatch.cs`：口径表 3 个字典。

新增一个配件要改 4–5 个文件。

### 4. 联机：与医疗 mod v0.5 同类的结构问题

- **只有一个判断**：`WeaponExecution.IsAuthority`。没有「这次回调是施救者预测 / 主机权威 / 旁观重放」的区分，也不知道是谁开的枪。
- **模拟里直接做表现**：主机上 `AttachToGun` 播放 `combine` 音效并刷新贴图（`SuppressorSystem.cs:1745`）；换匣补丁在同一处改状态、放音效、刷新贴图、广播（`GunMagPatch.cs:2635-2652`）。主机替客户端执行时，这些都发生在主机屏幕上。
- **开火效果按本机玩家算**：`FireEffectsPatch` 的 `GetGunBody` 恒为 `PlayerCamera.main.body`（`SuppressorSystem.cs:2317`），连发的「枪口上跳」写到本机玩家手臂上，哪怕是在重放别人的射击。M4 长枪管扳机拦截会吞掉 Together 的重放并在主机屏幕上弹提示（`:2174-2203`）。
- **两套传输层**：`WeaponMpSync.Register` 启动时选一次 Together 命名消息或 CUCoreLib 通道，发送时每次重新判断（`WeaponMpSync.cs:213-232` 与 `:712, 1482`），两边可能不一致（审计 R5）。`Core/WeaponSync.cs`（SyncEnvelope）完全没有调用方。
- **Together 反射散在两个文件**：`TogetherMpTransport.cs:80-140`、`WeaponMpSync.cs:95-150, 460-490`。
- **已核实的 Together 覆盖**（本方案新增的发现）：联机时 Together 用 `Body_CombineItems_MultiplayerPatch` 接管 `Body.CombineItems`，自己写了一份 `LoadMag`（`Body_CombineItems_MultiplayerPatch.cs:57-123`），**不调用** `GunScript.LoadMag`。所以本 mod 挂在 `GunScript.LoadMag` 上的两个补丁（`GunMagPatch.cs:2515` 枪匣白名单与 `currentMagId`、`CaliberPatch.cs:351` 口径检查）在联机拖拽装匣时都不执行，只剩 `Body.CanCombine`（`CaliberPatch.cs:377`）还在。这能解释审计里「联机装匣后匣型 / 容量不对」一类问题。
- **地堡没有联机判断**：蓝区、红区读卡器和掉落在每台机器各执行一次（`BlueAreaBunker.cs:344-414`、`RedAreaBunker.cs:326-462`，审计 L9）。`GuardLoadout`（守卫死亡掉落）也没有。
- `GAMEPLAY_AUDIT.md` B 档 13 项里，代码可直接确认的有 R1、R2、R3、R5、R6、R7、R23、R24、L9。

Together 已经同步的枪械状态（不用本 mod 管）：射击判定与伤害（`GunScript_Fire_MultiplayerPatch`）、上膛 / 保险、`hasMag`、`roundsInMag`、膛内子弹、物品 `condition` 与电量。**Together 不同步**：`magCapacity`、`feedType`、`GunAttachmentHolder`（当前匣型、配件、配件电量）。这些必须由本 mod 复制。

### 5. 存档

- 物品状态通过 CUCoreLib `SaveRegistry.RegisterItemProvider("cutarkovweapon.item.v3")` 保存（`WeaponCUCoreLibMode.cs`）：子弹数、匣内状态、当前匣型、配件 id、战术灯电量。W5 起旧 key `cutarkovweapon.runtime` 不再注册，旧档只会得到 CUCoreLib 的一条 unknown provider 警告。
- 与医疗 mod 第五节的调研一致：单机、QoL 存档槽、Together 主机按玩家嵌套存档（`mp_save/<pid>`）都会经过 CUCoreLib 的 SaveCoordinator，**身上的**枪都能保存；客机不存档，以主机为准。
- **原版不保存世界物品**（W5 复核，反编译确认）：`SaveSystem.SaveGame` 只遍历 `body.slots`、`body.GetAllWearables()` 与身上容器；存档只发生在 `SaveAndExit`（下一层 → 存档 → 回主菜单）；读档时 `WorldGeneration.Start` 先调 `SaveSystem.TryLoadGame()`，再跑 `InstantiateWorld` 重新**随机**生成整张世界（无固定种子）。CUCoreLib 的 `cucorelib.buildings` 世界 provider 只存自定义建筑的位置 / 血量，不存物品。所以地上 / 容器里的枪在读档后根本不存在，不是「变成裸枪」；本 mod 因此不注册世界存档 provider。
- **掉落记录**（W5 已改）：不再按实例 id 放进程级静态集合，改为挂到世界生命周期上的 `Runtime/Simulation/WorldDropLedger`；记录只在本世界内有效，读档后的新世界重新掷骰。
- 同局断线重连：Together 把物品 GameObject 原样挂到隐藏的 `invholder` 上（`PlayerSavedState.cs:64-109`），组件不丢，**不需要**医疗 mod 那样的 ReconnectCache，但要实机确认。
- `Core/WeaponStateSerializer.cs` 是死代码。

### 6. 对医疗 mod 的依赖

硬依赖（`Plugin.cs:16`、csproj `ProjectReference`、医疗 mod 的 `InternalsVisibleTo`），实际只用了 7 个文件里的 `ConsoleSpawnPatch`：

- `CustomItemPrefabs`（11 处，往医疗 mod 的字典里写 219 个武器 id 再读回来）
- `ExternalItemConfigurer`（让医疗 mod 的生成回退调用武器配置）
- `TrySpawnCustomItem`（测试指令）

医疗 v0.6 下这些仍能编译、行为正确，但这是借用别人的内部字典，没有必要。其余 `I18n`、`MedicalItems` 等已在 v2.1.0 去掉。`BlueAreaBunker.cs:33-40` 的掉落表写了医疗物品 id，医疗 mod 没装时会生成不存在的物品。

### 7. 其他

- 284 个警告全部是可空性（CS8600 242 处等），集中在 `GunMagPatch`、`SuppressorSystem`、`WeaponMpSync`、`GunVisualComposer`、`AmmoItemSystem`。
- `AimZoomFovPatch.cs:23` 是本 mod 唯一的 Transpiler。
- `Core/WeaponUseAttribute.cs` 的 `[WeaponUse]` / `[WeaponEffect]` 从医疗 v0.5 移植过来，没有任何物品使用。
- 22 个文件里有直接 `return` 的空 `TickDecay()`。
- 没有自定义小游戏，医疗 mod 修过的 `minigame_ids` 问题不适用。

---

## 二、目标

1. **物品是数据**：219 个物品的数值、槽位、兼容规则、开火效果、贴图偏移都在一处定义；删除 174 个 `*ItemSystem.cs`。
2. **注册一次**：在 `Plugin.Awake` 用 CUCoreLib 官方注册表注册完整的 `CustomItemInfo`，不再写 `Item.GlobalItems`、不再 `CloneItemInfo`、不再 patch 模板工厂（CUCoreLib 1.1 能表达的部分）。
3. **联机分层**：与医疗 v0.6 相同的回调角色判定；数值只在主机改；音效、贴图、提示只在本机；所有 Together 反射集中在一个文件。
4. **独立于医疗 mod**：去掉硬依赖与 `ProjectReference`。
5. **数值不变**：照搬现有代码的常量（不是注释、不是物品表里的推断值），每个物品有数值核对测试。
6. **每一步**：Release 构建 0 错误 0 警告、测试全绿、提交并推送；联机相关步骤附实机验证清单。

不在范围内：调整平衡、新增物品、改动美术资源。

---

## 三、分层

沿用医疗 v0.6 的分层，按枪械需要调整：

```
Core/Defs/          纯数据（测试工程直接编译）：物品、枪、匣、弹、配件、护甲、背包、食物、钥匙卡
Core/Rules/         纯逻辑：配件兼容、槽位、开火倍率汇总、口径匹配、回调角色、字段同步分类
Runtime/Compat/     唯一接触 Together 内部的地方（命名消息、物品 netId、发送者 Body）
Runtime/Invocation/ 判定回调角色；唯一的使用回调表
Runtime/Simulation/ 只在主机改数值：装卸配件、装卸匣、上弹、开火倍率、护甲、地堡掉落
Runtime/Replication/ 主机 → 客户端复制 Together 不管的枪械状态（匣型、配件、配件电量、容量、供弹方式）
Runtime/Presentation/ 每台机器只为本机：枪械贴图合成、音效、瞄具缩放、夜视、提示、改枪面板
Runtime/Interaction/ 改枪面板、钥匙卡读卡器等需要玩家操作的入口：只在操作者本机打开，结果作为请求交给主机
```

### 回调角色

与医疗 v0.6 `InvocationRules` 相同（单机 / 施救者预测 / 主机权威 / 旁观重放），另加一条枪械特有的判定：
**射击的发起者**。Together 的射击重放在其他机器上调用 `GunScript.Fire`（`GunScript_Fire_MultiplayerPatch.cs:511-548`），
开火效果补丁需要知道这把枪握在谁手里（持枪 Body），而不是取 `PlayerCamera.main.body`。

### 数值写入

- 原版字段只在 `Runtime/Simulation/FieldWrites.cs` 写，并登记 Together 是否同步（`roundsInMag` 同步，`magCapacity` 不同步，等等）。
- `GunScript` 上 Together 不同步的字段（`magCapacity`、`feedType`）与 `GunAttachmentHolder` 的内容由主机写入后，经 Replication 层下发。

---

## 四、数据模型

按审计结果，219 个物品里约 190 个是纯数据，约 20 个需要一个小的命名钩子，约 10 个需要真正的代码。

| 类别 | 物品数 | 定义 | 需要的代码 |
|---|---|---|---|
| 枪 | 15 | 弹容、口径、射速、后坐、伤害、音量、散布、耗损、供弹方式、射击模式、枪口偏移、音效文件、无匣贴图 | M4A1 弹鼓贴图、SKS 贴图两个命名钩子 |
| 弹匣 | 20（含 14 个枪匣） | 弹容、口径、适用枪、图标 | 卸弹回调共用一个 |
| 子弹 / 弹盒 | 20 | 口径、弹种、盒装数量 | 无 |
| 配件 | 约 100（含 M4 零件） | 槽位、适用枪（规则表）、开火倍率（后坐 / 散布 / 瞄准 / 音量 / 耗损 / 伤害 / 噪声 / 耐久）、贴图层与偏移 | TapcoIntrafuse 的条件倍率一个钩子 |
| 瞄具 / 灯 / 激光 | 12 | 缩放档位、耗电、激光参数 | 一个通用控制器（取代 8 个几乎相同的 `*Controller`） |
| 护甲 / 插板 / 头盔 / 面罩 | 42 | 护甲值、耐久损失、保温、容器、可同时占用的槽位、视觉偏移 | 一个通用的「同时占用胸挂槽」补丁（取代 10 个 `*DualSlotPatch`） |
| 背包 | 11 | 容器参数 | 无（删除空的 `TickDecay`） |
| 夜视 / 热成像 / 耳机 | 6 | 需要的头盔、耗电、听觉参数 | 一个通用的「需要头盔」补丁（取代 3 个） |
| 食物 | 11 | 饱食、水分、心情、次数、音效 | 无 |
| 钥匙卡 | 3 | 对应地堡 | 无 |
| 近战 / 工具 | 4 | — | RedRebel 跳跃补丁、修枪工具、多用刀（真正的代码，保留为命名钩子） |

### 关键：从代码提取真实数值

物品表现有的重量 / 价值 / 识别度 / 刷新率是推断值，**不能用**。每一批迁移先做一件事：
用只读子代理逐个读取 `*ItemSystem.cs` 的 `CloneItemInfo` / `EnsureRegisteredInItemTable` / `ConfigureSpawnedItem` 与常量，
把**运行时实际生效**的值写进数据定义，并在测试里写死这些旧值核对。物品表里与代码不一致的值以代码为准，差异列进本文件附录。

### 配件规则表

`SuppressorSystem` 里的 14 个槽位集合和 5 个按枪兼容函数改成一张表：
「配件 id → 槽位、允许的枪（或枪的类别）、互斥关系」。
`FireEffectsPatch` 的 79 段 `if` 改成「遍历这把枪上的配件，乘上各自定义的倍率」，规则写成纯函数，测试用 v0.5 的组合逐项核对
（每把枪抽几种典型配件组合，核对汇总后的后坐 / 散布 / 伤害与现在的代码一致）。

---

## 五、步骤

每一步结束：Release 构建 0 错误 0 警告、两套测试全绿、提交并推送。标注「需双端日志」的步骤附实机验证清单。

| 步骤 | 内容 | 完成标准 |
|---|---|---|
| **W0 清理与骨架** | 新分支 `rewrite/v3`。消除 284 个可空性警告（不改行为）并开启警告视为错误；删除死代码（`WeaponSync`、`WeaponStateSerializer`、`WeaponUseAttribute`、空 `TickDecay`、`ReportConsumeItem`、`ConfigureNetworkItem`）；建立 `Core/Defs`、`Core/Rules`、`Runtime/*` 骨架与结构性断言（先红灯） | 0 警告；断言就位：模拟层不调用表现；只有 `Runtime/Compat` 引用 Together；`Core/` 不引用引擎；原版字段只在 `FieldWrites` 写 |
| **W1 去掉医疗依赖** | 自带 prefab 映射（从物品表派生）、自带生成回退（取代借用医疗 mod 的 `UtilsCreateFallbackPatch`）、测试指令改用 `Utils.Create`；删 `ProjectReference` 与硬依赖；蓝区掉落里的医疗物品改为「装了医疗 mod 才掉」 | 单独安装武器 mod 能启动、能生成全部 219 个物品；装医疗 mod 时行为不变 |
| **W2 数据定义与一次性注册**（需双端日志） | 按类别分批：食物、背包、钥匙卡 → 护甲 / 头盔 → 子弹 / 弹盒 / 弹匣 → 枪。每批先提取真实数值、写数据定义与核对测试，再改为在 `Awake` 注册完整 `CustomItemInfo`，删除对应文件。全部迁完后删除 `WeaponItemRegistryPatch` 的删除重建、`OnItemsSetup`、`WeaponTemplateFactory`（若 CUCoreLib 1.1 有对应能力；没有则保留并写明原因） | 每批数值核对测试通过；`Item.GlobalItems[...] =` 写入为 0；启动只注册一次 |
| **W3 配件规则** | 配件改为数据 + 规则表；`FireEffectsPatch`、`GunVisualComposer`、`M4VisualComposer`、`CaliberPatch` 改为读定义；删除剩余的配件 `*ItemSystem.cs` | 组合核对测试通过；新增一个配件只需加一条定义 |
| **W4 联机分层**（需双端日志） | `Runtime/Compat/TogetherCompat` 收拢两处反射；只保留 Together 命名消息一条传输；回调角色判定；装卸配件 / 装卸匣 / 卸弹作为请求发给主机，主机执行后复制；音效、贴图、提示移到表现层只在本机；开火效果按持枪 Body 计算；**处理 Together 接管 `CombineItems` 的问题**：在 Together 的 `LoadMag` 之后挂补丁（或在 `Body.CombineItems` 层）做匣型白名单、口径检查和 `currentMagId` 更新；地堡、守卫掉落只在主机执行 | B 档 R1–R7、R23、R24、L9 逐项关闭或写明实机结论；主机屏幕不出现客户端操作的音效 / 提示 |
| **W5 存档补齐**（需双端日志） | 新存档 key `cutarkovweapon.item.v3`（旧档不转换），payload 改为全量写入、读档整体覆盖；**不注册世界存档 provider**（原版不保存世界物品，读档即新世界）；掉落记录改为世界状态 `Runtime/Simulation/WorldDropLedger`（不再按实例 id 放静态集合），只在本世界内有效 | 身上的枪存档 / 读档后配件、匣型、容量、弹药、设备电量全在（「配件已全部拆下」不再残留）；v2.1 旧档读取不报错（只记 unknown provider 警告）；同一掉落点在同一张世界里不重复掷骰，读档后的新世界重新掷骰 |
| **W6 收尾** | 删除 `Framework/` 下剩余旧文件；更新 README、ITEMS.md、CHANGELOG；版本号 3.0.0 | 所有结构性断言全绿；单机与联机回归清单通过 |

W1 可以先做，与医疗 mod 等日志的时间并行，风险最低。W2 是工作量最大的一步（约 200 个物品的数值提取）。

---

## 六、已确认的决定（2026-12-01）

| # | 问题 | 决定 | 对方案的影响 |
|---|---|---|---|
| 1 | 版本号与分支 | 新分支 `rewrite/v3`，版本 3.0.0；GUID `com.yourname.cu.tarkovweaponmod` 不变 | — |
| 2 | 对医疗 mod 的硬依赖 | 去掉 | W1 执行；两个 mod 可单独安装，只在蓝区掉落里检测医疗 mod 是否安装 |
| 3 | 旧存档 | 不考虑。旧档只要求不崩溃，枪械状态可以丢失 | 存档 provider 换新 key `cutarkovweapon.item.v3`，字段按新数据模型设计，不写旧格式转换；旧 key `cutarkovweapon.runtime` 不再读取（CUCoreLib 对不认识的 key 只记警告）。**W5 已落地** |
| 4 | 注释与代码不一致 | 以代码为准 | 差异列进附录 A，不在重构中修正；物品表里的推断值一律不用 |
| 5 | 可空性警告 | W0 一次清掉，并开启「警告视为错误」 | csproj 加 `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`，之后每一步都必须 0 警告才能构建 |

---

## 八、进度

### W0 清理与骨架：清理部分完成（2026-12-01，`ee27b4c`）

- 284 个警告清零，开启 `TreatWarningsAsErrors`。修复方式只加 `?` / `!` 标注，没有新增判断或提前返回；
  构建前后的 IL 逐条对比，除下面几项外没有指令差异：删除 3 个未使用字段
  （`NightVisionController._debugFrameCounter`、`WeaponUpdateNotifier._totalBytes` / `_downloadedBytes`，
  后者构造函数少了一条给未读字段赋 −1 的指令），编译器生成的异步状态机因此改名，三个静态数组换了数据地址（内容相同）。
- `RecipePatch.cs:634` 的 Harmony003 是误报（对象初始化器的成员名与参数同名），局部抑制并注明原因。
- 两处 `!` 可能掩盖已有的空引用，行为与 v2.1 相同，没有改：`WeaponCacheBunker.cs:353`（两张箱子图都缺失时）、
  `GunMagPatch.cs:2890`（实际不会为空）。
- 删除死代码：`Core/WeaponSync.cs`、`WeaponStateSerializer.cs`、`WeaponUseAttribute.cs`、`WeaponMoodles.cs`，
  `WeaponMpSync.ReportConsumeItem` / `ServerConsumeItem`，23 个无调用方的 `TickDecay`（其中 PACA 那份不是空函数，但同样没有调用方）。
- 分层骨架与结构性断言留到 W2 开始时与数据定义一起建，避免先建空目录。

### W1 去掉医疗依赖：完成（2026-12-01，`ee27b4c`）

- `Framework/WeaponPrefabs`：预制体映射与调试生成从物品表派生，取代医疗 mod 的 `ConsoleSpawnPatch.CustomItemPrefabs` / `TrySpawnCustomItem`。
- `Framework/WeaponSpawnFallbackPatch`：自带 `Utils.Create` 生成回退与 spawn 指令补全，逻辑与医疗 v0.5 相同。
- 删除医疗 mod 的 `ProjectReference`；`BepInDependency` 改为软依赖，只保证同时安装时医疗先加载。
- 删除 `WeaponCatalogConsistency` 的第 5 项（反射读医疗 mod 的字典）。
- 蓝区 SMU06 包只掉医疗物品，没装医疗 mod 时打开后不掉落（原来会生成不存在的物品并报错）。
- 测试：静态 41 条、集成 16 条全绿（1 条按约定跳过）；集成测试确认 57 个补丁目标全部命中真实程序集。

**实机验证清单（W0 / W1）**：
1. 只装武器 mod（不装医疗 mod）：能启动、进世界；控制台 `spawn` 能补全并生成任意武器物品；`weapontest spawn` 正常。
2. 同时装两个 mod：行为与 v2.1 相同（日志里医疗先于武器加载）；蓝区 SMU06 包照常掉落医疗物品。
3. 只装武器 mod 时打开蓝区 SMU06 包：日志 `medical mod not installed, no drops`，没有报错。

### 分层骨架与结构性断言：随 W2 第一批落地（2026-12-05）

- `Core/Defs/ItemDefs.cs`：纯数据（只 using System），测试工程 `<Compile Link>` 直接编译；
  `Core/WeaponItemDefs.cs`：已迁移物品的确认视图（id / prefab / 图标 / tags / 定义），与
  `Core/WeaponItemSpec.cs`（219 条脚本扫描清单，含推断值）分开。
- `Runtime/Simulation/`：`FoodUse`（食物回调）、`BackpackConfiguration`（背包生成配置）、
  `ItemDefinitionConfiguration`（生成配置入口）。`Runtime/{Compat,Invocation,Replication,Presentation,Interaction}`
  留到 W3/W4 与对应实现一起建，不先建空目录。
- 结构性断言（`tests/.../SourceRules.cs`，`arch:` 前缀 4 条）：
  `Core/Defs`、`Core/Rules` 不引用引擎/游戏/CUCoreLib/BepInEx；模拟层不做表现
  （`FoodUse` 里 v2.1.0 既有的 `Sound.Play` 是已登记例外，W4 才统一搬到表现层）；
  Together 内部只允许出现在 `Runtime/Compat`（W4 前的现状白名单，禁止新增）；
  已迁移 id 不得再被手写进 `Item.GlobalItems`。

### W2 第一批（食物 11 + 背包 11 + 钥匙卡 3）：完成（2026-12-05）

- 25 个 `*ItemSystem.cs` 删除；数值全部由只读子代理逐字提取，写进 `Core/Defs/ItemDefs.cs`，
  每个物品一条核对测试（`tests/.../DefinitionValueTests.cs`，期望值写死旧代码值）。
- `Core/WeaponDefinitionRegistrar`：在 `Plugin.Awake` 用 `ItemRegistry.BeginOwnerRegistration`
  一次注册完整 `CustomItemInfo`（真实数值 + tags + 可穿戴槽位 + Container + WornSprite + useAction），
  不再经过「Awake 空壳 → SetupItems 删除重建 → OnItemsSetup 反射拷贝」。
- 保留旧路径给未迁移批次：`WeaponRegistrar` 与 `WeaponItemRegistryPatch.Postfix` 跳过已迁移 id，
  `WeaponCUCoreLibMode.OnItemsSetup` 对已迁移 id `continue`；25 个物品的 ~22 个图标 if 分支删除。
- 掉落频率不变：仍由 `LootTuning.ResolveCategory / ResolveFrequency` 计算，
  分类权重和的统计口径与旧 `OnItemsSetup` 相同（219 条、排除项、按注册期 category 归组）。
- `WeaponTemplateFactory` **保留**（风险 3 已确认）：CUCoreLib 1.1 `CustomInstantiate.ChooseTemplateId`
  只认 Gun/Container/Battery/Liquid，食物与钥匙卡会落到 `bandage` 模板。
- 图标语义：普通/世界图标沿用 `WeaponAssets.GetIcon` 的归一化 PPU；背包穿戴图沿用旧
  `RegisterWithCUCoreLib` 的 **7 PPU**（新增 `WeaponAssets.GetIconAtPpu`，与归一化缓存分开），
  否则身上背包会放大近 2 倍。
- 6lbt2670 的 `tagRestriction`：CUCoreLib `ApplyContainerProperties` 会写
  `TagRestriction ?? 空数组`，在 `Item.Start` / `AutoPickUpItem` 清掉生成期复制的医疗过滤；
  新增 `BackpackTagRestrictionPatch`（`Item.Start` Postfix）在之后补回。
- 测试：静态 71 条全绿（含 25 条数值核对 + 4 条分层断言）、集成 16 条全绿（1 条按约定跳过）；
  Release 构建 0 错误 0 警告。

### 环境事实修正（2026-12-05）

- Together 已更新到 **5.5.6**（游戏目录 `BepInEx/LogOutput.log`：`Loading [Together 5.5.6]`）。
  反编译 `Together.Body_CombineItems_MultiplayerPatch` 确认：仍然自己实现 `LoadMag`、
  不调用 `GunScript.LoadMag`，本方案第一节第 4 条关于装匣白名单 / 口径检查失效的判断**在 5.5.6 依然成立**，
  W4 的修复方案不变。反编译产物在本机 `_together_556/`、`_cucl_11/`（已加入 csproj 与测试索引的排除规则）。
- 集成测试读 `CU_GAME_DIR` 环境变量，缺省回退 E 盘；本机游戏在 M 盘，运行时需
  `CU_GAME_DIR="M:/SteamLibrary/steamapps/common/Casualties Unknown"`。

### W2 第二批（护甲 31 + 插板 2 + 头盔 9 + 面罩 2 = 42 物品）：完成（2026-12-06）

- 41 个旧文件删除（ArmorPlateItemSystem 一个文件对应 cheapplate / advancedplate 两条定义），
  定义写进 `Core/Defs/WearableDefs.cs`：弹挂甲 11（`ArmoredRigDefs`）、纯护甲 12 + 头盔 8 + 面罩 2
  （`WearableDefs`）、胸挂 8（`ChestRigDefs`）、插板 2（`ArmorPlateDefs`）。
- `WearableDef` 用标记位记录旧代码里**不一致的写入**（`SpawnWritesHitMultiplier` /
  `SpawnWritesDecay` / `SpawnSyncsWearableStats` / `SkipSetTags` / `StripPrefabLights`），
  收敛时不把差异抹平；每项都有核对测试（`tests/.../WearableValueTests.cs`，42 条数值 + 4 条结构）。
- `Runtime/Simulation/WearableConfiguration`：统一的生成配置；`ArmoredRigDualSlot`：
  10 份逐字相同的 DualSlotPatch 收敛为一个通用 Postfix，目标集合由定义表派生，
  `Plugin.InstallDualSlotPatches` 只装一次。MBSS 的 Prefix + 真实弹挂优先 + 双重载版本
  语义不同，单独保留为 `Runtime/Simulation/MbssDualSlotPatch`（特性挂载）。
- 图标（本批最容易出外观回归的地方）：
  - 护甲 / 胸挂 / 弹挂甲：普通图沿用归一化 PPU（旧 ResolveIcon 生效值），穿戴图 7 PPU；
  - **头盔与面罩保留旧 8.5 PPU**：旧链路里归一化结果被各自 `RegisterWithCUCoreLib`
    的 8.5 图标覆盖，必须以 8.5 为准（26x12 面罩若改用归一化 13 PPU，世界尺寸 3.06 → 2.0）。
    用 `WearableDef.IconPpu` 显式记录并有回归锁；
  - 插板保留旧 32 PPU（64x64 PNG，归一化同为 32）；
  - 7 份 1x1 透明占位图合并为 `WeaponAssets.TransparentLimbPlaceholder`（CUCoreLib
    `CustomWearablePatches` 用 MultiWornSprites 的键生成 `secondaryLimbs`，减伤语义不变）。
- 测试：静态 117 条全绿、集成 16 条全绿（1 条按约定跳过）；Release 构建 0 错误 0 警告。

### W2 第三批（弹匣 17 + 子弹 10 + 弹盒 10 = 37 物品）：完成（2026-12-06）

- 8 个旧文件删除；`GunMagPatch.cs` 从 3007 行降到约 520 行（12 个弹匣类与 Marker 迁出），
  只保留 `GunLoadMagPatch` / `GunUnloadMagPatch` / `GunMagSoundHelper` 装匣与音效逻辑（W4 处理）。
- `Core/Defs/AmmoDefs.cs`：`MagazineDefs`（17）、`AmmoRoundDefs`（10）、`AmmoBoxDefs`（10）；
  `AmmoBoxLookup` 取代弹盒判定、子弹 prefab 选择、弹容量查询三处旧硬编码
  （`CaliberPatch` 两处 10 分支 switch + 分派、`GunMagPatch.GetMagCapacity` 的 17 个 if、
  `SuppressorSystem` / `WeaponMpSync` 对 SKS 弹容量的直引用）。
- **克隆型物品的注册拆两步**（与食物/护具的关键差异）：旧代码克隆原版 ItemInfo，
  category / slotRotation 来自运行时模板，Awake 时原版表不存在。因此
  Awake 注册完整数值 + useAction + 图标 + 频率（fallback category=custom、slotRotation=-90），
  `Runtime/Simulation/AmmoTemplateFields` 在 `Item.SetupItems` 补齐模板字段
  （弹盒额外克隆 rotSpeed 与 tags）。CUCoreLib `InjectSingleItem` 把同一个 CustomItemInfo
  放进 GlobalItems，所以补齐的就是注册对象本身，无需再注册。
- `usp_mag` 保留旧差异：唯一不克隆模板、直接用 fallback 字段的弹匣（`UseFallbackFields`）。
- 子弹不注册 useAction（旧代码就没有）；弹匣与弹盒共用「卸一发」回调；
  弹盒保留独有的 `usableWithLMB=true`。
- 弹匣 / 子弹的 22 个 `*Marker` 组件没有任何外部读取方，不再生成（存档不引用这些类型，
  CUCoreLib 存档按物品 id + 状态，不按组件）。若实机发现悬停文案缺失，回到这一条查。
- 格洛克弹鼓的**枪身**贴图保留旧参数（pivot 0.75、PPU 27），新增
  `WeaponAssets.GetIconAtPpuAndPivot`（AssetLoader 只有 LoadSpriteFromBytes 支持 pivot）。
- 测试：静态 158 条全绿（新增 41 条：17 弹匣 + 10 子弹 + 10 弹盒 + 查询助手 + 计数）、
  集成 16 条全绿；Release 构建 0 错误 0 警告。

**实机验证清单（W2 第三批，需双端日志）**：
1. 单机：17 弹匣 + 10 子弹 + 10 弹盒全部能生成，图标正确（弹匣是长条、子弹是小图标、弹盒是大盒）。
2. 装匣：每把枪只接受白名单弹匣（AKM 接受 akm_mag + x47mag，格洛克三种弹匣）；
   弹容量正确（RPD 100、X47 50、MAG5-60 60）；卸弹生成对应自定义弹匣而非原版 riflemagazine。
3. 弹盒：使用卸一发对应子弹，价值/重量随容量推算；弹盒不能塞进枪里。
4. 联机：装匣 / 卸弹 / 卸弹盒在双端表现一致，不出现双倍弹药或丢弹匣。

### W2 第四批（枪 15 + 近战 / 工具 4 = 19 物品）：完成（2026-12-06）

- 19 个旧文件删除；W2 四批合计迁移 **123 / 219** 个物品，Framework 从 247 个 .cs 降到 156 个。
- `Core/Defs/GunDefs.cs`：15 把枪的 GunScript 数值 + 物品表数值 + **每把枪各自的贴图
  pivot / PPU**（0.30~0.75、10~28）+ 音效目录与文件名 + 枪管/枪口偏移。
  枪械贴图**不能**套用归一化 PPU（旧链路里由各自加载器覆盖）。
- `Runtime/Presentation/GunVisuals`：枪械贴图与音效的统一入口，视觉合成器
  （GunVisualComposer / M4VisualComposer）改为调用它；SKS 的配件驱动三态贴图保留在这里。
- `Runtime/Simulation/GunConfiguration`：生成配置（GunScript 数值 + 音效 + 贴图 + 幂等枪管偏移），
  SKS 默认自带 sks_integral_mag 改件；同时把数值写进 CUCoreLib 官方 `GunProperties`，
  使 CUCoreLib 模板与生成路径也拿到正确数值。
- `Runtime/Simulation/GunTemplateFields`：与弹药同理，SetupItems 时从 rifle/pistol/shotgun
  补齐 category / slotRotation / rotSpeed / combineable / **useAction**（不复制则左键无法开火）。
- `Runtime/Presentation/GunSpriteRefreshPatch`：CUCoreLib 在 Item.Start / 拾取时会用背包图标
  覆盖 SpriteRenderer，把 GunScript 的持枪贴图冲掉（旧路径两者同图所以看不出）。
  该 Postfix 用 normalSprite 补回持枪贴图，配件合成枪以合成图为准。
- 近战与工具：`Core/Defs/ToolDefs.cs` + `Runtime/Simulation/MeleeAndTools.cs`
  （MeleeUse / RepairKitUse / RedRebelJumpPatch），AttackInfo 数值与蹬墙跳逻辑照搬。
- 测试：静态 176 条全绿（新增 18 条：15 枪 + 行为标记 + 近战 + 工具）、集成 16 条全绿；
  Release 构建 0 错误 0 警告。

**本批修正的既有问题**（计划允许范围内的行为修正，已记录）：
- 弹盒的物品表 Prefab 写的是 riflemagazine，与 AmmoBoxItemSystem 的 boxof12gauge 不符；
  第三批起按**定义模板**加载，弹盒现在有正确的 AmmoScript 容量。

**实机验证清单（W2 第四批，需双端日志，优先级最高）**：
1. 单机：15 把枪全部能生成、能开火、伤害与后坐与 v2.1.0 一致；持枪贴图大小与朝向正确
   （重点：格洛克 pivot 0.75、RPD PPU 10、MP153 PPU 28、VSS 枪管偏移 3）。
2. 装匣 / 卸弹 / 拉栓：弹容量正确、卸弹生成自定义弹匣、拉栓音效不缺失；
   SKS 直供弹仓、SKS-A5 弹匣与卸下弹仓时的贴图切换正确。
3. 配件：消音器、弹鼓（AKM X47 / M4 MAG5-60）装上后贴图合成正确，开火音效正确。
4. 近战：Red Rebel 与 M2 Sword 能攻击、伤害与耐久消耗不变；Red Rebel 蹬墙跳可用。
5. 修枪套件：对手中枪械使用能修满耐久，套件 4 次用完。
6. 读档：枪械的弹匣、配件、耐久、贴图恢复正确。
7. 联机：客机开枪、装匣、卸弹，两端表现一致，主机屏幕不出现客机的音效 / 提示异常。

### 下一步

完成下述 W3 双端实机验收后，再进入 W4 联机分层与装匣链路修复；W4 尚未实施完成。

### W3 配件规则：代码与自动检查完成，实机验收待做（2026-12-08，未提交）

- 以 `e84ffe6`（W2 第四批，累计 123 / 219）为基线继续实施。本轮共迁移 **88 个已有配件 / 带电可穿戴物 id**：
  82 个旧配件（含 16 个 M4 多类文件里的物品）+ 4 个夜视 / 热成像 + 2 个耳机；
  `AttachmentDefs` 另有 `sks_integral_mag` 内部供弹改件，合计 **89 条配件定义**。
  `WeaponItemDefs` 现已覆盖全部 **219 / 219** 物品 id，保留既有 id 与公开入口。
- `Core/Defs/AttachmentDefs.cs` 统一存放真实注册数值、槽位、适用枪、倍率、图标 PPU / pivot、
  缩放档位与视觉类别。`Core/Rules/AttachmentRules.cs` 集中兼容、槽位互斥、拆卸依赖、瞄准与开火倍率；
  `Runtime/Simulation/AttachmentConfiguration` 与 `AttachmentSimulation` 负责把这些定义应用到 Unity 实例。
  删除已迁移配件 / 夜视 / 耳机的独立 `*ItemSystem.cs` 与 `Core/WeaponRegistrar.cs`。
- `FireEffectsPatch` 的逐件倍率分支改由 `BuildFirePlan` 汇总，并按旧分支顺序处理
  音效选择与弹道 / 枪口偏移；`AimSystem` 读同一组定义。
  **恢复边界与旧实现有一处有意差异**：旧代码的「加长枪管」分支无条件覆写 `barrelOriginal`，
  加长枪管与任一其它消音器同装时会把已偏移的位置当成原位置保存，开火后弹道起点残留偏移；
  现在只有 `hexagonakm` 保留该覆写怪癖（`LegacyBarrelRestoreOverwrite`），其余组合恢复到开火前位置。
  `GunVisualComposer` / `M4VisualComposer` 通过 `AttachmentVisualKind` 分派并统一读取贴图，
  但**视觉类别和像素偏移仍在合成器中**：W3 没有把所有几何偏移搬入定义表，不能声称这一点已完成。
- 六个变倍瞄具共用 `AttachmentOpticController`，四个战术设备由定义驱动安装 / 拆卸和电量恢复；
  夜视 / 热成像 / 耳机的注册、续航、兼容头盔和表现参数迁入 `PoweredWearableDefs`。
- `WeaponDefinitionRegistrar.RegisterAll()` 在 Awake 为全部 219 项注册完整 `CustomItemInfo`。
  已删除旧 `GlobalItems` 删除重建与逐物品反射拷贝；`WeaponItemRegistryPatch` 仅保留
  `OnItemsSetup` 模板字段补齐和模板初始化入口，`WeaponTemplateFactory` 仍按风险 3 保留。
  客户端不写掉落频率；`SetupItems` 模板补齐不是第二次物品注册。
- 保留旧行为：Tapco 拆卸会各卸一次已装 M4 后托和前握把；AXMC 握把垫只卸自身并正常生成掉落物，
  不影响枪口配件。已核对迁移前 `DetachCascade` / `DetachSingle`，撤回审查中曾临时加入的
  `NoDetachedDrop` 特殊行为（旧代码不存在该行为）。
- 武器箱掉落池继续由全部 89 个配件 id（含无独立物品的 `sks_integral_mag`）、4 个扩容弹匣与
  2 个工具派生，保留旧列表共 **95 项**；没有误缩成只含弹匣 / 工具的池。
- `WeaponItemSaveProvider` 改为恢复通用瞄具 / 战术设备控制器，保存 key 与物品 id 未改；
  地上 / 容器内武器的世界存档缺口仍属于 W5，未在本轮关闭。
- 临时 `GunFireDiagnosticPatch`（每发子弹写一条日志）在 W4 复核后删除；`TogetherGunTracker` 保留为
  正式适配层（`shotsPerFire` 交接 + 持枪 Body 读取）。
  **没有把 Together 接管装匣、开火发起者、主机权威 / 表现分离或传输收敛宣称为 W4 已完成**。

**验证证据（仅自动检查，不等同运行验收）**：
1. `CU_GAME_DIR="M:/SteamLibrary/steamapps/common/Casualties Unknown" dotnet build CUTarkovWeaponMod/CUTarkovWeaponMod.csproj -c Release`：
   Release **0 错误 / 0 警告**；构建目标会复制 DLL 到 M 盘游戏目录，但没有启动游戏。
2. `dotnet run --project CUTarkovWeaponMod/tests/CUTarkovWeaponMod.Tests/CUTarkovWeaponMod.Tests.csproj -c Release --no-restore`：
   **271 通过 / 0 失败**（含 89 条配件逐项数值、带电穿戴物、兼容 / 倍率 / 拆卸与注册结构断言）。
3. `CU_GAME_DIR="M:/SteamLibrary/steamapps/common/Casualties Unknown" dotnet run --project CUTarkovWeaponMod/tests/CUTarkovWeaponMod.Integration/CUTarkovWeaponMod.Integration.csproj -c Release --no-restore`：
   **16 通过 / 0 失败 / 1 按约定跳过**；56 / 56 个 Harmony 目标命中真实程序集。
   跳过的项目是无法通过 CLR 类型枚举验证的数据驱动原版 prefab id，仍需实机检查。

**实机验收清单（W3，尚未完成，需主机 + 客机日志）**：
1. 两端进入同一世界后执行 `weapondiag all`：确认 219 项各只注册一次、无警告或图标失败；
   再逐项生成 88 个已有配件 / 带电可穿戴物，检查世界图标、PPU、pivot 和碰撞体。
   `weapontest spawnall` 每次最多 20 项，分批执行；不可只用启动日志的静态物品数代替。
2. 每把枪用改枪面板测试合法 / 非法配件、槽位互斥和前提；重点检查 SKS 的 UAS / Tapco /
   WT0032 / MTU017 / 弹仓转换、M4 长枪管与护木、AXMC 的 TMB + TSM。
   卸 Tapco 应掉 M4 后托及前握把各一次；卸 AXMC 握把垫应生成握把垫且不影响枪口；
   卸 TMB 应同时卸 TSM。检查配件不重复、不丢失、不重复掉落。
3. 逐枪核对安装后合成图、无匣图和 PPU；逐个测试 6 个瞄具的倍率与切换、4 个战术设备的
   灯 / 激光与电量、4 个夜视 / 热成像的头盔限制和效果、2 个耳机的有电 / 无电听觉效果。
4. 单机及双端分别进行带配件开火：确认后坐、散布、伤害、火光 / 弹道偏移、消声音效与耐久变化，
   发射后 GunScript 字段和偏移恢复。关注重复开火、`currentMagId` 和偏移记录
   （W4 起 `GunFireDiagnosticPatch` 已删除，需用其它手段观察）。
5. 在身上武器改装并存档 / 读档，检查配件、当前匣型、供弹方式、容量、弹药、灯电量与贴图；
   同局断线重连也需检查。地上 / 容器武器与读档后容器重复掉落不属于本轮修复。
6. 客机安装 / 卸下 / 切换设备后，两端检查配件状态、视觉、电量、掉落与表现；主机不应播放
   只属于客机的提示 / 音效。检查两端 `BepInEx/LogOutput.log` 的补丁 / 反射 / 存档错误；
   旧日志里的配方、存档目录与 Together 错误不能作为当前 DLL 已修复的证据。
7. 若出现弹匣状态或双端重复执行等 W4 问题，记录现象与日志后进入 W4 修复，
   不用调整本测试的预期来掩盖问题。

**实机验证清单（W2 第二批，需双端日志）**：
1. 单机：42 个物品全部能生成、能穿戴；图标与身上贴图尺寸与 v2.1.0 一致
   （重点：fastvisor/fastvisor2 的面罩、6b47 等头盔、redut_t5 的大腿贴图、mk4a 的大臂贴图）。
2. 弹挂甲互斥：穿弹挂甲后不能再穿胸挂，反之亦然；MBSS 与其余 10 件行为一致。
3. 减伤与耐久：各护甲减伤比例不变；耐久归零的护甲（destroyAtZeroCondition=false）不再提供减伤；
   胸挂与背包衰减、rippable 不变。
4. Rys-T / 面罩的头部免疫（下颚脱位 45%、毁容 50%、失明 75% / 30%）不变；
   TK Fast MT 穿戴后库存拖拽不冻结（灯光组件已移除）。
5. 联机：客机穿戴/脱下护具，两端外观与减伤一致，主机屏幕不出现客机操作的表现。

**实机验证清单（W2 第一批，需双端日志）**：
1. 单机：`weapontest spawn` 生成全部 25 个迁移物品，图标尺寸与 v2.1.0 一致；食物食用次数、
   饱食/水分/心情/患病数值不变；背包容量、重量减免、rippable 与衰减不变；6lbt2670 只收医疗物品。
2. 联机：客机吃东西不掉线、不双重扣耐久；主机屏幕不出现客机的进食音效以外的异常表现（W4 前的既有行为）。
3. 战利池：食物与背包的世界掉落频率与 v2.1.0 一致（对比同种子容器产出）。
4. 读档：背包内容物与耐久、钥匙卡耐久正确恢复。


### W4 联机分层：代码与自动检查完成，实机验收待做（2026-12-08，未提交）

**实施前先修正计划里的三处事实**（按「先改计划文件再改代码」）：

1. 计划写「`Runtime/Compat/TogetherCompat` 收拢两处反射」。实际按职责拆成三个文件，没有单一
   `TogetherCompat`：`TogetherTransport`（唯一传输）、`TogetherItems`（物品网络标识）、
   `TogetherGunTracker`（tracker 交接与持枪 Body）。原 `Framework/TogetherMpTransport.cs` 已删除。
2. 计划写「在 Together 的 `LoadMag` 之后挂补丁（或在 `Body.CombineItems` 层）」。Together 的
   `LoadMag` 是 `Body_CombineItems_MultiplayerPatch` 的**私有方法**，无法直接挂；实际选
   `Body.CombineItems` 层的 Prefix（`HarmonyPriority(Priority.High)`，先于 Together 拦非法合并）
   + Postfix（Together 装上之后补状态）。
3. 计划写「开火效果按持枪 Body 计算」。实际读 Together `TrackerGunScript.body` 属性
   （`TogetherGunTracker.GetHolderBody`），读不到才回退 `PlayerCamera.main.body`。

**已落地的代码**

- 传输收敛：`Runtime/Compat/TogetherTransport` 是唯一传输；删除 CUCoreLib `MultiplayerApi`
  备用通道（**R5**）。注册重试上限 120 次（3 秒一次，放弃时写 Error，**R23**）；每发送者会话上限
  16，超出淘汰最旧并留日志（**R24**）。`WeaponMpSync` 的反射块改为转发 `TogetherItems`，
  服务器端配件安装 / 拆卸统一走 `SuppressorSystem`（删除死代码 `ServerMagState`，**R1**）。
- 回调角色：新增 `Core/Rules/InvocationRules`（纯逻辑）+ `Runtime/Invocation/Invocation`。
  三种角色（本机 / 权威 / 重放）都落地状态；表现只在 `Role.Local` 播放；世界物品创建与物品镜像
  销毁只在权威端；客户端发请求、权威端广播。
- 装卸配件：`AttachToGun` / `DetachCascade` / `DetachSingle` 改为角色感知单一路径。
  客户端不再提前 return（**R2**、**R7**：本地落地状态、上报真实电量与电池、级联不再跳过 M4）；
  主机代客机执行不再播 `combine` / `drop`；客户端不再本地销毁配件镜像（等主机销毁经 Together 同步）。
  `SuppressLocalInventoryDrop` 判定为死代码（Together 下恒为空操作）并删除。
- 全量状态：`fs` 补 `hm` / `rm`，`ClientFullState` 缺字段时保持原值（**R6**）；
  广播的 `mc` / `rm` 一律夹取。
- 装匣链路：新增 `Core/Rules/MagazineRules`（白名单 / 弹药盒 / SKS 弹仓 / 已装弹匣），
  `GunLoadMagPatch` / `GunUnloadMagPatch` / `WeaponMpSync` 与新补丁共用同一张表；
  新增 `Runtime/Compat/MagazineCombinePatch` 处理 Together 接管 `CombineItems`：
  非法装匣整个合并被拦，合法装匣在 Together 之后补 `magCapacity` / `currentMagId`、夹取弹量、
  刷新贴图，自定义音效只在本机操作者机器上播放。主机代客机装 / 卸匣用 `MagazinePresentation.Muted` 静音。
- 卸弹 / 退膛：退弹表现按「操作者是否本机」分离；拉栓退膛改为客户端上报 `re`、主机校验口径后
  `Utils.Create`（旧实现每台机器本地 `Instantiate`）。
- 地堡 / 守卫（**L9**）：读卡器在客户端改为 `ReportKeycardUse`（带门 id）请求主机；
  医疗包 / 装备箱 / 子弹箱掉落改为权威端 `ExecuteAuthoritative`，客户端发 `bu` 请求、
  收到 `bx` 广播后只标记并销毁建筑；`GuardLoadout` 掉落仅权威端。
- 开火：`FireEffectsPatch` 按持枪 Body 计算；`M4LongBarrelTriggerBlockPatch` 只拦本机玩家手里的枪
  （不再吞掉 Together 的重放、也不在重放机器上弹提示）。

**复核 W3 时发现并已修的问题**

- **B1（阻断）**：W3 抽取 `BuildFirePlan` 时漏掉「瞄准进度 → 散布倍率」，所有枪的开火散布回到基础值，
  准星却仍按瞄准倍率显示。已在 `ApplyFirePlan` 内、配件倍率之前恢复 `AimSystem.GetEffectiveSpreadMult`。
- **M2**：`GunFireDiagnosticPatch` 每发子弹写一条日志并做一次反射，已删除。
- **M3**：`AttachmentVisuals.Texture` 每次重建都读 PNG 新建 `Texture2D` 且从不销毁，已按 itemId 缓存。
- **m6**：`sks_a5_mag` 没有 `AttachmentDef`，`Occupies` 不认它占 Magazine 槽，弹匣槽互斥失效；已补。
- **M4 / M5（图标 PPU 回归）**：约 38 个配件的背包图标 PPU 从固定值（11 / 13.2 / 20 / 22.5 / 14）
  回落成 `WeaponIconSizing.ResolvePpu` 归一值，4 个 AKM 后托的世界图标从 11 变 14。
  已从 HEAD 的 81 个 `*ItemSystem.cs` 逐项提取 `Sprite.Create` 的 pixelsPerUnit，
  写进 `AttachmentDefs.LegacyIconPpu`（88 项）并在静态构造末尾统一写回注册图标与世界图标，
  覆盖各 `Add*` 辅助方法里的临时取值；静态测试逐项锁定这 88 个值。

**未关闭**

- 计划原文的「`Runtime/Compat/TogetherCompat`」「在 Together 的 `LoadMag` 之后挂补丁」已按上面三处修正。

**验证证据（仅自动检查，不等同运行验收）**

1. `dotnet build CUTarkovWeaponMod.csproj -c Release`：**0 错误 / 0 警告**。
2. 静态测试：**280 通过 / 0 失败**（新增 7 条角色 / 装匣规则用例、1 条 W4 架构断言、
   1 条 88 项图标 PPI 逐项回归）。

**实机验证清单（W4，尚未完成，需主机 + 客机日志）**

1. 传输：两端 `weapondiag mp` 确认 `TogetherTransport` 已注册、无 `Giving up` / 签名不匹配警告；
   Together 晚加载时是否在 6 分钟内注册成功。
2. 配件：客机装 / 卸配件（含手电电量、级联、M4 与 DVL-10 的先卸后装），两端状态一致、
   地上不多出配件、主机屏幕不出现客机的 `combine` / `drop` 音效；客机配件物品是否在主机销毁后
   正确消失（客户端本轮不本地销毁）。
3. 装匣 / 卸匣：客机装弹匣后两端 `magCapacity` / `currentMagId` / `roundsInMag` 一致；
   错误口径弹匣、弹药盒、SKS 弹仓未卸时是否被拦；卸匣只生成一个正确弹匣；主机不播客机的装卸匣音效。
4. 退弹 / 退膛：客机退弹与拉栓退膛，子弹只出现一次且口径正确；主机不替客机出声。
5. 地堡：客机刷蓝 / 红卡、打开医疗包 / 装备箱 / 子弹箱，掉落只在主机生成一次、两端都能看到；
   客机不会因本地建筑销毁而重复上报。
6. 守卫：客机击杀守卫，掉落只在主机生成一次；若守卫 `Die()` 在客机执行并因不生成而空引用，
   需要单独处理（本轮按「只在权威端掉落」实现，未验证客机是否空引用）。
7. 开火：远端玩家的连发枪口抖动与加长枪管拦截按持枪 Body 生效；重放机器上不出现
   「需先安装护木」提示；瞄准 / 腰射散布与准星一致。
8. 全量状态：后加入 / 断线重连的客户端能拿到 `hasMag` / `roundsInMag` 与配件电量。

**状态：W4 代码完成，自动检查通过；联机语义未实机验证，不宣称 W4 完成。**

**W4 收尾：审计剩余小项（2026-12-08）**

- m7：删除 `SuppressorSystem` 里 6 个已无引用的效果常量（真实值在 `AttachmentDefs`）与
  `AttachmentVisuals.Sound`（无调用者）；`docs/GAMEPLAY_AUDIT.md` 的 G9 随之关闭。
- m8：`GetBurstGunAngleDelta` 只是 `CalculateBurstGunAngleDelta` 的单行包装，已合并。
- m9：`AttachmentOpticController.IsZoomed` 补括号（`_definition != null && (… || _mode > 0)`）；
  `_mode > 0` 只在 `Attach` 成功后出现，可达状态下行为不变。
- m10：`WeaponDefinitionRegistrar.ResolveFrequency` 的启动期 O(n²)（219 × 219 次分类比较）
  改为注册前一次快照；分类权重只依赖静态表，与注册顺序无关。
- m11：`WeaponItemSaveProvider` 的 hhs1 专用控制器恢复块删除，改由「变倍瞄具」通用循环覆盖；
  `AttachmentValueTests` 一处双重否定断言改为 `Check.True`。
- 头盔兼容：`gpnvg18` / `pvs31a` 的 `CompatibleHelmets` 不含 `6b47` **与 v2 的有效门控一致，不改**。
  v2 里 `NightVisionController.IsCompatibleHelmetId` 用 `HighEndNvgHelmetIds`（不含 `6b47`）拦
  `Body.WearWearable`；各 `*ItemSystem` 内含 `6b47` 的 `IsCompatibleHelmet` 是同一方法的另一个
  Prefix，两个 Prefix 必须同时放行，因此 v2 实际同样不兼容。

### W5 存档补齐：代码完成，实机验收待做（2026-12-09，未提交）

**先修正计划里的两处事实**（按「先改计划文件再改代码」）：

1. 计划原文写「世界里的枪：用 CUCoreLib 的世界存档 provider 保存地上 / 容器里枪的配件与匣型」，
   验收写「地上放一把改装过的枪，存档读档后配件仍在；同一个容器读档后不再重复掉落」。
   反编译确认原版 `SaveSystem.SaveGame` 只存身上的物品，存档只发生在 `SaveAndExit`（换层），
   读档时世界整张重新随机生成；CUCoreLib 的世界 provider 只存自定义建筑的位置 / 血量。
   地上 / 容器里的枪读档后不存在，「同一个容器」也不存在，这两条验收在原版语义下没有对应物。
   用户决定：**不新增「跨层保留地面枪」机制**（会改变平衡，且新世界地形随机），
   改为收口存档 + 掉落记录，并把上面两条验收按实际语义改写。
2. 计划原文写「掉落记录改为存进世界状态」。实际落地为 `Runtime/Simulation/WorldDropLedger`：
   每张新世界开始生成（`WorldGeneration.InstantiateWorld`）时换一个世界序号，标记写在掉落点对象
   自己身上（`WorldDropMark`），序号不同即视为未掷过；记录只在本世界内有效，读档后的新世界重新掷骰。

**已落地的代码**

- 存档 key：`SaveRegistry.RegisterItemProvider("cutarkovweapon.item.v3", ...)`；旧 key 不再注册，
  旧档由 CUCoreLib 记一条 unknown provider 警告后跳过，不报错。
- `WeaponItemSaveProvider` 改为全量 schema：`currentMagId` / `attachments` / `noBattery` 与四个设备电量
  即使为空也写入，Restore 整体覆盖（清空再填）。关闭审计 **R22**（增量字段不写 + 不清空 → 读档残留已拆配件）；
  **R20**（旧 v1 档缺 `feedType` / `magCapacity` 丢子弹）随旧档不再读取一并关闭。
- 掉落记录：删除 `CustomSpawnPatch` 的 `_processedContainers` / `_processedMedcrates` 两个实例 id 静态集合、
  `MaxProcessedInstanceTrack` 上限与死代码 `MedcrateCalls` / `MedcrateSkippedDup`；
  `Container.Awake` / `CorpseScript.Start` / `Item.Start` 三个钩子改用 `WorldDropLedger.TryMark`。
- 不注册 `IWorldSaveProvider`：没有可持久化的世界物品状态，注册空 provider 只会多一条无意义的存档段。

**验证证据（仅自动检查，不等同运行验收）**

1. `dotnet build CUTarkovWeaponMod.csproj -c Release`：**0 错误 / 0 警告**。
2. `dotnet run --project tests/CUTarkovWeaponMod.Tests/CUTarkovWeaponMod.Tests.csproj -c Release --no-restore`：
   **281 通过 / 0 失败**（新增 1 条 W5 断言：key / 全量 schema / 世界掉落记录 / 不注册世界 provider）。
3. `CU_GAME_DIR=... dotnet run --project tests/CUTarkovWeaponMod.Integration/... -c Release --no-restore`：
   **16 通过 / 0 失败 / 1 按约定跳过**；Harmony 目标 57 / 57 命中（新增 `WorldGeneration.InstantiateWorld`）。

**实机验证清单（W5，尚未完成，需主机 + 客机日志）**

1. 身上的枪：装满配件 + 非默认弹匣 + 设备电量后存档（换层）再读档，确认配件、当前匣型、
   供弹方式、容量、弹药、电量与贴图全部恢复；把配件全部拆下再存档 / 读档，确认不会凭空回来。
2. 旧档：用 v2.1 存档读档，确认只有 `Skipping unknown item save provider 'cutarkovweapon.runtime'`
   一类警告，没有异常；身上的枪退回默认状态但可正常游玩。
3. 掉落：同一张世界里同一尸体 / 崩溃舱弹匣不重复掷骰；读档进入新世界后额外掉落重新掷骰
   （钥匙卡 1%×3、崩溃舱弹匣 62%），与原版世界物品重新随机一致。
4. 联机：主机与客机各自读档后世界掉落只在权威端生成一次，两端日志无新增存档 / 掉落警告；
   `WorldDropMark` 是挂在容器 / 尸体 / 物品上的普通 MonoBehaviour（无 `[Saveable]`、不参与物品网络标识），
   需确认两端日志里没有因多出这个组件产生的新警告。

**状态：W5 代码完成，自动检查通过；存档与联机语义未实机验证，不宣称 W5 完成。**

### W6 收尾：死代码清理与版本定版（2026-12-09，未提交）

**清理口径（用户决定）**：没有用的都算旧代码。普查方式：去注释后按类型名统计全库引用，
再逐条核对引用位置；带 `[HarmonyPatch]` 特性的类由 `PatchAllIsolated` 自动挂载，
即使没有任何 C# 引用也在运行，一律保留；`Core/Net48Polyfills.cs`（`IsExternalInit`）是编译器 polyfill，保留。

- 删除 `Framework/GunPrefabCleanup.cs`：`RemoveInheritedLaser` 全库零调用方（手枪继承的原版激光子物体
  清理能力本来就从未接线，删除不改变现有表现）。
- 删除 `WeaponMpSync` 的 `LastFullStateJson` / `LastFullStateSent`（审计 **R17**：只声明与 `Clear()`）；
  `FullStateBroadcasted` 实际在读写，保留。
- `Core/WeaponLootMath.ResolveSpawnFrequency` 此前只在测试里被引用（生产路径走 `LootTuning.ResolveFrequency`）。
  没有删除，改为接回 `LootTuning.ResolveFrequency` 末尾：`Mathf.Clamp` 对 NaN 不生效（比较全为 false 原样返回），
  而 CUCoreLib 的 `ValidateSpawnFrequency` 拒绝 NaN / Infinity；有限值行为不变。
- **L13**：`BunkerTileDamagePatch.DamageMultiplier` 由 `0.95f` 改为 `0.25f`（用户决定按设计意图取值）。
- **G8**：护木前提提示与 `HandguardSlotIds` 同源（标记 + 统一文案），安装 / 隐藏判定不变。
- 版本号升 **3.0.0**：csproj `<Version>`、`Plugin.ModVersion`、静态测试断言、`make_release.ps1` 默认值；
  README 头部与依赖说明（v3 起不再硬依赖医疗 mod）、ITEMS.md 头部（数值来源已迁移到 `Core/Defs`）同步。
- 客机起始钥匙卡保持现状（用户确认客机不需要）。

**验证证据（仅自动检查，不等同运行验收）**

1. `dotnet build CUTarkovWeaponMod.csproj -c Release`：**0 错误 / 0 警告**。
2. 静态回归：**281 通过 / 0 失败**。
3. 集成测试：**16 通过 / 0 失败 / 1 按约定跳过**；Harmony 目标 57 / 57 命中。

**状态：W6 代码与文档完成；W4 / W5 的实机验收仍未做，不宣称 v3.0.0 已实机验证。**

## 七、风险

| 风险 | 应对 |
|---|---|
| 数值提取遗漏（约 200 个物品，大部分数值在方法体里） | 只读子代理按批提取，每个物品一条核对测试；物品表推断值一律不用 |
| 配件组合多，规则表与现在的硬编码不等价 | 每把枪选典型组合，核对汇总倍率；兼容规则逐个函数迁移并保留原函数的测试用例 |
| CUCoreLib 1.1 表达不了某些物品（例如需要 `TemplateItemId` 的模板） | 在本文件记录，保留最小的补丁并测试；不强行迁移 |
| Together 接管 `CombineItems` 的修复依赖 Together 内部实现 | 补丁目标只在 `TogetherCompat` 解析，版本不匹配时跳过并在启动报告里写明 |
| 联机行为无法静态验证 | W2、W4、W5 各需要一份双端日志；拿到日志前不进入下一步的联机部分 |
| 与医疗 mod 并行开发 | W1 之后两个 mod 不再共享代码；医疗 mod 的 R5 与武器 mod 的改动互不阻塞 |

---

## 附录 A：数值差异（迁移时补全）

迁移每一批时，在这里记录「物品表 / 注释」与「代码实际值」不一致的项，以代码为准。已知一例：

| 物品 | 物品表 | 代码（采用） |
|---|---|---|
| 6b45 | 重量 0.1、价值 10 | 重量 4.4、价值 64、识别 5（`6B45ItemSystem.cs:37-41`） |

W2 第一批提取时确认的注释 / 文案与代码不一致（**未修正行为，只记录**）：

| 项 | 注释 / 文案 | 代码实际值 |
|---|---|---|
| crackers | 文件头注释「+1.2 心情」 | `body.happiness += 0.5f`（Lang 文案也是 +0.5） |
| 9 个背包（daypack / berkut / scavpack / mysteryranch2day / pilgrim / ssoattack2 / lk3f / partizan / readypack） | 文件头注释「wearableHitDurabilityLossMultiplier = 5~8，受击时快速损耗」 | `wearableHitDurabilityLossMultiplier = 0f`；5~8 是 `RippableAmount` |
| 6lbt2670 | `CustomSpawnPatch.cs:118` 注释「cap=14.0」 | `ContainerCapacity = 10.0f`（14.2 是 6sh118） |
| 6lbt2670 | 注册成功日志「decays over time」 | `EnsureRegisteredInItemTable` 不写衰减；衰减只在 `ConfigureSpawnedItem` 写（迁移后用 `RegisterDecay=false` 保留该差异） |
| bluearea_keycard | Lang 文案「可使用 20 次」 | 读卡器每次扣 `0.02f`，满耐久 50 次 |
| 糖水配方 | `RecipePatch.cs:372` 注释「Postfix 手动减 10%」 | 没有对应扣减代码，只有 `destroyItem = false` |
| 弹挂甲减伤注释 | 多处注释写「减伤 50% / 68% / 80%」「胸部 57% / 腹部 45%」 | 以 `WearableArmor` 代码值为准：mbss 1.0、6b45 1.2371、ttsk/avste/lv119 1.8653 等；MK4A 注释提到的 `Mk4aArmorPatch` 在仓库里不存在 |
| ttsk / avste / lv119 重量注释 | 行内注释写 4.2u / 5.2u / 5.4u | 代码值 3.5f / 4.8f / 4.8f |
| PACA 衰减 | 有 `DecayRatePerSecond = 1/18000` 字段 | 注册与生成都不写衰减，迁移后保持不衰减 |
| 6b516 下腹贴图 | 存在 `TryLoadDownIcon()` 与 6b516_down.png | 没有任何调用点；实际生效的是 1x1 透明占位图，迁移后沿用占位图 |
| 头盔 / 面罩图标 PPU | 手写 8.5 | 旧链路里归一化结果被 8.5 覆盖，故以 8.5 为准（`WearableDef.IconPpu`） |
| 弹匣 / 子弹图标 PPU | 手写 14 / 19 / 20 / 26.7 / 32 / 35 | 实际生效是 WeaponAssets 归一化 PPU（无 RegisterWithCUCoreLib 覆盖），迁移后沿用归一化 |
| box_55645fmj 图标文件名 | id 是 55645fmj | 文件名是 `boxof54539fmj.png`（旧代码与物品表一致的拼写，保留） |
| 图标 PPU | 各 ItemSystem 手写 `Sprite.Create(..., 6f/7f/14f/16f/18f)` | 实际生效的是 `WeaponAssets.GetIcon` 的归一化 PPU（`WeaponCUCoreLibMode.ResolveIcon` 优先），只有背包穿戴图用 7 PPU |

| gpnvg18 / pvs31a 头盔兼容 | 各 `*ItemSystem` 的 `CompatibleHelmets` 含 `6b47` | 有效门控是 `NightVisionController` 的 `HighEndNvgHelmetIds`（不含 `6b47`）；两个 Prefix 必须同时放行，以代码为准 |
| 变倍瞄具档位文案 | `AttachmentOpticController.GetModeLabel()` 按 id 硬编码 1x / 3x / 4x / 6x / 8x | `pm2` 的 `ZoomFactors` 是 `{1, 4.5, 9, 12}`（FOV 系数，不是倍率），与文案不对应；v2 同样如此，本轮只记录、不改表现 |
