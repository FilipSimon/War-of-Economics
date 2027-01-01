/**
 * Complete catalog of non-building 2.5D isometric game objects for "The War of Logistic":
 * - 18 transportable resource / cargo items (`/sprites/resources/<id>.png`)
 * - 9 worker tools & individual soldier weapons (`/sprites/tools/<id>.png`)
 * - 9 world map ore deposits, wheat fields, logistics signs & trade ship (`/sprites/world/<id>.png`)
 * - 9 wild forest animals, farm livestock, pack donkey & cargo handcart (`/sprites/animals/<id>.png`)
 *
 * Canonical JSON mirror: `/sprites/objects_manifest.json` (`Game/public/sprites/objects_manifest.json`)
 */

import type { CatalogResourceId } from './buildingCatalog.ts';

export type ObjectCategory =
  | 'resource_cargo'
  | 'tool_weapon'
  | 'world_node'
  | 'wildlife_livestock';

export interface CatalogObjectEntry {
  id: string;
  names: { cs: string; en: string };
  category: ObjectCategory;
  spriteAvailable: boolean;
  webSpritePath: string;
  unityResourcesPath: string;
  linkedResourceId?: CatalogResourceId;
  workerProfession?: string;
  usedByBuildings: string[];
}

export const READY_RESOURCE_SPRITE_IDS = [
  'coal',
  'iron_ore',
  'gold_ore',
  'iron_bars',
  'gold_coins',
  'timber',
  'planks',
  'stone',
  'tools',
  'water',
  'grain',
  'flour',
  'bread',
  'meat',
  'fish',
  'beer',
  'pigs',
  'weapons'
] as const;

export const READY_TOOL_SPRITE_IDS = [
  'tool_axe',
  'tool_pickaxe',
  'tool_saw',
  'tool_scythe',
  'tool_shovel',
  'tool_hammer',
  'tool_fishing_rod',
  'weapon_sword',
  'weapon_shield'
] as const;

export const READY_WORLD_OBJECT_SPRITE_IDS = [
  'deposit_coal',
  'deposit_iron',
  'deposit_gold',
  'field_grain_young',
  'field_grain_ripe',
  'tree_stump',
  'sign_geologist',
  'border_milestone',
  'ship_cog'
] as const;

export const READY_ANIMAL_SPRITE_IDS = [
  'animal_stag',
  'animal_doe',
  'animal_boar',
  'animal_hare',
  'animal_pig',
  'animal_donkey',
  'animal_fish_shoal',
  'animal_sheep',
  'unit_cart'
] as const;

/**
 * Direct mapping from `CatalogResourceId` to its painted 2.5D cargo sprite path.
 */
export const RESOURCE_CARGO_SPRITES: Partial<Record<CatalogResourceId, string>> = {
  coal: '/sprites/resources/coal.png',
  iron_ore: '/sprites/resources/iron_ore.png',
  gold_ore: '/sprites/resources/gold_ore.png',
  iron_bars: '/sprites/resources/iron_bars.png',
  gold_coins: '/sprites/resources/gold_coins.png',
  timber: '/sprites/resources/timber.png',
  planks: '/sprites/resources/planks.png',
  stone: '/sprites/resources/stone.png',
  tools: '/sprites/resources/tools.png',
  water: '/sprites/resources/water.png',
  grain: '/sprites/resources/grain.png',
  flour: '/sprites/resources/flour.png',
  bread: '/sprites/resources/bread.png',
  meat: '/sprites/resources/meat.png',
  fish: '/sprites/resources/fish.png',
  beer: '/sprites/resources/beer.png',
  pigs: '/sprites/resources/pigs.png',
  weapons: '/sprites/resources/weapons.png',
  donkeys: '/sprites/animals/animal_donkey.png'
};

/**
 * Direct mapping from settler profession to its dedicated painted tool/weapon sprite path.
 */
export const PROFESSION_TOOL_SPRITES: Record<string, string> = {
  woodcutter: '/sprites/tools/tool_axe.png',
  miner: '/sprites/tools/tool_pickaxe.png',
  stonecutter: '/sprites/tools/tool_pickaxe.png',
  carpenter: '/sprites/tools/tool_saw.png',
  farmer: '/sprites/tools/tool_scythe.png',
  forester: '/sprites/tools/tool_shovel.png',
  charcoal_burner: '/sprites/tools/tool_shovel.png',
  toolmaker: '/sprites/tools/tool_hammer.png',
  weaponsmith: '/sprites/tools/tool_hammer.png',
  smelter: '/sprites/tools/tool_hammer.png',
  fisherman: '/sprites/tools/tool_fishing_rod.png',
  well_worker: '/sprites/resources/water.png',
  soldier: '/sprites/tools/weapon_sword.png'
};
