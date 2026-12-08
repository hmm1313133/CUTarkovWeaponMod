# CUTarkovWeaponMod 玩法逻辑审查报告

**分支**：`refactor/v2.1.0-cucorelib1.1`
**范围**：`Framework/` 245 个生产 `.cs`、`Lang/*.json`、`Integration/`、`Plugin.cs`、`Core/WeaponItemSpec.cs`
**方法**：三个只读子代理分块审查（枪械/配件/瞄准、物品/战利/配方/地堡、多人/存档/运行时控制器），主代理交叉核实关键行与游戏反编译源码。**全程只读，未做实机验证**。

**结果**：共 **50 条**可静态判定的逻辑问题 —— Critical 6 / High 13 / Medium 31。

> 本文件是 v2.1.0 轮次的审查记录。v3 重构（分支 `rewrite/v3`）已关闭其中 R1 / R2 / R3 / R5 / R6 / R7 / R23 / R24 / L9（W4）、
> R20 / R22（W5）、L13 / G8 / R17（本轮）；其余 A 档项已在 v2.1.0 轮次修复，B 档仍需双端实机日志。
另有 1 处量纲疑点经反编译源码核实为「注释误判」，见下文「已核实的外部事实」。

---

## 处理原则

| 档位 | 判据 | 处理 |
|---|---|---|
| A. 纯逻辑 / 数据 / 注释 | 静态可确证、修复不改变联机或 Unity 运行时语义 | **本轮修复**（`fix-a` / `fix-b` / `fix-c` / `fix-d` 四个并行子代理） |
| B. 联机时序 / 双端 / 生命周期 | 涉及 `WeaponMpSync`、`TogetherMpTransport`、消息协议、Harmony 安装顺序、ContentReload | **只登记，需实机日志**。医疗 v0.5.0 的 `docs/AUDIT_2026-11-28.md` 第三节对同类问题也是「本轮未改、需下一轮实机日志」 |
| C. 需产品决策 | 目标数值 / 存档兼容策略需用户拍板 | **只登记，不改代码**，最多统一注释 |

> 本轮修复严格限定在上述 A 档；B/C 档条目列在文末「不修项清单」，避免在没有双端日志的情况下猜改联机语义。

---

## 已核实的外部事实（推翻一条审查结论）

`Item.condition` 是 **0~1**，不是 0~100。证据：反编译
`Assembly-CSharp/Item.cs:21` `public float condition = 1f;`、`:202` `condition = Mathf.Clamp01(condition);`
`:80` `Mathf.FloorToInt(condition * 100f)` 显示为百分比。

因此：
- `WeaponRepairKitItemSystem.cs:180` 的 `>= 1f` 满耐久判定与 `SetCondition(1f)` 修满是**正确**的；
- `JamChancePatch.cs:55-57,126-127` 的 `if (condition > 1f) condition *= 0.01f;` 是**永不触发的死代码**，
  「实测 60 耐久几乎全卡，怀疑 condition 实为 0~100」是误判；
- 「60 耐久几乎全卡」的真因是 `JamChanceFinalPatch.Postfix` 覆写（见 G1），不是量纲。

---

## v3 W4 关闭状态（2026-12-08，代码层关闭，联机语义仍需实机日志）

| # | 结论 |
|---|---|
| R1 | **已关闭（代码）**：`ServerMagState` 等死代码删除；服务器端配件安装 / 拆卸统一走 `SuppressorSystem.AttachToGun` / `DetachCascade` |
| R2 | **已关闭（代码）**：客户端不再提前 return，装 / 卸走角色感知单一路径；`SuppressLocalInventoryDrop`（Together 下恒为空操作）删除 |
| R3 | **已关闭（代码）**：装匣校验收拢到 `Core/Rules/MagazineRules`，`Body.CombineItems` 层补丁在 Together 接管后补状态与校验 |
| R4 | 已在 v2.1.0 修（统一 `!IsHost && !IsServer`） |
| R5 | **已关闭（代码）**：只保留 Together 命名消息一条传输，删除 CUCoreLib 备用通道 |
| R6 | **已关闭（代码）**：`fs` 补 `hm` / `rm`，客户端缺字段时保持原值 |
| R7 | **已关闭（代码）**：客户端卸配件本地落地状态并上报真实电量 / 电池 |
| R23 | **已关闭（代码）**：注册重试 120 次（≈6 分钟），放弃时写 Error |
| R24 | **已关闭（代码）**：每发送者会话上限 16，淘汰最旧并留日志 |
| L9 | **已关闭（代码）**：读卡器 / 医疗包 / 装备箱 / 子弹箱 / 守卫掉落改为权威端执行，客户端发请求 |

