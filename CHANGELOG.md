# 更新日志 / Changelog

本文记录 1.0.0 至 1.0.25 的版本更新。日期采用北京时间（UTC+08:00）。

## 1.0.25 — 2027-01-01

**中文**

- 开启 `HideTime` 后，隐藏 AstraTerra 星盘的当地时间和世界时间，以及观测书、`.stars sightings` 和记录成功提示中的时分。保留观测日期、角度以及 `.stars debug` 的纬度和恒星时角。
- 开启 `HideCoordinates` 后，隐藏 Extra Info 传送器提示中的目的地坐标。
- 修复时间过滤误删 Vintage Fireworks 的现实服务器时间、定时演出状态和演出时长的问题。
- 更新回归测试，适配 Carry On 2.0.0 正式版和 SLSS 1.0.45，增加上述信息显示检查。

**English**

- With `HideTime` enabled, hide local and world clocks on the AstraTerra astrolabe and exact times in journals, `.stars sightings` and observation confirmations. Keep observation dates and angles, plus latitude and sidereal angle in `.stars debug`.
- With `HideCoordinates` enabled, hide translocator destination coordinates in Extra Info tooltips.
- Restore the real-world server clock, scheduled show status and show durations in Vintage Fireworks when time restrictions are active.
- Update regression checks for the Carry On 2.0.0 release and SLSS 1.0.45 and cover the new display rules.

## 1.0.24 — 2026-12-30

**中文**
- Rustic Cookery 的烤盘交互和煎肉音效改为适配 Better Bonfires 的围石篝火，移除对 SLSS 旧围石篝火的补丁。
- 地面物品堆首次转移失败时清理空堆，同步手持栏并保护已有堆。
- Butchering 1.14.3 的完整尸体放回地面后可用小刀野外屠宰。沿用野外掉落倍率，产物掉在地上。
- 为 Shipwright 1.5.1 的 Faering 补齐 Carry On 搬运行为，修正船用板条箱缺少空槽、换箱后沿用旧内容及批量存入被冲刺键拦截的问题。

**English**
- Moved Rustic Cookery roasting dish interactions and searing sounds from the retired SLSS stone firepit to the Better Bonfires stone-ring firepit.
- Clean up failed ground storage transfers, resync the active slot and protect existing piles.
- Allow field harvesting of intact Butchering 1.14.3 carcasses placed back on the ground. The configured field yield applies and the items drop at the carcass.
- Enable Carry On for Shipwright 1.5.1's Faering. Restore missing empty crate slots, refresh contents after replacing a crate and allow bulk deposits when Ctrl also triggers sprint.

## 1.0.23 — 2026-12-28

**中文**
- 移除纸图航点导航条、坐标输入补丁及其单独配置。请使用 Immersive Maps API 的 `.imma` 和服务端 `HideCoordinates`。通用信息限制继续生效。

**English**
- Removed the paper map navigation strip, coordinate input patches and their dedicated setting. Use `.imma` and the server’s `HideCoordinates` in Immersive Maps API. General information restrictions remain in effect.

## 1.0.22 — 2026-12-28

**中文**
- 修复 VintageCanvas 在世界切换或区块重载后执行排队贴图更新时，使用失效图集索引导致客户端崩溃的问题。穿戴斗篷的渲染也会跳过无效的旧图集 mipmap 请求。

**English**
- Fixed a client crash when VintageCanvas runs queued painting texture updates after a world or chunk reload and the atlas position has become stale. Cape rendering also skips invalid mipmap requests for old atlases.

## 1.0.21 — 2026-12-27

**中文**
- 移植 1.23 的动物过度拥挤繁殖限制。附近动物密度超过默认阈值时暂停受孕，并使用短冷却重新检查。服务端判定，兼容原版繁殖行为及 Genelib 坐骑繁殖。

**English**
- Backported the 1.23 overcrowding limit for animal breeding. Conception pauses when nearby animal density exceeds the default thresholds, then retries after a short cooldown. The check runs on the server and supports vanilla breeding and Genelib mounts.

## 1.0.20 — 2026-12-27

**中文**
- 修复原版多人游戏中其他玩家跨区块后，模型和名称标签可能同时消失的问题。玩家刚加载就跨过区块边界时，客户端会正确移除旧区块中的玩家引用，避免卸载旧区块时误删仍在附近的玩家。玩家正常离开时仍按原版流程卸载。

**English**
- Fixed a vanilla multiplayer bug that could make another player and their name tag disappear together. When a player crosses a chunk boundary just after loading, the client now removes the old chunk’s reference to that player. Unloading the old chunk no longer despawns the nearby player. Normal despawning is unchanged.

