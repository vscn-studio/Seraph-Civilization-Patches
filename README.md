# Seraph Civilization Patches

[English](README_en.md) · [更新日志](CHANGELOG.md) · [许可](LICENSE)

为 Vintage Story 炽天使文明整合包修复模组之间的交互问题，涵盖制作、搬运、骑乘、烹饪和渲染。服务器还可以统一管理玩家看到的时间、坐标和调试信息。

## 安装

**版本 1.0.25** · 模组 ID `vsscpmod` · Vintage Story **1.22.3+**

1. 将 `vsscpmod_1.0.25.zip` 放入游戏数据目录的 `Mods` 文件夹，无需解压。更新时移除旧版本。
2. 多人游戏中，服务端和所有客户端都要安装同一版本。安装或更新后，重启游戏和服务器。
3. 各项兼容补丁随对应模组启用。无需安装下表中的全部模组。

**服主请注意**　默认隐藏精确时间、坐标和部分调试信息。若希望所有玩家照常查看，请在[服务端配置](#server-configuration)中将 `InformationRestrictionsEnabled` 设为 `false`，再执行 `/vsscpmod info reload`。

[兼容功能](#compatibility) · [玩家指南](#player-guide) · [指令](#commands) · [服务端配置](#server-configuration) · [旧存档维护](#older-saves)

<a name="compatibility"></a>

## 兼容功能

### 制作、建筑与搬运

| 模组或功能 | 改动 |
| --- | --- |
| RKN Generic Crafting、Toolsmith | 修正制作数量、物品消耗和异常耐久，兼容工具柄配方。 |
| Logging、Carry On | 搬运树干时保留内部物品。双手被锁定时可用指令放下树干。 |
| Stone Quarry、Carry On | 采石完成后将石板放在有支撑的空位。空间或权限不足、实体占位时保留原岩。搬运石板时保留方块实体内容。 |
| 车船货位 | 检查连续货位，支持石板装卸和旧存档石板回收。 |
| 地面堆放 | 新建物品堆转移失败时清理空堆，并同步手持物品。 |
| Shipwright、Carry On | 补齐 Faering 的搬运交互。船上板条箱按实际容量保留空格，支持存取和卸货。 |
| 围栏、Fields of Salt | 围栏连接变化时保留加固与锁定数据，修正 Fields of Salt 的岩石连接。 |
| 雕刻方块与微方块 | 修复融雪后方块隐形的问题。加载区块时校正旧存档的覆雪状态。 |
| QP Chisel Tools 1.17.9 | 手刨按显示模式工作。手刨和高级缩放仪只统计实际改动，空操作保留耐久和撤销记录。门工具首次设定关门状态时使用目标形状，之后由服务端读取复制内容。各工具槽独立保存联动选择。 |

### 骑乘、食物与种植

| 模组或功能 | 改动 |
| --- | --- |
| Butchering | 拾取过的完整动物尸体放回地面后，可以用小刀野外屠宰。保留野外掉落倍率和动物体重的影响。 |
| Equus、Cartwright’s Caravan | 成年马可通过马辕牵引宽车和窄车。马、马辕和车共用地形碰撞箱，遇阻时一起停下并保持连接。 |
| Jaunt、Catch Livestock | 右键和捕捉键跳过 Equus 成年马，方便拆卸马具。幼马和其他动物沿用原捕捉规则。 |
| Jaunt | 坐骑受伤时跳过数据不完整的装备槽，有效护甲仍会减伤并消耗耐久。恢复骑乘体力百分比显示和鼠标穿透。 |
| Flowerbeds、Seasonal Flowers | 服务端在 `seasonalflowers.json` 开启 `OnlyBloomsAsBeeFood` 后，按花坛位置和各花种的花期计算蜜源。关闭时沿用 Flowerbeds 原有计数。 |
| Valley of Ashes 1.5.1 / 1.5.2 | 与 Wild Farming Fork、Long-term Food 共用时，保留海草段并按 Ashes 配置掉落植物残渣。 |
| Rustic Cookery、Cottage Industry | 支持烤盘先煎后烤，扩展晾晒架烟熏配方。操作见[玩家指南](#player-guide)。 |
| From Golden Combs | 修正叠放蜂箱的初始化顺序和蜂箱部件的木桶配方。 |
| 配方与物品 | 修正披风、硫酸铬、派和 Long-term Food 的配方与显示，处理 Immersive Fibercraft 的细绳配方冲突。 |

### 渲染、界面与启动

| 模组或功能 | 改动 |
| --- | --- |
| 原版多人游戏 | 修复其他玩家跨区块后，客户端卸载旧区块时误删玩家实体，导致模型和名称标签一起消失的问题。 |
| 动物繁殖 | 附近动物过密时暂停繁殖，兼容原版繁殖行为与 Genelib 坐骑。 |
| Scaffolding 1.4.1 | 清理模型缓存后保留木制和竹制脚手架的框架、顶板与底座，可继续使用内存优化模式。 |
| FoodShelves 3.x | 修复首次同步或恢复柜门、抽屉、冰和水的动画时柜体隐形的问题。启用 Offline No Spoil 时由它处理两处渲染修复，避免重复应用。 |
| Toolsmith、Dead、披风 | 恢复工具和玩家网格，修复存活玩家与披风不可见的问题，防止访问失效纹理图集。 |
| Komet、Primitive Survival | 修复同时启用时的启动问题，恢复 Komet 快捷键以及设置页和 HUD 的中文字体。 |
| Commercially 0.1.1 | 修复模型缓存尚未创建时退出世界的空引用异常，保留原有资源释放流程。 |
| Billposting、VintageCanvas、Envelopes、Candela | 修复张贴与取下、绘画与纹理、戒指预览和火把显示。 |
| 人物与创意界面 | 同时启用 Seraph Leveling 和 SLSS 时，按 **C** 查看“技能效果”。修复创意分类滚动。 |
| 信息限制 | 按服务端配置控制时间、坐标、调试信息和查询指令。纸图显示由 Immersive Maps API 管理。 |

<a name="player-guide"></a>

## 玩家指南

### 船上板条箱和地面尸体

**船上板条箱**　用 Carry On 双手搬起箱子，瞄准 Faering、Catboat 或 Drakkar 支持板条箱的空货位，按住搬运键（默认左 Shift）和右键装船。靠近船身中心操作，Carry On 会检查与船中心的距离。装船后，手持物品按 **Shift + 右键** 存一件，**Shift + Ctrl + 右键** 存一组，直接右键取一件。同一箱只能存同种物品。

**地面尸体**　把 Butchering 的完整尸体放到地面，手持小刀，对准尸体按住 **Shift + 右键**。完成后产物掉在地上。已剥皮、放血、腐烂或被吃光的尸体不能再次野外屠宰。旧版尸体需要保留 `AnimalDrops` 数据。

### 马拉手推车

1. 用 5 块橡木木材和 1 份铁钉子和垫片制作马辕。手持马辕，对准 Equus 成年马空马毯位按 **Ctrl + 右键**。
2. 下马并腾空双手。对准车把按住 **Ctrl + 右键**，把车拉到马旁，保持按住并瞄准马辕。挂接后松开，骑马即可牵引。
3. 解挂时下马、腾空双手，对车把或马毯位按 **Ctrl + Shift + 右键**。马辕会留在马身上，空手对马毯位按 **Ctrl + 右键** 即可取下。

配方排列和操作步骤见游戏内生存手册《马拉手推车》。

### 烤盘和晾晒架

**烤盘**　将 Rustic Cookery 烤盘放在 Better Bonfires 的围石篝火或石烤炉的烹饪槽中煎肉。副手持夹钳，按配方加入配菜和炖液，主手空手取盘，再移到预热好的石烤炉烘焙槽中烤熟。

**晾晒架**　沿用 Cottage Industry 的烟熏条件，优先使用 Butchering 配方。

- Rustic Cookery 的红肉大肉、野味大肉保留剩余份数，整鱼保留鱼种和生长阶段。
- Primitive Survival 支持禽肉、腌制禽肉、鱼片和捆扎肉。红肉、野味肉、禽肉和鱼肉每捆产出四份对应的烟熏肉，可逐份取下。
- 旧存档中只有“已烟熏”标记的肉，重新挂上再取下即可转换为已有的对应成品。蛇肉和蟹肉没有专属烟熏成品，保留原标记和保鲜倍率。

<a name="commands"></a>

## 指令

### 玩家与客户端

| 指令 | 用途 |
| --- | --- |
| `/vsscpmod` | 查看服务端指令提示。 |
| `/vsscpmod fixstack` | 启用 RKN 兼容后，清除主手物品上误加的耐久属性。工具的实际磨损保持不变。 |
| `/vsscpmod trunkrelease` | 启用 Logging 搬运兼容后，将树干放到身旁并解除双手锁定。 |
| `.vsscpmod inventory start` | 进入世界后，记录 30 秒的库存鼠标交互。 |
| `.vsscpmod inventory stop` | 提前停止记录。 |

排查背包或箱子点击无响应时，用英文句点开头的客户端指令启动记录。关闭聊天，打开背包和箱子，移动鼠标并点击物品。随后在客户端游戏数据目录的 `Logs/client-main.log` 和 `Logs/client-debug.log` 中搜索 `[vsscpmodinvdiag]`。

### 管理员

以下指令需要 `controlserver` 权限。`info` 和 `chiselrefresh` 需要管理员在游戏内执行。

| 指令 | 用途 |
| --- | --- |
| `/vsscpmod info status` | 查看自己的信息限制状态，可省略 `status`。 |
| `/vsscpmod info off` | 仅解除自己本次连接的信息限制，重连后恢复。 |
| `/vsscpmod info on` | 恢复对自己的信息限制。 |
| `/vsscpmod info reload` | 重新读取服务端配置并同步给在线玩家。 |
| `/vsscpmod chiselrefresh` | 校正并重发当前维度半径 16 格内已加载的原版雕刻方块和微方块数据，显示刷新、校正和跳过的数量。 |
| `/vsscpmod horseplowcleanup` | 停用 Horse Plow 后清理旧犁、掉落物和犁绳，并启用后续区域清理。详见[旧存档维护](#older-saves)。 |

<a name="server-configuration"></a>

## 服务端配置

首次启动时，服务端在游戏数据目录生成 `ModConfig/vsscpmod-privacy.json`。以下字段均为布尔值，默认为 `true`。保存修改后，在游戏内执行 `/vsscpmod info reload`。

| 字段 | 开启时的效果 |
| --- | --- |
| `InformationRestrictionsEnabled` | 启用信息限制。设为 `false` 后，下列限制全部停用。 |
| `HideTime` | 隐藏精确游戏时间，包括 AstraTerra 星盘与观测记录的时分。保留 `.stars debug` 的纬度、恒星时角，以及 Vintage Fireworks 的现实服务器时间和演出时长。 |
| `HideCoordinates` | 隐藏坐标，包括 Extra Info 显示的传送器目的地坐标。 |
| `HideDebugInfo` | 隐藏相关调试信息。 |
| `BlockInformationCommands` | 根据已启用的限制拦截对应查询指令。 |
| `RedactCoordinateNotifications` | 隐去通知中的坐标。 |

<a name="older-saves"></a>

## 旧存档维护

**石板搬运**　双手空手时按 **Shift + 右键** 放下旧存档中拖运的石板并收回材料。先清理草丛，确保下方有完整支撑。当前版本由 Carry On 管理移速和饥饿惩罚，已停用 `vsscpmod-quarry-carry.json`，没有额外的背包栏、数量或动作限制。

**雕刻方块隐形**　服务端随区块加载校正覆雪记录，正常保存即可。游戏已包含 1.23.0-pre.4 的原版修复时，会跳过对应移植补丁。若方块仍不可见或可以穿过，请管理员靠近后执行 `/vsscpmod chiselrefresh`。即使记录正常，指令也会重发数据。已变成空气、缺少方块实体、材质或形状的方块无法恢复。

**移除 Horse Plow 后仍有犁绳**　停用 Horse Plow，在受影响的世界执行一次 `/vsscpmod horseplowcleanup` 后正常保存。从 1.0.12 或更早版本升级的世界需要重新执行。指令分别统计已加载的犁绳和区域存档记录，同一条绳可能计入两项。重启后仍会随区域加载清理 Horse Plow 1.1.2 的主绳和副绳，重新启用该模组时暂停清理。

## 版权

Copyright (c) 2026 HansJack. All rights reserved.