以上全部**未做实机双端验证**；W4 的实机验证清单见 `docs/REWRITE_PLAN_V3.md`。

---

## Critical（6）

| # | 文件:行号 | 问题 | 处理 |
|---|---|---|---|
| R1 | `Framework/WeaponMpSync.cs:777-787` | `HandleServerMessage` 缺 `case "ci"` / `case "mg"`；`ServerConsumeItem`/`ServerMagState`/`ReportConsumeItem` 全是死代码，CHANGELOG 宣称的「地上多一个弹匣」修复没接线 | **B：需实机双端日志** |
| R2 | `Framework/SuppressorSystem.cs:1606` | 方法顶层全局提前 return，使后面 170 行本地安装逻辑不可达；`SuppressLocalInventoryDrop`（全库唯一调用点，`:1756`）永不执行 → 客户端装配件后地上多一个配件 | **B：需实机双端日志**（红线，本轮不碰） |
| R3 | `Framework/GunMagPatch.cs:2655-2660` | 注释声称调用 `SuppressLocalInventoryDrop`，实际没有这句代码；客户端装弹匣只发 `lm` | **B：需实机双端日志**（与 R1/R2 同根因） |
| R4 | `Framework/WeaponCacheBunker.cs:633/702/821` | `!IsHost` 把专用服务器（`IsServer=true, IsHost=false`）当客户端，服务器开箱不掉战利品并自报消息 | **A：fix-c**（统一 `!IsHost && !IsServer`） |
| R5 | `Framework/WeaponMpSync.cs:213-232` + `TogetherMpTransport.cs:59-71` | `IsTogetherInstalled` 只在 Awake 判一次；Together 晚加载时注册 legacy handler，之后收发改走未 `Register()` 的 Together 通道且永不重试 → 多人同步静默全灭 | **B：需实机日志** |
| G1 | `Framework/JamChancePatch.cs:119-136` | `Priority.Last` Postfix 无 `InFire` 判断，无条件覆写 Prefix 结果 → 每发子弹 3 次卡壳判定，实际概率 `1-(1-p)^3` | **A：fix-a** |

## High（13）

| # | 文件:行号 | 问题 | 处理 |
|---|---|---|---|
| R6 | `Framework/WeaponMpSync.cs:335-350` vs `:1200-1244` | 30s 全量 `fs` 漏 `hm`/`rm`，晚加入客户端拿不到 `hasMag`/`roundsInMag` | **B：需实机** |
| R7 | `Framework/SuppressorSystem.cs:1929-1937` | 客户端卸配件提前 return，电量以 0 上报、本地不移除 `attachmentIds` | **B：需实机** |
| R8 | `NightVisionController.cs:612`、`Gpnvg18/Pvs14/Pvs31aItemSystem.cs:200`、`ArmoredRigWearPatch.cs:32` | 同 R4 的 `!IsHost`，专用服务器跳过全部装备兼容检查 | **A：fix-c** |
| R9 | `Framework/WeaponRepairKitItemSystem.cs:164` | `body != PlayerCamera.main?.body` 跨体守卫静默丢弃，联机维修套件完全无效 | **A：fix-c** |
| R10 | `Framework/CaliberPatch.cs:230/236` | 退弹在 legacy KrokMP 下仍只用 `IsHost`，专用服务器落到客户端分支造幽灵子弹 | **A：fix-c** |
| R11 | `Framework/ModOptionKeybindHelper.cs:30-34` + 5 个 `TryRegister()` | `Settings.settings` 未就绪时注册被永久标记完成，5 个键位改键不持久化 | **A：fix-d** |
| R12 | `Framework/Tep300Controller.cs:204-208` | `LateUpdate` Postfix 每帧 `SetFloat("Volume", vol + offset)` 读自己上帧写的值 → 音量发散、摘下不恢复 | **A：fix-a** |
| G2 | `Lang/zh_CN.json:243-257` | 8 条前握把开镜时间中文描述仍是重平衡前旧值（约 2 倍），与 `EN.json` / `AimSystem.cs:160-167` 三方冲突 | **A：fix-a** |
| G3 | `Framework/GunVisualComposer.cs:1633-1645` | 画布边界用未缩放尺寸，`:1742-1745` 绘制却乘 `Scale`(1.5) → 放大合成的枪贴图被裁 | **A：fix-a** |
| G7 | `Framework/JamChancePatch.cs:56-57` vs `WeaponRepairKitItemSystem.cs:180` | 量纲假设矛盾（见上）→ 已核实为 JamChance 死代码 + 注释误判 | **A：fix-a**（删死代码、修正注释） |
| L1 | `WeaponCacheBunker.cs:215-232`、`BlueAreaBunker.cs:49-64`、`RedAreaBunker.cs:41-57` | `Register()` 幂等守卫在「部分子项成功后异常」时整体复位，重试把早期条目重复注册；`Plugin.cs` 与 `OnItemsSetup` 各调一次放大了问题 | **A：fix-c**（改按子项幂等） |
| L2 | `Framework/RecipeSpritePatch.cs:191-197, 258-268` | `GetFallbackSprite` 丢弃参数、返回任意缓存图标，`??` 短路让正确的 `GetBaseGameSprite` 兜底永远不可达 | **A：fix-b** |
| L3 | `Framework/RecipeSpritePatch.cs:27-107` | 三个结果集合漏 `cookednoodles`/`tkfastmt`/`leatherman`/`avste`/`ttsk` 5 个配方产物 → 合成 UI `resultSprite` 回落 `Resources.Load` 空引用 | **A：fix-b** |

