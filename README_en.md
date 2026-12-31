# Seraph Civilization Patches

[简体中文](README.md) · [Changelog](CHANGELOG.md) · [License](LICENSE)

Compatibility fixes for the Seraph Civilization modpack for Vintage Story. The patches cover crafting, hauling, riding, cooking and rendering. Server administrators can also control how players see the time, coordinates and debug information.

## Installation

**Version 1.0.25** · Mod ID `vsscpmod` · Vintage Story **1.22.3+**

1. Place `vsscpmod_1.0.25.zip` in the `Mods` folder of your game data directory. Leave the archive zipped and remove any older version.
2. For multiplayer, install the same version on the server and every client. Restart the game and server after installing or updating.
3. Each compatibility patch activates when its corresponding mods are enabled. You can use any subset of the mods listed below.

**Server administrators** — The default settings hide the exact time, coordinates and some debug information. To make them visible to everyone, set `InformationRestrictionsEnabled` to `false` in the [server configuration](#server-configuration) and run `/vsscpmod info reload` in game.

[Compatibility](#compatibility) · [Player guide](#player-guide) · [Commands](#commands) · [Server configuration](#server-configuration) · [Older saves](#older-saves)

## Compatibility

### Crafting, building and hauling

| Mod or feature | What changes |
| --- | --- |
| RKN Generic Crafting, Toolsmith | Corrects crafting quantities, item consumption and invalid durability values. Supports Toolsmith handle recipes. |
| Logging, Carry On | Preserves items stored in logs during transport. A recovery command releases a log if your hands get stuck. |
| Stone Quarry, Carry On | Completed cuts place slabs in supported, open spaces. The original rock stays intact if space or permissions are insufficient or an entity blocks placement. Carried slabs retain their block entity contents. |
| Cart and boat cargo | Checks for consecutive cargo slots, supports loading and unloading slabs, and lets players recover slabs from older saves. |
| Ground storage | Cleans up failed new piles and resyncs the active slot. |
| Shipwright, Carry On | Enables carrying crates onto the Faering. Boat crates retain their capacity and contents through deposits and unloading. |
| Fences, Fields of Salt | Keeps reinforcement and locks when fences reconnect. Fixes rock connections in Fields of Salt. |
| Chiseled blocks and microblocks | Fixes blocks disappearing after snow melts. Corrects stale snow cover as chunks load. |
| QP Chisel Tools 1.17.9 | The hand planer follows the displayed mode. Only successful edits with the planer or mega pantograph count toward wear and undo history. The door tool uses the target shape for the first closed state, then reads the copy on the server. Each tool slot keeps its own linked selection. |

### Riding, food and farming

| Mod or feature | What changes |
| --- | --- |
| Butchering | Field harvest intact carcasses after picking them up and placing them on the ground. Animal weight and the configured field yield still apply. |
| Equus, Cartwright’s Caravan | Adult horses can pull wide and slim handcarts with carriage shafts. The horse, shafts and cart share a collision box, stop together at obstacles and stay hitched. |
| Jaunt, Catch Livestock | Right-click and the catch hotkey skip adult Equus horses so players can remove tack. Foals and other animals keep their usual capture rules. |
| Jaunt | Skips incomplete equipment slots when a mount takes damage. Valid armor still reduces damage and wears down. The riding HUD shows stamina percentages and lets mouse input pass through. |
| Flowerbeds, Seasonal Flowers | With `OnlyBloomsAsBeeFood` enabled in the server’s `seasonalflowers.json`, beehives count seasonal flowers according to species and bloom time at the bed’s location. Disabling it restores the Flowerbeds count. |
| Valley of Ashes 1.5.1 / 1.5.2 | With Wild Farming Fork and Long-term Food, harvesting seaweed yields seaweed sections and the amount of plant debris configured in Ashes. |
| Rustic Cookery, Cottage Industry | Sear meat before baking it and smoke more foods on drying racks. See the [player guide](#player-guide). |
| From Golden Combs | Fixes initialization of stacked hives and the barrel recipe for hive parts. |
| Recipes and items | Fixes recipes and visuals for capes, chromium sulfate, pies and Long-term Food. Resolves twine recipe conflicts with Immersive Fibercraft. |

### Rendering, interface and startup

| Mod or feature | What changes |
| --- | --- |
| Vanilla multiplayer | Prevents other players and their name tags from disappearing when the client unloads a chunk they have left. |
| Animal breeding | Pauses breeding when nearby animal density is too high. Supports vanilla breeding and Genelib mounts. |
| Scaffolding 1.4.1 | Wood and bamboo scaffolding keep their frames, decks and bases after the mesh cache clears. Optimize RAM mode can stay enabled. |
| FoodShelves 3.x | Keeps cabinets visible after initial sync and when door, drawer, ice or water animations resume. When Offline No Spoil is enabled, it handles both rendering fixes to avoid duplicate patches. |
| Toolsmith, Dead, capes | Restores tool and player meshes, keeps living players and capes visible, and guards against invalid texture atlases. |
| Komet, Primitive Survival | Fixes startup issues when both mods are enabled. Restores Komet hotkeys and Chinese fonts in the options menu and HUD. |
| Commercially 0.1.1 | Prevents a null reference when leaving a world before the mesh cache exists. Normal resource cleanup still runs. |
| Billposting, VintageCanvas, Envelopes, Candela | Fixes posting and removal, painting and textures, ring previews and torch visuals. |
| Character and creative menus | With Seraph Leveling and SLSS enabled, press **C** to see **Skill effects**. Creative tabs scroll correctly. |
| Information restrictions | Server settings control time, coordinates, debug information and query commands. Immersive Maps API manages paper map display. |

## Player guide

### Boat crates and ground carcasses

**Boat crates**　Carry a crate in both hands with Carry On. Aim at an empty crate point on a Faering, Catboat or Drakkar, then hold the carry key (left Shift by default) and the right mouse button. Stay near the center of the boat for Carry On's reach check. Use **Shift + right-click** to add one item, **Shift + Ctrl + right-click** to add a stack and right-click to take one item. Each crate stores one item type.

**Ground carcasses**　Place an intact Butchering carcass on the ground. Aim at it with a knife and hold **Shift + right-click** until the drops appear. Skinned, bled, rotten or fully scavenged remains cannot be field harvested. Older carcasses need their saved `AnimalDrops` data.

### Horse-drawn handcarts

1. Craft carriage shafts with 5 oak boards and 1 set of iron nails and strips. Hold the shafts and **Ctrl + right-click** the empty blanket slot on an adult Equus horse.
2. Dismount and empty both hands. Hold **Ctrl + right mouse button** on the cart handle and walk the cart to the horse. Keep holding both controls and aim at the shafts. Once hitched, release the controls and ride the horse to tow the cart.
3. To unhitch, dismount, empty both hands and **Ctrl + Shift + right-click** the handle or blanket slot. The shafts stay on the horse. **Ctrl + right-click** the blanket slot with an empty hand to remove them.

See **Horse-drawn handcarts** in the survival handbook for the crafting grid and instructions.

### Roasting dishes and drying racks

**Roasting dishes** — Sear meat in a Rustic Cookery roasting dish on a Better Bonfires stone-ring firepit or in the cooking slot of a stone bake oven. Hold tongs in your off hand and add the vegetables and braising liquid the recipe calls for. Pick up the dish with an empty main hand and finish cooking in the baking slot of a preheated stone oven.

**Drying racks** — Cottage Industry’s usual smoking conditions apply. Butchering recipes take priority.

- Rustic Cookery red meat and game meat slabs retain their remaining portions. Whole fish keep their species and growth stage.
- Primitive Survival supports poultry, cured poultry, fish fillets and meat bundles. Each bundle of red meat, game meat, poultry or fish yields four smoked portions. Take them down one at a time.
- To convert meat tagged as smoked in older saves, hang it on the rack and take it down again. Snake and crab meat have no dedicated smoked variants and keep the original tag and shelf life bonus.

## Commands

### Player and client commands

| Command | What it does |
| --- | --- |
| `/vsscpmod` | Lists server commands. |
| `/vsscpmod fixstack` | Clears invalid durability attributes on the item in your main hand. Actual tool wear stays unchanged. Requires RKN compatibility. |
| `/vsscpmod trunkrelease` | Places a carried log beside you and frees both hands. Requires Logging hauling compatibility. |
| `.vsscpmod inventory start` | Records inventory mouse input for 30 seconds after you enter a world. |
| `.vsscpmod inventory stop` | Stops recording early. |

If clicks in a backpack or chest fail, start recording with the client command beginning with a period. Close chat, open your inventory and a chest, then move the pointer over items and click. Search for `[vsscpmodinvdiag]` in `Logs/client-main.log` and `Logs/client-debug.log` under your client game data directory.

### Administrator commands

All commands below require the `controlserver` privilege. Run `info` and `chiselrefresh` in game as a player.

| Command | What it does |
| --- | --- |
| `/vsscpmod info status` | Shows your own restrictions. You can omit `status`. |
| `/vsscpmod info off` | Exempts you from restrictions until you reconnect. Other players are unaffected. |
| `/vsscpmod info on` | Restores your own restrictions. |
| `/vsscpmod info reload` | Reloads the server configuration and sends it to online players. |
| `/vsscpmod chiselrefresh` | Corrects and resends loaded vanilla chiseled blocks and microblocks within 16 blocks in your current dimension. Reports how many were refreshed, corrected or skipped. |
| `/vsscpmod horseplowcleanup` | After disabling Horse Plow, removes legacy plows, dropped plows and draft ropes and enables cleanup as regions load. See [older saves](#older-saves). |

## Server configuration

On first startup the server creates `ModConfig/vsscpmod-privacy.json` in its game data directory. All fields below are booleans and default to `true`. Save your changes and run `/vsscpmod info reload` in game.

| Field | Effect when enabled |
| --- | --- |
| `InformationRestrictionsEnabled` | Enables information restrictions. Set it to `false` to disable all restrictions below. |
| `HideTime` | Hides exact game time, including AstraTerra’s astrolabe clocks and observation times. Latitude and sidereal angle in `.stars debug` and Vintage Fireworks’ real-world server clock and show durations stay visible. |
| `HideCoordinates` | Hides coordinates, including the translocator destination shown by Extra Info. |
| `HideDebugInfo` | Hides related debug information. |
| `BlockInformationCommands` | Blocks queries for information covered by the active restrictions. |
| `RedactCoordinateNotifications` | Removes coordinates from notifications. |

## Older saves

**Carrying slabs** — To place a slab you were dragging in an older save and recover its materials, empty both hands and **Shift + right-click**. Clear grass and make sure the slab has full support underneath. Carry On controls movement and hunger penalties. This mod ignores `vsscpmod-quarry-carry.json` and adds no extra inventory slot, quantity or action limits.

**Invisible chiseled blocks** — The server corrects snow cover as chunks load. Save the world normally. The backport is skipped if the game already includes the 1.23.0-pre.4 fix. If a block remains invisible or you can walk through it, ask an administrator to stand nearby and run `/vsscpmod chiselrefresh`. This resends data even when the server record is correct. Neither method can restore blocks replaced by air or missing their block entity, materials or shape.

**Draft ropes left after removing Horse Plow** — Disable Horse Plow, run `/vsscpmod horseplowcleanup` once per affected world and save normally. Run it again if upgrading from 1.0.12 or earlier. The command counts live ropes and saved region records separately, so one rope can appear in both totals. After a restart, cleanup continues as regions load for both primary and secondary Horse Plow 1.1.2 ropes. Re-enabling Horse Plow pauses cleanup.

## Copyright

Copyright (c) 2026 HansJack. All rights reserved.