## 1.0.19 — 2026-12-26

**中文**
- 修复 Wild Farming Fork 移除海草掉落后，Valley of Ashes 1.5.2 无法写入植物残渣的问题。与 Long-term food 共用时保留海草段，并按 Ashes 的配置掉落残渣。
- 修复单 DLL 版 Komet 的设置页和 HUD 中文字体，保留分程序集版本的兼容逻辑。
- 修复 Commercially 0.1.1 在模型缓存尚未创建时退出世界的空引用异常。
- 移除 BodyPhys 旧档迁移功能。保留已有存档和备份，不影响 Seraph Leveling 与 SLSS 的技能效果面板。

**English**
- Fixed Valley of Ashes 1.5.2 failing to add plant debris after Wild Farming Fork removed the seaweed drop list. Long-term food keeps its seaweed sections and uses the debris quantity from Ashes.
- Restored Chinese fonts in the options menu and HUD of single-DLL Komet builds while retaining support for split assemblies.
- Fixed a null reference when Commercially 0.1.1 shuts down without having created its mesh cache.
- Removed legacy BodyPhys save migration. Existing saves, backups and the Seraph Leveling / SLSS skill panel are unaffected.

## 1.0.18 — 2026-12-20

**中文**
- 修复 Catch Livestock 拦截 Jaunt 马具拆卸操作的问题。右键和独立捕捉键都会跳过 Equus 成年马，幼马和其他动物沿用原捕捉规则。
- 恢复 Jaunt 3.4.0 骑乘体力界面的鼠标穿透和体力百分比显示，保留新版的射线检测与路径跟随图标。
- Cottage Industry 晾晒架现在能产出 Rustic Cookery 的烟熏大肉和整条烟熏鱼，保留大肉剩余份数、鱼种和生长阶段。新增对 Primitive Survival 禽肉、腌制禽肉、鱼片和四种捆扎肉的烟熏支持，每捆产出四份。已有的 Butchering 烟熏配方优先。
- 旧存档中只有“已烟熏”标记的肉，放回晾晒架再取下即可转换为对应成品。蛇肉和蟹肉没有专属烟熏成品，继续使用原有标记和保鲜加成。

**English**
- Fixed Catch Livestock blocking saddle and gear removal in Jaunt. Both right-click and the catch hotkey now skip adult Equus horses. Foals and other animals keep their original capture rules.
- Restored mouse input passthrough and stamina percentages on Jaunt 3.4.0’s riding HUD while keeping the new ray casting and path following icons.
- Cottage Industry drying racks now produce Rustic Cookery smoked slabs and whole smoked fish, preserving remaining portions, fish species and growth stages. Racks also support Primitive Survival smoked poultry, cured poultry, fish fillets and all four meat bundles. Each bundle yields four portions. Existing Butchering recipes take priority.
- To convert meat marked as smoked in older saves, hang it on the rack and take it down again. Snake and crab meat have no dedicated smoked variants and keep the original label and shelf life bonus.

## 1.0.17 — 2026-12-20

**中文**
- 新增 Flowerbeds 与 Seasonal Flowers 的蜜源兼容。服务端开启 `OnlyBloomsAsBeeFood` 后，蜂箱会根据花坛位置和各花种的花期，只将正在开花的季节性植物计入蜜源。其他蜜源不受影响，关闭该设置时沿用 Flowerbeds 的原始计数。

**English**
- Added compatibility between Flowerbeds and Seasonal Flowers. When the server enables `OnlyBloomsAsBeeFood`, beehives count seasonal plants in flowerbeds only when their species is in bloom at the bed’s location. Other bee food is unaffected. With the setting off, Flowerbeds keeps its original count.

## 1.0.16 — 2026-12-20

**中文**
- 移植 Vintage Story 1.23.0-pre.4 的修复。服务端加载区块并切换方块变体时同步更新方块实体的引用，防止雕刻方块在融雪后偶尔隐形。游戏已有此修复时自动跳过。
- 服务端加载区块时，自动校正原版雕刻方块和微方块遗留的覆雪状态错配，保留材质和形状。
- 管理员玩家可执行 `/vsscpmod chiselrefresh`，重发当前维度半径 16 格内已加载的雕刻数据。缺少材质或形状的方块会跳过。

**English**
- Backported the Vintage Story 1.23.0-pre.4 fix for chiseled blocks occasionally becoming invisible after snow melts. The server keeps block entity references in sync when exchanging block variants during chunk loading. The patch skips games that already include the fix.
- The server now corrects stale snow cover on vanilla chiseled blocks and microblocks as chunks load, preserving materials and shapes.
- Administrators in game can run `/vsscpmod chiselrefresh` to resend loaded chiseled blocks and microblocks within 16 blocks in their current dimension. Blocks missing materials or shapes are skipped.