## Medium（31）

| # | 文件:行号 | 问题 | 处理 |
|---|---|---|---|
| R13 | `Plugin.cs` `RegisterKeybinds()` | 漏 `ScopeZoomKeybindPatch.Tick()`，倍率键在 `LoadSettings` 之后才注册 | **A：fix-d** |
| R14 | `Framework/ModOptionSaveRestorePatch.cs:24-30` | `PersistedOptionIds` 缺 `cutarkovweapon.scopezoomkey` | **A：fix-d** |
| R15 | `Framework/ModOptionSaveRestorePatch.cs:40-41` | `_restored` 在 try 前置位，一次失败永久禁用恢复 | **A：fix-d** |
| R16 | `Framework/ModOptionLocaleInjector.cs:18-28,30-38,54` | 缺 scopezoom 翻译；`_injected` 永不随语言切换重置 | **A：fix-d** |
| R17 | `Framework/WeaponMpSync.cs:278,282,284` | 三个「全量广播去重」字段只声明与 Clear，从未读写 | 登记（低优先，未修） |
| R18 | `Framework/NightVisionController.cs:44,294-306,552-557` | `_origsSaved` 不复位、`Shutdown()` 无调用者，静态状态跨局残留 | **A：fix-c** |
| R19 | `Framework/NightVisionController.cs:309` vs `:150-156` | `ApplyNvgProfile()` 只在开启时调用，换 NVG 不刷新视觉档位 | **A：fix-c** |
| R20 | `Integration/WeaponItemSaveProvider.cs:56-59,157-189` | `GetVersion()=>1` 未随 schema 增长，旧 v1 档缺 `feedType`/`magCapacity` 时丢子弹 | **已关闭（W5）**：存档 key 换成 `cutarkovweapon.item.v3`，旧 v1 档不再被读取；新 key 的 payload 全量写入 `feedType` / `magCapacity` |
| R21 | `Integration/WeaponItemSaveProvider.cs:120-126` | 反射找不到 `ConfigureCustomItem` 时静默跳过、无日志 | **A：fix-d** |
| R22 | `Integration/WeaponItemSaveProvider.cs:68-71,91-94` vs `:205,265-275` | 增量字段为空时不写入，`Restore` 也不清空 → 读档残留已拆配件 | **已关闭（W5）**：v3 schema 全量写入空值，`Restore` 先清空再填 |
| R23 | `Framework/TogetherMpTransport.cs:69,157-158` | 只有 5 次注册尝试，之后永不重试 | **B：需实机** |
| R24 | `Framework/TogetherMpTransport.cs:209` | 会话缓存满 4 个后静默丢弃新会话，无 ack 无日志 | **B：需实机** |
| G4 | `Framework/AimCrosshair.cs:66-70` | 归一化分母 0.8f 与 `GetCurrentSpread` 量纲不符（实际上限 0.42），`MaxGap=40` 永远达不到 | **A：fix-a** |
| G5 | `Framework/SuppressorSystem.cs:2359` | 注释「未瞄准×2.5 / 瞄准满×1.0」与 `AimSystem` 实际 2.0~5.5 / 0.50~0.70 不符 | **A：fix-a**（仅注释） |
| G6 | `Framework/Hhs1ZoomUiPatch.cs:17,60,266,334,429-434` | 渐隐硬编码 1 秒，`ShowHint(seconds)` 参数形同虚设 | **A：fix-a** |
| G8 | `Framework/SuppressorSystem.cs:1132-1147` + `WeaponItemRegistration.cs:149-161` | 护木前提提示只列 3 个，实际 `HandguardSlotIds` 放行 12 个 | **A：fix-a**（改文案） |
| G9 | `Framework/SuppressorSystem.cs`（旧 :33） | `SuppressorSpreadMult=1.00f` no-op 但注释仍写「精准度 -5%」 | **已关闭**：常量与注释已随 W3 数据化删除，真实值在 `Core/Defs/AttachmentDefs` |
| G10 | `Framework/Hhs1ZoomUiPatch.cs:296` | `ShowHint` 占用 `_ammoShowUntil`，拦截提示期间「检查弹匣」按钮被误锁 | **A：fix-a** |
| G11 | `Framework/AimSystem.cs:212-213,304-305` | 缓存满 256 整体 `Clear()` 清空正在瞄准的枪进度 | **A：fix-a** |
| G12 | `Framework/GunMagPatch.cs:2617-2618,2724` + `AA12ItemSystem.cs:22,71` | 装/卸弹匣补丁对 `feedType` 守卫口径相反，注释与实现矛盾 | **B：需实机**（供弹方式判定） |
| G13 | `Framework/AimSystem.cs:216-217` + `AimMovementPatch.cs:21-22,30-31` | 瞄准键位永久缓存、改键后不失效 | **A：fix-a** |
| L4 | `Framework/LootTuning.cs:46-50,63-72,177-178` vs `VanillaBlockPatch.cs:76` | `cookednoodles` 同时被「仅合成/隐藏」与「注入食物池」处理，稀释其余食物约 9% | **A：fix-b** |
| L5 | `Framework/WeaponCacheBunker.cs:872-905` | `EnsureBulletproofSteelRegistered()` 两条失败路径把 `_tileRegistered` 永久置 true | **A：fix-c** |
| L6 | `Framework/CustomSpawnPatch.cs:161-173` | `CustomMagIds` 缺 3 个非隐藏弹匣 `sks_a5_mag`/`vss_mag`/`aa12_mag`，世界中永远刷不出 | **A：fix-b** |
| L7 | `Framework/WeaponCacheBunker.cs:59-162` | `WeaponPartIds` 漏 `m4longbarrel`/`pdc`/`sks_integral_mag`；`pdc` 是 8 个光学瞄具的前提 → 玩家永远装不上 | **A：fix-c** |
| L8 | `BlueAreaBunker.cs:345` vs `BlueAreaKeycardItemSystem.cs:17` | 蓝卡扣 5%/次，描述承诺 2%/次（50 次） | **A：fix-c** |
| L9 | `BlueAreaBunker.cs:324-390`、`RedAreaBunker.cs:304-456` | 蓝/红区刷卡器与掉落组件缺武器室已有的主机门控/上报 → 联机重复掉落 | **B：需实机** |
| L10 | `Integration/WeaponCUCoreLibMode.cs:346-355` | `cheapplate`/`advancedplate` 在同一 else-if 链里各出现两次，后一组永久不可达 | **A：fix-b** |
| L11 | `Framework/LootTuning.cs:327-357` | 旧版 CUCoreLib 的 `int` 回退 `>=0.5f?1:0` 把 <0.5 小数频率全压成 0，且仍置 `PoolInjectionAvailable=true` | **A：fix-b** |
| L12 | `Framework/RecipePatch.cs:48-74,320-411,637-703` | 配方追加无重入防护（同文件液体/i18n 注入都有守卫）→ 重复进入产生重复配方 | **A：fix-b** |
| L13 | `Framework/WeaponCacheBunker.cs:970-976` + `Plugin.cs:278` | 防弹钢减伤 `0.95f` 与两处注释「承受 25% / 降低 75%」矛盾 | **已关闭（用户决定）**：按设计意图取 `0.25f`（承受 25% 伤害 / 减免 75%），常量与三处注释已同步 |

---

## 已确认「无 bug」的部分（正面核对，避免误报）

三个子代理用脚本做了集合一致性核对，以下差集均为 **0**，未发现可静态判定的问题：

- `Core/WeaponItemSpec.cs` 219 个 id / 219 唯一；`ConfigureWeaponItem` 210 个分支（1 `if` + 209 `else if`）→ 219 唯一 id，**0 重复 / 0 遗漏 / 0 多余**；
- `WeaponItemRegistryPatch.Postfix` 的 `EnsureRegisteredInItemTable` 210 次调用 → 219 唯一 id，**0 差集**；
- 全部 `IsXxxRequest` 均为 `request.ItemKey.Equals(本类.ItemKey, OrdinalIgnoreCase)`，无 `Contains`/`StartsWith` 吞并；
- `LootTuning.Backpacks/Food/NvgAndHeadsets/Melee/Excluded` 与 `WeaponItems` 对应 `Kind` / `SpawnFrequency=0f` 集合**双向差集均为 0**；
- `LegacyWeight` 72 个分组 id 无重复、全部在 219 表内。

> 这解释了为什么本轮问题集中在「局部集合漏项」「幂等」「权威判定」「补丁时序」，而不是 id 分发链本身。

---

## 不修项清单（必须实机日志 / 需产品决策）