## 1.0.15 — 2026-12-18

**中文**
- 移植 Offline No Spoil 的 FoodShelves 3.x 柜体渲染修复，解决首次同步后缓存空网格、恢复柜门或抽屉以及冰或水的动画时柜体不可见的问题。
- 启用 Offline No Spoil 时，客户端将两处修复交给它处理，避免重复安装补丁。

**English**
- Ported the FoodShelves 3.x cabinet rendering fixes from Offline No Spoil. Cabinets now recover from empty mesh caches after initial sync and remain visible when door, drawer, ice or water animations resume.
- When Offline No Spoil is enabled, the client leaves both fixes to that mod to avoid duplicate patches.

## 1.0.14 — 2026-12-18

**中文**
- 修复 Scaffolding 1.4.1 在内存优化模式下整块或部分透明的问题。客户端在首次加载和重载模型时保留脚手架框架、顶板和底座，沿用原有木制和竹制材质。

**English**
- Fixed Scaffolding 1.4.1 blocks becoming fully or partly invisible in Optimize RAM mode. The client keeps the frame, deck and base models available after loading or reloading shapes, preserving the original wood and bamboo textures.

## 1.0.13 — 2026-12-18

**中文**
- 修复已清理的犁绳可能随地图区域重新加载而恢复的问题。`/vsscpmod horseplowcleanup` 现在同时清理运行中的犁绳和区域存档记录，并分别显示数量。
- 升级后请在受影响的世界重新执行一次命令并正常保存。此后该世界加载其他区域时会自动清理残留犁绳，重新启用 Horse Plow 时暂停清理。

**English**
- Fixed removed draft ropes reappearing when map regions reload. `/vsscpmod horseplowcleanup` now removes live ropes and saved region records and reports each count separately.
- Run the command once per affected world after updating and save normally. The world will then remove leftover draft ropes as other regions load. Cleanup pauses while Horse Plow is enabled.

## 1.0.12 — 2026-12-18

**中文**
- 修复 `/vsscpmod horseplowcleanup` 在犁实体已经消失时漏掉拉伸犁绳的问题。命令现在会检查已加载的绳索和布料，按挂点和物理参数识别 Horse Plow 1.1.2 遗留的主绳和副绳，并报告检查数量。

**English**
- Fixed `/vsscpmod horseplowcleanup` missing stretched draft ropes after the plow entity disappeared. The command now recognizes Horse Plow 1.1.2 primary and secondary ropes by their anchors and physics settings and reports how many loaded rope and cloth objects it checked.

## 1.0.11 — 2026-12-17

**中文**
- 添加 `/vsscpmod horseplowcleanup` 管理员命令，用于清理已卸载 Horse Plow 后，当前加载区域遗留的犁实体、关联绳索及无效掉落物。

**English**
- Added the administrator command `/vsscpmod horseplowcleanup` to remove legacy plow entities, linked ropes and invalid dropped items from currently loaded areas after Horse Plow has been removed.

## 1.0.10 — 2026-12-17

**中文**
- 修复 Carry On 搬运 Stone Quarry 石板时被普通挖掘保护拦截的问题，并补充完整的中英文错误语言键。
- Stone Quarry 完成采石后直接在有支撑的空位放置石板。空间、权限或实体占用不满足时保留原岩，不生成石板掉落物。

**English**
- Fixed Stone Quarry slabs being blocked by the normal mining guard when Carry On tried to pick them up, and added complete Chinese and English error translations.
- Completed quarry cuts now place the slab directly in a supported open position. The original rock remains intact when space, permissions or entity clearance are unavailable, with no slab item drop.

## 1.0.9 — 2026-12-17

**中文**
- 移除铁链捆绑和拖运石板功能，取消地形碰撞和草地选取时的额外实体搜索。旧存档的拖运石板仍可双手空手按 Shift＋右键放置并收回材料。
- Stone Quarry 石板保持为地面方块，可用 Carry On 搬运并保留方块实体内容。普通挖掘不能破坏石板。移除 vsscpmod 对石板的背包栏、减速、数量和动作限制，搬运惩罚沿用 Carry On 配置。

**English**
- Removed slab binding and dragging, including the extra entity searches during terrain collisions and grass selection. Shift + right-click an existing load with both hands empty to place it and recover its materials.
- Stone Quarry slabs stay as placed blocks and can be picked up with Carry On, preserving their block-entity contents. Normal mining cannot break them. Removed vsscpmod backpack-slot, speed, quantity and action limits for slabs. Carry On's own penalties remain in effect.