### B 档：必须实机双端日志才能动（13 项）
R1 / R2 / R3（同一根因：物品复制链 `ci`/`mg`/`ReportConsumeItem`/`SuppressLocalInventoryDrop` 未接线）、
R5（`IsTogetherInstalled` 一次判定）、R6（`fs` 漏字段）、R7（卸配件电量）、
R23 / R24（Together 注册重试与会话缓存）、G12（AA-12 `feedType` 装/卸口径）、
L9（蓝/红区多人门控）、以及审查报告里单列的「静态存疑」：
`TogetherMpTransport.ReceiveServer` 的 `ScavPlayer.body` 是 field 还是 property、
`AllClientIdsExceptHost` 在专用服务器的实际内容、`Server_SendToClients` 反射取到哪个重载、
`RegisterCustomServerReceiver` 重复注册、`CaliberPatch` 上报失败回退、`SoundPlayPatch` 是否复用 AudioSource。

### C 档：需产品决策（3 项，全部已关闭）
R20 / R22 随 W5 关闭（换新存档 key `cutarkovweapon.item.v3`，旧档不再读取，payload 全量写入、读档整体覆盖）；
L13 由用户决定按设计意图取 `0.25f`（承受 25% 伤害）。

### 低优先、未修（已关闭）
R17：`WeaponMpSync` 的 `LastFullStateJson` / `LastFullStateSent` 只声明与 `Clear()`、无读写，已删除；
审计原文说的第三个字段 `FullStateBroadcasted` 实际在读写（去重判定），保留。

---

## 验证边界

本轮全部为**静态分析 + `dotnet build` 编译 + 静态回归测试**。以下无法验证，需实机日志：
Harmony 补丁实际安装/执行顺序、`Item.SetupItems` 两个 Postfix 的先后、
`ContentReload` 热重载重放、联机双端往返与去重、UI 观感与图标尺寸、掉落真实 roll、
存档读档兼容、`No item icon was found` 是否归零。

参照 `docs/REGISTRATION_TIMING_AUDIT.md` §5 的回退判据与 `CHANGELOG.md` v2.1.0 的
「必须实机确认」清单一起执行。

**现在可以主动采集这些日志**：进入世界后在游戏内控制台输入 `weapondiag`
（或 `weapondiag multiplayer` / `weapondiag icons` 等子命令），会触发只读自检，
把结构化结果打到 BepInEx 日志并落盘 `weapondiag_<组>_<时间戳>.txt` 到插件 DLL 同目录；
子命令与上面「不修项清单」各条的对应关系见 `README.md` 控制台命令章节。
这样 B 档联机问题不再需要靠偶然出现的日志碰运气，可以定点触发、定点取证。

更进一步：`weapontest` 会**主动触发**那些必须靠玩家动作才会跑到的代码——
`spawn` / `spawnall` 生成自定义物品（配置器全链路）、`sync` 发一条 `t=bb` 测试消息、
`attach` 调 `SuppressLocalInventoryDrop` / `ReportAttachInstall`、`save` 跑
`Capture` + `Restore`、`keybinds` 重试 5 个键位、`bunkers` 二次 `Register()`。
R1/R2/R3（物品复制链死链）、R5/R23（Together 晚加载 / 通道重试）、L1（地堡幂等）等
现在可以定点复现，不必再靠玩家手动操作碰运气。**该指令有副作用**（生成物品、
发同步消息），必须在测试世界 / 测试存档里用；用法见 `README.md` 控制台命令章节。

---

## 本轮修复执行结果（四个并行子代理 + 主代理收尾）

**改动面**：34 个生产文件，`+369 / −144`；另有 `docs/GAMEPLAY_AUDIT.md`、
`tests/CUTarkovWeaponMod.Integration/`（4 个文件）与 `tests/README.md`。
**合并后统一复跑**（并行子代理各自编译时看到的是混合工作树，以主代理复跑为准）：

| 验证 | 结果 |
|---|---|
| `dotnet build CUTarkovWeaponMod.csproj -c Release` | **0 Error / 284 Warning**（既有 nullable，`Core/` 零告警） |
| `dotnet run --project tests/CUTarkovWeaponMod.Tests -c Release` | **30 passed / 0 failed（ALL GREEN）** |
| `dotnet run --project tests/CUTarkovWeaponMod.Integration -c Release` | **13 passed / 0 failed / 1 skipped** |
| `git diff --check` | clean |

**红线核对**：`Framework/SuppressorSystem.cs` 的 diff hunk 仅落在 1127 / 1138 / 2356 / 3339，
**1580–1770 的联机控制流一个字节未动**；`Plugin.cs` 只加了 1 行
（`RegisterKeybinds()` 补 `ScopeZoomKeybindPatch.Tick()`）；`Lang/zh_CN.json` 仅 8 条数值改动。

**主代理补修 3 处**：
1. `Plugin.cs:278` 安装注释「只承受 25%」→ 与 `DamageMultiplier = 0.95f` 一致（L13 只剩常量待产品决策）；
2. `Framework/Tep300Controller.cs` 的 `SoundCutoff` 段与 R12 的 Volume 是**同一种逐帧累乘** bug
   （每帧读自己上帧写的值再乘 `CutoffPowered`，逐步压向 50 且摘下不恢复），按同一思路缓存
   `_baseCutoff` / `_cutoffAdjusted` 并在摘下时恢复 —— 这是审查清单未点名、由 fix-a 发现后补修的同源问题；
3. `tests/README.md` 里「当前 1 条 FAIL」的过时段落改为「已修复（红灯→全绿）」。

**部分修复 / 仍登记**：
- **G8（已关闭）**：`GetForegripMissingPrereq` 改为只返回标记 `SuppressorSystem.AnyHandguardPrereq`
  （不再枚举 3 个代表 ID），`GunsmithPanel.GetMissingReasonText` 命中标记时统一显示
  「需先安装任一改装护木」（新增 `wm.gunsmith.reason.need_any_handguard` 中英文案）；
  安装 / 隐藏判定不变（缺前提仍非空），只是提示与 `HandguardSlotIds` 同源。
- **R17（已关闭）**：删除 `LastFullStateJson` / `LastFullStateSent` 两个死字段及其 `Clear()`。
- **L13（已关闭）**：`DamageMultiplier` 由 `0.95f` 改为 `0.25f`（用户决定），常量与三处注释已同步。
- **G4**：`AimCrosshair` 分母取 `0.42f` 是 `HipFireSpreadMap` 上限近似值；
  `GetCurrentSpread` 还会乘 `GetEffectiveSpreadMult`，个别配件可能略超并被 `Clamp01` 夹到 MaxGap，属预期。
- **L3**：`cookednoodles` / `leatherman` 补进 `CustomArmorIds` 后在 `equipment/` 目录找不到自定义 PNG，
  会回退 `GetBaseGameSprite` 的通用 `riflemagazine` 图标；不再空引用，但图标不精确，需实机确认可接受。