## 1.0.8 — 2026-12-15

**中文**
- 修复 QP 手刨默认模式与显示不一致的问题。手刨和高级缩放仪按实际改动计数，加料失败时保留原体素。没有改动时不播放刨削音效、不消耗耐久，保留上次撤销记录。
- 首次设置关门直接使用目标形状。更新门状态时由服务端读取复制内容，缺少形状或尚未设好关门状态时提示玩家。联动选择按工具槽隔离，修正数量上限和清空时重复发包的问题。

**English**
- The QP hand planer now uses the displayed default mode. Hand planers and mega pantographs count successful edits and preserve existing voxels when an addition fails. Unchanged strokes skip sound and wear and preserve the previous undo.
- Creating a closed door uses the target shape. The server reads the copied shape for state updates and tells players when a copy or closed state is missing. Door selections are separate for each slot, respect the part limit and send a single reset when cleared.

## 1.0.7 — 2026-12-14

**中文**
- 修复 Jaunt 3.3.1 处理坐骑受伤时可能导致客户端闪退或服务端断开玩家连接的空引用异常。
- 检查 `isMountArmor` 时跳过空槽、缺失物品定义或属性的装备。后续有效护甲仍按 Jaunt 原有规则减伤、消耗耐久并同步槽位。

**English**
- Fixed a null reference in Jaunt 3.3.1 that could crash the client or cause the server to disconnect a player when a mount took damage.
- Jaunt now skips empty slots and equipment with missing collectible definitions or attributes when checking `isMountArmor`. Valid armor in later slots still reduces damage, loses durability and updates the correct slot.

## 1.0.6 — 2026-12-13

**中文**
- 修复新版 SLSS 直接调用 `BuildFunctionMetrics` 时“技能效果”面板可能缺少 Seraph Leveling 数据的问题。继续支持旧版 `FunctionMetrics` 接口。

**English**
- Restored Seraph Leveling data in the Skill effects panel for newer SLSS builds that call `BuildFunctionMetrics` directly. Older builds using `FunctionMetrics` remain supported.

## 1.0.5 — 2026-12-09

**中文**
- 马、马辕和手推车挂接后共用地形碰撞箱。任一部位遇阻时整车一起停下，保持挂接，障碍移除后可继续行驶。
- 挂车时检查马后方是否有足够空间。解挂后恢复马原有的碰撞箱。

**English**
- A hitched horse, shafts and cart now share a collision box. An obstacle anywhere along the assembly stops them together. They stay hitched and can move again once the path clears.
- Hitching now checks for clearance behind the horse. Unhitching restores the horse’s original collision box.

## 1.0.4 — 2026-12-02

**中文**
- 新增可制作的马辕。装到 Equus 成年马的马毯位后，可牵引 Cartwright’s Caravan 的宽车或窄车。马辕模型由 KitamuraEri 制作。
- 支持拖动车把挂车，解挂后马辕留在马上。生存手册新增《马拉手推车》，介绍制作、安装、挂车和解挂步骤。

**English**
- Added craftable carriage shafts for the blanket slot of adult Equus horses. Horses can pull both wide and slim handcarts from Cartwright’s Caravan. KitamuraEri created the shaft model.
- Players can drag a cart by its handles to hitch it. The shafts stay on the horse when the cart is unhitched. A new survival handbook guide covers crafting, fitting, hitching and unhitching.

## 1.0.3 — 2026-11-29

**中文**
- Rustic Cookery 烤盘可在围石篝火或石烤炉的烹饪空间煎肉。
- 可用副手夹钳操作烤盘，按配方加入配菜和炖液，再把烤盘移入预热石烤炉的烘焙空间完成烹饪。

**English**
- Rustic Cookery roasting dishes can now sear meat in the cooking slot of a stone firepit or stone bake oven.
- Use tongs in the off hand to work the dish, add the vegetables and braising liquid called for by the recipe, then finish cooking in the baking slot of a preheated stone oven.

## 1.0.2 — 2026-11-23

**中文**
- 修复“技能效果”面板在鼠标指针位于面板外时仍响应滚轮的问题。现在只有可见内容区和滚动条响应滚轮。
- 移除 QP 手刨兼容补丁。

**English**
- Fixed unintended scrolling in the Skill effects panel. The mouse wheel now scrolls the panel only when the pointer is over its visible content or scrollbar.
- Removed the QP hand planer compatibility patch.

## 1.0.1 — 2026-11-21

**中文**
- 修复 Immersive Fibercraft 的细绳配方兼容问题。启动时直接禁用原版细绳配方，省去对全部合成配方的扫描。
- 同时启用 Long-term Food 时，也会禁用涉及纸莎草纤维和藻类的相关细绳配方，并从手册的制作来源中隐藏这些配方。
- 移除手册索引、搜索缓存和详情页补丁。该改动在 1.0.0 之后的提交 [`09d7995`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/09d7995a731592415d22552827dbe19cdb1a0ac3) 中完成。

**English**
- Fixed twine recipe compatibility with Immersive Fibercraft. A targeted patch disables the vanilla twine recipe and avoids scanning every grid recipe at startup.
- When Long-term Food is also enabled, the affected papyrus fiber and algae recipes for twine are disabled and hidden from the handbook’s crafting sources.
- Removed patches for handbook indexing, search caching and detail pages in the intervening commit [`09d7995`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/09d7995a731592415d22552827dbe19cdb1a0ac3).

## 1.0.0 — 2026-11-20

**中文**
- 首个版本。修复 RKN 制作数量、物品消耗和异常耐久问题，兼容 Toolsmith 工具柄配方。
- 保护 Logging 与 Carry On 搬运的树干库存，提供搬运解锁指令。为石板增加负重和存放限制、铁链牵引及车船装卸功能。
- 围栏连接变化时保留加固和锁定数据，兼容 Fields of Salt 岩石连接。修复玩家网格、披风、车船光照与投影问题。
- 新增 Seraph Leveling 与 SLSS 的“技能效果”面板，支持迁移旧 BodyPhys 营养数据。管理员可配置时间、坐标、调试信息和查询指令的显示限制。
- 改进手册搜索与详情页、创意分类滚动和 Jaunt 骑乘界面。修复 Komet 快捷键、中文字体及与 Primitive Survival 同时启用时的启动问题。
- 修复 Billposting 张贴与取下、VintageCanvas 绘画与纹理、Envelopes 戒指预览、Candela 火把和 QP 手刨问题。补充披风、From Golden Combs 蜂箱、海草、硫酸铬、派及 Long-term Food 兼容。

**English**
- Initial release. Fixed RKN crafting counts, item consumption and durability errors. Added support for Toolsmith tool handle recipes.
- Protected log inventories when using Logging with Carry On and added a command to release stuck logs. Added slab weight and storage limits, chain dragging and loading on carts and boats.
- Preserved reinforcement and locks when fences reconnect. Added support for Fields of Salt rock connections and fixed player meshes, capes, vehicle lighting and shadows.
- Added the Skill effects panel for Seraph Leveling with SLSS and migration of legacy BodyPhys nutrition data. Administrators can restrict time, coordinates, debug information and query commands.
- Improved handbook search and detail pages, creative tab scrolling and the Jaunt riding HUD. Fixed Komet hotkeys, Chinese fonts and startup issues with Primitive Survival.
- Fixed Billposting placement and removal, VintageCanvas painting and textures, Envelopes ring previews, Candela torches and the QP hand planer. Added compatibility for capes, From Golden Combs hives, seaweed, chromium sulfate, pies and Long-term Food.

<details>
<summary>版本提交记录 / Version commits (UTC+08:00)</summary>

- 1.0.8 — 2026-12-15 02:41:13 · [版本记录 / Version history](https://github.com/vscn-studio/Seraph-Civilization-Patches/commits/main/modinfo.json)
- 1.0.7 — 2026-12-14 23:08:13 · [`5b93a96`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/5b93a969608d26010668ee43d46d3ffa729ecb54)
- 1.0.6 — 2026-12-13 17:28:54 · [`5df1ad4`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/5df1ad40e4c189eb92889e449c57a75bf47f3d13)
- 1.0.5 — 2026-12-09 00:31:39 · [`0b93d8b`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/0b93d8b7233a0a21ca19726ec079f76fb47b924f)
- 1.0.4 — 2026-12-02 19:19:09 · [`e71de2c`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/e71de2c697c438982368f2899a84cd4ff89b8129)
- 1.0.3 — 2026-11-29 01:09:34 · [`d65f269`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/d65f2699eeff63877f2393596bc4afb2e9deeb97)
- 1.0.2 — 2026-11-23 17:46:35 · [`5b70acc`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/5b70acc42e4ade3b9dd64a82c9a45ec058725d78)
- 1.0.1 — 2026-11-21 03:11:50 · [`ca5860e`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/ca5860e5b428ea638f0829ed6904657db76836ce)
- 1.0.0 — 2026-11-20 17:23:54 · [`a4a6aa3`](https://github.com/vscn-studio/Seraph-Civilization-Patches/commit/a4a6aa38d4358254be9824974100f37f61f0ce32)

</details>