**fix 子代理报告的实机待确认点**（键位持久化重试、倍率键改键重启、`RestoreAfterLoad` 瞬时失败重试、
EN↔中文切换文案刷新、`ConfigureCustomItem` 找不到时的 warning、专用服务器地堡/退弹/NVG 权威、
地堡双次 `Register()` 不重复、防弹钢贴图缺失后重试、新补 3 个弹匣/3 个配件能刷出、
蓝卡 50 次、换局 NVG 环境光不残留、热换 NVG 视觉档位刷新、配方二次进入不翻倍、
旧版 CUCoreLib int 回退概率 roll、两个插板删重复分支后正常）——全部并入 `CHANGELOG.md`
v2.1.0 的「必须实机确认」清单，静态验证不能替代。

---

## 实机回归（2026-11-29）：第 51 条 Critical

用户实机反馈 + 三份日志（`weapondiag_all` / `weapontest_all` / `LogOutput.log`）
暴露一条静态审查与启动报告都漏掉的 Critical：

| 项 | 内容 |
|---|---|
| 现象 | 枪械拿在手上像普通物品、不能装弹匣、改装/检查弹匣按钮不显示、拖弹匣到枪上直接消失 |
| 证据 | 日志 `Bulk injected 261 items.`；`weapondiag` 显示 `tryGetItemInfo=219` 但无内容校验 |
| 根因 | Awake 的 `WeaponRegistrar` 注册 219 个最小 `CustomItemInfo`；CUCoreLib `ItemRegistryPatches.InjectItems`（`Item.SetupItems` Postfix）把它们写进 `Item.GlobalItems`，使 219 个 `EnsureRegisteredInItemTable()` 的 `ContainsKey` 守卫全部空转；`Item.Stats => GetItem(id)` 拿到空壳 ItemInfo |
| 影响 | 全部 219 个自定义物品的 `useAction` / `tags=gun` / `usableWithLMB` / `autoAttack` / `category` 丢失，玩法整体失效 |
| 修复 | `WeaponItemRegistryPatch.Postfix` 先 `Item.GlobalItems.Remove(武器 id)` 清壳，再由 `EnsureRegistered*` 重建完整 ItemInfo，`OnItemsSetup` 用 `replaceExisting=true` 写回完整 `CustomItemInfo` |
| 验证 | `weapondiag items` 新增内容校验（`withUseAction` / `withGunTag` / `usableWithLMB` / `sample.akm.*`）；静态规则锁定强制刷新 |

**为什么之前没发现**：50 条静态审查查的是「代码是否这样写」，启动报告
`WeaponDiagnostics.issues=0` 与 `weapondiag` 的 `tryGetItemInfo=219` 都只证明
「条目存在」，不证明「条目内容正确」。这正是「程序集契约 ≠ 运行时功能」的具体表现：
`Item.Stats` 是运行时动态属性，静态无法验证它返回的对象字段。

**仍需实机复验**：重新部署后跑 `weapondiag items`，确认
`globalItems.withUseAction≈219`、`sample.akm.useAction` 非 `NULL`、
`sample.akm.tags` 含 `gun`；再跑 `weapontest spawn` 手动装弹匣确认按钮出现、
拖拽不再吞掉弹匣。

---

## 第二轮实机（2026-11-29 18:02）：两条「非 bug」现象与测试补强

`weapondiag items` 确认第 51 条修复生效（`sample.akm.useAction=Use`、
`tags=cangetwet,gun`、`usableWithLMB=True`、`failures=0`），用户反馈能装弹匣。

| 现象 | 判定 | 依据 |
|---|---|---|
| 装弹匣后无法上弹/开枪 | **非 bug**：控制台生成的弹匣按设计为空 | 各 `*MagItemSystem` 的 `ammo.rounds = 0` + 注释「世界生成时由 `SpawnCustomItemAt` 随机装弹」；日志 `[HHS-1] Check mag: 空.`、`Unloaded ... rounds=0`；需子弹物品 `55645fmj` 走 `AmmoScript.LoadRound()` |
| 装弹匣后物品栏图标不变 | **非 bug**：物品栏用静态 icon | 确实有 `akm_magout.png` / `akm.png`，`AKMItemSystem` 设到 `gun.normalSpriteNoMag` / `normalSprite`；`GunScript.cs:268` 按 `hasMag` 切换的是世界/手上 `SpriteRenderer.sprite`，物品栏槽位图标来自 `ItemRegistry` 静态注册 |

**测试指令补强**（非玩法改动）：`weapontest` 新增 `ammo`（生成枪 + 预装满弹匣 +
2 种子弹）与只读 `gun`（导出 `GunScript` 的 `hasMag` / `roundsInMag` /
`feedType` / `normalSprite*` / `spriteRenderer`），`all` 一并执行。
复验流程：`weapontest ammo` → 拖满弹匣上枪 → `weapontest gun`
（期望 `hasMag=True` / `roundsInMag>0`）→ 左键开枪。

---

## 第三轮：日志残留项（无需实机日志，静态可判定）

用户确认单机全流程正常，不再需要单机日志；联机 R1/R2/R3/R5/R6/R7/R23/R24 仍待双端日志。
本轮收敛 4 项日志残留，零玩法语义改动：

| # | 项 | 判定 | 修复 |
|---|---|---|---|
| 52 | 两个插板 `icon is null` | 真缺口：`equipment/advancedplate.png` / `cheapplate.png` 存在但 `IconFile=""` | 补相对路径，219 条 spec 全非空 |
| 53 | 10 个 `box_*` 图标走 base prefab 兜底 | 路径正确、PNG 合法、`weapondiag` 实测 `assetLoader.loaded=217`；根因是 `itemTypeMap` 未命中（共用 `AmmoBoxItemSystem`）就跳过官方 AssetLoader | 补兜底：未命中时仍按 `spec.IconFile` 调 `WeaponAssets.GetIcon` |
| 54 | `Ignored duplicate mod option 'cutarkovweapon.gunhotkey_checkammo'` | 真 bug：`ModOptionKeybindHelper` 每次 Tick 无条件 `ModOptionsRegistry.Register`，Awake 时 Settings 未就绪会重试 | `_officialRegistered` 集合保证官方注册只做一次 |
| 55 | `weapondiag localize` 报 10 个未翻译 key | **误报**：8 个前握把用 `foregrip_*`、`b10mb19`/`wasr` 用 `handguard_*`，显示名由各 ItemSystem 的 `DisplayName` 提供，本来正确 | 检查改为 `id` → `foregrip_id` → `handguard_id` 回退，新增 `aliasKeyHits` |

新增静态规则 `cleanup:` 锁定四点。仍建议实机跑一次 `weapondiag icons` + `localize`
确认 `assetLoader.failed=0` / `name.untranslated=0`，但不阻塞后续工作。

---

## 第 56 条 Critical（联机）：客机无法进入世界

用户主客机双端日志 +「卸载 WeaponMod 后客机即可进入」的对照实验确认。
双端 WeaponMod **零 Error / 零 Warning**（`61 patches 0 failed`、`219/219 图标`），
不是崩溃，是 worldgen / body 状态冲突。

| 项 | 内容 |
|---|---|
| 现象 | 客机连上并完成 worldgen（主机收到 `FinishedWorldgen`），但卡在 `WorldMP.cs:601-610` 的 `FinishWorldGeneration` 等待循环，服务器每 0.5s 重发 `BodyTeleportPacket NB`（241 次 / 60s），最终被主机超时踢线 |
| 证据 | 双端日志固定时钟偏移 +37.7s；客机 `LootPool injected 28` vs 主机 `4`；客机 `Registered 219 items` ×2 vs 主机 ×1；`VanillaBlock` 销毁 32 次 vs 13 次；`[KeycardGrant]` 精确落在 `WorldPlacePlayer` → `[join] world clear` → `Finished worldgen` 之间 |
| 根因 | `WeaponExecution.IsClientOnly` 没覆盖三条 worldgen 钩子：`KeycardStartGrantPatch`（客户端造 3 张钥匙卡 + AutoPickUpItem）、`OnItemsSetup()`（客户端重跑 219 次频率/模板/结构注册）、`ItemStartBlockPatch`（客户端销毁世界物品） |
| 修复 | 三处加 `IsClientOnly` 守卫；客机保留 `ItemRegistry.Register` 图标 + `LocaleRegistry` 名称查表，跳过频率/模板/结构重复注册；单机与主机行为不变 |
| 验证 | 静态规则 `mp:` 锁定；实机判据见 `CHANGELOG.md` |

**仍需实机复验**：重新部署双端，确认客机 `Finished worldgen` 后不再有
`BodyTeleportPacket NB`、能进世界；双端 `LootPool injected` 都回到 `4`；
单机新开一局仍拿到 3 张钥匙卡。

**已知取舍（用户已确认接受）**：纯客户端拿不到起始钥匙卡——客机本来就不需要这三张卡，
保持现状，不再改由主机发放或经 `WeaponMpSync` 下发。
