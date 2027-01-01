/**
 * Complete 31-building & 20-resource Settlers-II-style catalog for "The War of Logistic".
 *
 * Designed so any AI coding assistant or in-game bot planner has full compile-time types,
 * production chain recipes, isometric sprite metadata, and placement heuristics for all buildings.
 *
 * Canonical JSON mirror: `/sprites/buildings/manifest.json` (`Game/public/sprites/buildings/manifest.json`)
 */

export type CatalogResourceId =
  | 'timber'
  | 'planks'
  | 'stone'
  | 'fish'
  | 'water'
  | 'grain'
  | 'flour'
  | 'bread'
  | 'pigs'
  | 'meat'
  | 'beer'
  | 'coal'
  | 'iron_ore'
  | 'gold_ore'
  | 'iron_bars'
  | 'tools'
  | 'weapons'
  | 'gold_coins'
  | 'donkeys'
  | 'soldier';

export type CatalogBuildingCategory =
  | 'core'
  | 'wood_stone'
  | 'agriculture_food'
  | 'mining'
  | 'industry_crafting'
  | 'logistics_trade'
  | 'military';

export type CatalogBuildingRole =
  | 'headquarters'
  | 'gatherer'
  | 'planter'
  | 'processor'
  | 'mine'
  | 'storage'
  | 'recruitment'
  | 'trade'
  | 'military'
  | 'siege';

export interface CatalogResourceStack {
  resourceId: CatalogResourceId | 'any_food';
  amount: number;
  acceptedResources?: CatalogResourceId[];
}

export interface CatalogBuildingEntry {
  id: string;
  status: 'existing' | 'generated' | 'pending_sprite_quota';
  spriteAvailable: boolean;
  implementedInWebSim: boolean;
  names: { cs: string; en: string };
  category: CatalogBuildingCategory;
  role: CatalogBuildingRole;
  footprintW: number;
  footprintH: number;
  spritePath: string;
  effectiveSpritePath: string;
  fallbackSpriteId: string | null;
  recommendedScaleBoost: number;
  hasChimney: boolean;
  chimneyOffsetNormalized: { x: number; y: number } | null;
  maxSlopeDelta: number;
  allowedTerrain: Array<'meadow' | 'forest_floor' | 'rocky_ground' | 'mountain'>;
  requiresDeposit?: 'coal_vein' | 'iron_vein' | 'gold_vein';
  requiresShoreline?: boolean;
  buildableByPlayer: boolean;
  constructionCosts: Array<{ resourceId: 'planks' | 'stone'; amount: number }>;
  constructionSeconds: number;
  workIntervalSeconds: number;
  inputs: CatalogResourceStack[];
  outputs: Array<{ resourceId: CatalogResourceId; amount: number }>;
  gatherKind?: 'timber' | 'stone' | 'water_fish' | 'groundwater' | 'grain_field' | 'wild_game';
  gatherRadius?: number;
  territoryRadius?: number;
  garrisonMax?: number;
  militaryTier?: 1 | 2 | 3;
  attackRadius?: number;
  workerProfession: string;
  aiBuildStage: 0 | 1 | 2 | 3 | 4 | 5;
  aiPlacementStrategy: string;
}

/**
 * All 21 physical transparent RGBA PNG sprites currently present in `Game/public/sprites/buildings/`.
 */
export const READY_BUILDING_SPRITE_IDS = [
  // 7 original preserved sprites
  'headquarters',
  'woodcutter',
  'forester',
  'sawmill',
  'stonecutter',
  'fisherman',
  'guardhouse',
  // 14 newly generated sprites
  'well',
  'farm',
  'hunter',
  'pig_farm',
  'slaughterhouse',
  'coal_mine',
  'iron_mine',
  'gold_mine',
  'iron_smelter',
  'storehouse',
  'donkey_farm',
  'watchtower',
  'barracks',
  'fortress'
] as const;

export type ReadyBuildingSpriteId = (typeof READY_BUILDING_SPRITE_IDS)[number];

/**
 * Temporary visual fallbacks for the 10 blueprints awaiting image-generation quota reset,
 * ensuring zero 404 sprite errors if another AI activates their gameplay logic immediately.
 */
export const PENDING_SPRITE_FALLBACKS: Record<string, ReadyBuildingSpriteId> = {
  windmill: 'sawmill',
  bakery: 'slaughterhouse',
  brewery: 'storehouse',
  charcoal_burner: 'woodcutter',
  toolmaker: 'iron_smelter',
  armory: 'iron_smelter',
  mint: 'stonecutter',
  market: 'storehouse',
  harbor: 'storehouse',
  catapult: 'watchtower'
};

export const BUILDING_SCALE_BOOST: Record<string, number> = {
  headquarters: 0.55,
  woodcutter: 0.52,
  forester: 0.52,
  sawmill: 0.52,
  stonecutter: 0.52,
  fisherman: 0.52,
  guardhouse: 0.50,
  well: 0.46,
  farm: 0.54,
  windmill: 0.54,
  bakery: 0.52,
  hunter: 0.52,
  pig_farm: 0.54,
  slaughterhouse: 0.52,
  brewery: 0.52,
  coal_mine: 0.52,
  iron_mine: 0.52,
  gold_mine: 0.52,
  charcoal_burner: 0.52,
  iron_smelter: 0.52,
  toolmaker: 0.52,
  armory: 0.52,
  mint: 0.52,
  storehouse: 0.54,
  donkey_farm: 0.54,
  market: 0.54,
  harbor: 0.54,
  watchtower: 0.52,
  barracks: 0.54,
  fortress: 0.56,
  catapult: 0.52
};

export function getBuildingScaleBoost(buildingId: string): number {
  return BUILDING_SCALE_BOOST[buildingId] ?? 0.52;
}

export const BUILDING_CATALOG: Record<string, CatalogBuildingEntry> = {
  headquarters: {
    id: 'headquarters',
    status: 'existing',
    spriteAvailable: true,
    implementedInWebSim: true,
    names: { cs: 'Hrad', en: 'Headquarters (Castle)' },
    category: 'core',
    role: 'headquarters',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/headquarters.png',
    effectiveSpritePath: '/sprites/buildings/headquarters.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.55,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.78, y: 0.22 },
    maxSlopeDelta: 1.3,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: false,
    constructionCosts: [],
    constructionSeconds: 0,
    workIntervalSeconds: 0,
    inputs: [],
    outputs: [],
    territoryRadius: 18,
    garrisonMax: 12,
    workerProfession: 'carrier',
    aiBuildStage: 0,
    aiPlacementStrategy: 'starting_valley_center'
  },
  woodcutter: {
    id: 'woodcutter',
    status: 'existing',
    spriteAvailable: true,
    implementedInWebSim: true,
    names: { cs: 'Dřevorubec', en: "Woodcutter's Hut" },
    category: 'wood_stone',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/woodcutter.png',
    effectiveSpritePath: '/sprites/buildings/woodcutter.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.37, y: 0.11 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.5,
    workIntervalSeconds: 3.5,
    gatherKind: 'timber',
    gatherRadius: 10,
    inputs: [],
    outputs: [{ resourceId: 'timber', amount: 1 }],
    workerProfession: 'woodcutter',
    aiBuildStage: 1,
    aiPlacementStrategy: 'near_forest_edge'
  },
  forester: {
    id: 'forester',
    status: 'existing',
    spriteAvailable: true,
    implementedInWebSim: true,
    names: { cs: 'Lesník', en: "Forester's Hut" },
    category: 'wood_stone',
    role: 'planter',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/forester.png',
    effectiveSpritePath: '/sprites/buildings/forester.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.41, y: 0.06 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.0,
    workIntervalSeconds: 3.8,
    gatherRadius: 7,
    inputs: [],
    outputs: [],
    workerProfession: 'forester',
    aiBuildStage: 1,
    aiPlacementStrategy: 'between_two_woodcutters'
  },
  sawmill: {
    id: 'sawmill',
    status: 'existing',
    spriteAvailable: true,
    implementedInWebSim: true,
    names: { cs: 'Pila', en: 'Sawmill' },
    category: 'wood_stone',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/sawmill.png',
    effectiveSpritePath: '/sprites/buildings/sawmill.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.34, y: 0.08 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 3 },
      { resourceId: 'stone', amount: 2 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 4.2,
    inputs: [{ resourceId: 'timber', amount: 1 }],
    outputs: [{ resourceId: 'planks', amount: 2 }],
    workerProfession: 'carpenter',
    aiBuildStage: 1,
    aiPlacementStrategy: 'between_woodcutter_and_hq'
  },
  stonecutter: {
    id: 'stonecutter',
    status: 'existing',
    spriteAvailable: true,
    implementedInWebSim: true,
    names: { cs: 'Kameník', en: "Stonecutter's Hut" },
    category: 'wood_stone',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/stonecutter.png',
    effectiveSpritePath: '/sprites/buildings/stonecutter.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.65, y: 0.07 },
    maxSlopeDelta: 1.05,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.5,
    workIntervalSeconds: 3.8,
    gatherKind: 'stone',
    gatherRadius: 11,
    inputs: [],
    outputs: [{ resourceId: 'stone', amount: 1 }],
    workerProfession: 'stonecutter',
    aiBuildStage: 1,
    aiPlacementStrategy: 'near_rock_outcrops'
  },
  fisherman: {
    id: 'fisherman',
    status: 'existing',
    spriteAvailable: true,
    implementedInWebSim: true,
    names: { cs: 'Rybář', en: "Fisherman's Hut" },
    category: 'agriculture_food',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/fisherman.png',
    effectiveSpritePath: '/sprites/buildings/fisherman.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.58, y: 0.14 },
    maxSlopeDelta: 1.0,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.0,
    workIntervalSeconds: 4.2,
    gatherKind: 'water_fish',
    gatherRadius: 14,
    inputs: [],
    outputs: [{ resourceId: 'fish', amount: 1 }],
    workerProfession: 'fisherman',
    aiBuildStage: 2,
    aiPlacementStrategy: 'near_shoreline_water'
  },
  guardhouse: {
    id: 'guardhouse',
    status: 'existing',
    spriteAvailable: true,
    implementedInWebSim: true,
    names: { cs: 'Strážnice', en: 'Guardhouse' },
    category: 'military',
    role: 'military',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/guardhouse.png',
    effectiveSpritePath: '/sprites/buildings/guardhouse.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.50,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.1,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 0,
    inputs: [],
    outputs: [],
    territoryRadius: 13,
    garrisonMax: 3,
    militaryTier: 1,
    workerProfession: 'soldier',
    aiBuildStage: 2,
    aiPlacementStrategy: 'border_expansion_towards_resources'
  },
  well: {
    id: 'well',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Studna', en: 'Water Well' },
    category: 'agriculture_food',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/well.png',
    effectiveSpritePath: '/sprites/buildings/well.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.46,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 0.9,
    allowedTerrain: ['meadow', 'forest_floor'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 2 }
    ],
    constructionSeconds: 3.5,
    workIntervalSeconds: 3.2,
    gatherKind: 'groundwater',
    gatherRadius: 4,
    inputs: [],
    outputs: [{ resourceId: 'water', amount: 1 }],
    workerProfession: 'well_worker',
    aiBuildStage: 2,
    aiPlacementStrategy: 'near_bakery_brewery_pigfarm_donkeyfarm'
  },
  farm: {
    id: 'farm',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Farma', en: 'Grain Farm' },
    category: 'agriculture_food',
    role: 'gatherer',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/farm.png',
    effectiveSpritePath: '/sprites/buildings/farm.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.54,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.44, y: 0.16 },
    maxSlopeDelta: 0.85,
    allowedTerrain: ['meadow'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 4 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 6.5,
    workIntervalSeconds: 5.0,
    gatherKind: 'grain_field',
    gatherRadius: 7,
    inputs: [],
    outputs: [{ resourceId: 'grain', amount: 1 }],
    workerProfession: 'farmer',
    aiBuildStage: 2,
    aiPlacementStrategy: 'open_flat_meadow_with_field_space'
  },
  windmill: {
    id: 'windmill',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Větrný mlýn', en: 'Windmill' },
    category: 'agriculture_food',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/windmill.png',
    effectiveSpritePath: '/sprites/buildings/sawmill.png',
    fallbackSpriteId: 'sawmill',
    recommendedScaleBoost: 0.54,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 3 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 4.0,
    inputs: [{ resourceId: 'grain', amount: 1 }],
    outputs: [{ resourceId: 'flour', amount: 1 }],
    workerProfession: 'miller',
    aiBuildStage: 2,
    aiPlacementStrategy: 'between_farm_and_bakery'
  },
  bakery: {
    id: 'bakery',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Pekárna', en: 'Bakery' },
    category: 'agriculture_food',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/bakery.png',
    effectiveSpritePath: '/sprites/buildings/slaughterhouse.png',
    fallbackSpriteId: 'slaughterhouse',
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.55, y: 0.12 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 5.0,
    workIntervalSeconds: 4.2,
    inputs: [
      { resourceId: 'flour', amount: 1 },
      { resourceId: 'water', amount: 1 }
    ],
    outputs: [{ resourceId: 'bread', amount: 2 }],
    workerProfession: 'baker',
    aiBuildStage: 2,
    aiPlacementStrategy: 'near_windmill_and_well'
  },
  hunter: {
    id: 'hunter',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Lovecká chata', en: "Hunter's Lodge" },
    category: 'agriculture_food',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/hunter.png',
    effectiveSpritePath: '/sprites/buildings/hunter.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.48, y: 0.14 },
    maxSlopeDelta: 1.05,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.0,
    workIntervalSeconds: 4.8,
    gatherKind: 'wild_game',
    gatherRadius: 13,
    inputs: [],
    outputs: [{ resourceId: 'meat', amount: 1 }],
    workerProfession: 'hunter',
    aiBuildStage: 2,
    aiPlacementStrategy: 'near_forest_edge'
  },
  pig_farm: {
    id: 'pig_farm',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Vepřín', en: 'Pig Farm' },
    category: 'agriculture_food',
    role: 'processor',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/pig_farm.png',
    effectiveSpritePath: '/sprites/buildings/pig_farm.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.54,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.42, y: 0.16 },
    maxSlopeDelta: 0.9,
    allowedTerrain: ['meadow', 'forest_floor'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 3 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 6.0,
    workIntervalSeconds: 5.2,
    inputs: [
      { resourceId: 'grain', amount: 1 },
      { resourceId: 'water', amount: 1 }
    ],
    outputs: [{ resourceId: 'pigs', amount: 1 }],
    workerProfession: 'pig_breeder',
    aiBuildStage: 3,
    aiPlacementStrategy: 'near_farm_and_well'
  },
  slaughterhouse: {
    id: 'slaughterhouse',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Řeznictví', en: 'Slaughterhouse / Butcher' },
    category: 'agriculture_food',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/slaughterhouse.png',
    effectiveSpritePath: '/sprites/buildings/slaughterhouse.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.54, y: 0.10 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 5.0,
    workIntervalSeconds: 4.0,
    inputs: [{ resourceId: 'pigs', amount: 1 }],
    outputs: [{ resourceId: 'meat', amount: 2 }],
    workerProfession: 'butcher',
    aiBuildStage: 3,
    aiPlacementStrategy: 'adjacent_to_pig_farm'
  },
  brewery: {
    id: 'brewery',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Pivovar', en: 'Brewery' },
    category: 'agriculture_food',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/brewery.png',
    effectiveSpritePath: '/sprites/buildings/storehouse.png',
    fallbackSpriteId: 'storehouse',
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.46, y: 0.11 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 3 },
      { resourceId: 'stone', amount: 2 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 4.6,
    inputs: [
      { resourceId: 'grain', amount: 1 },
      { resourceId: 'water', amount: 1 }
    ],
    outputs: [{ resourceId: 'beer', amount: 1 }],
    workerProfession: 'brewer',
    aiBuildStage: 3,
    aiPlacementStrategy: 'near_farm_well_and_barracks'
  },
  coal_mine: {
    id: 'coal_mine',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Uhelný důl', en: 'Coal Mine' },
    category: 'mining',
    role: 'mine',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/coal_mine.png',
    effectiveSpritePath: '/sprites/buildings/coal_mine.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.65,
    allowedTerrain: ['mountain', 'rocky_ground'],
    requiresDeposit: 'coal_vein',
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 4 }],
    constructionSeconds: 6.0,
    workIntervalSeconds: 4.5,
    inputs: [{ resourceId: 'any_food', amount: 1, acceptedResources: ['fish', 'bread', 'meat'] }],
    outputs: [{ resourceId: 'coal', amount: 2 }],
    workerProfession: 'miner',
    aiBuildStage: 3,
    aiPlacementStrategy: 'mountain_coal_deposit'
  },
  iron_mine: {
    id: 'iron_mine',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Železný důl', en: 'Iron Mine' },
    category: 'mining',
    role: 'mine',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/iron_mine.png',
    effectiveSpritePath: '/sprites/buildings/iron_mine.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.65,
    allowedTerrain: ['mountain', 'rocky_ground'],
    requiresDeposit: 'iron_vein',
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 4 }],
    constructionSeconds: 6.0,
    workIntervalSeconds: 4.8,
    inputs: [{ resourceId: 'any_food', amount: 1, acceptedResources: ['fish', 'bread', 'meat'] }],
    outputs: [{ resourceId: 'iron_ore', amount: 1 }],
    workerProfession: 'miner',
    aiBuildStage: 3,
    aiPlacementStrategy: 'mountain_iron_deposit'
  },
  gold_mine: {
    id: 'gold_mine',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Zlatý důl', en: 'Gold Mine' },
    category: 'mining',
    role: 'mine',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/gold_mine.png',
    effectiveSpritePath: '/sprites/buildings/gold_mine.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.65,
    allowedTerrain: ['mountain', 'rocky_ground'],
    requiresDeposit: 'gold_vein',
    buildableByPlayer: true,
    constructionCosts: [{ resourceId: 'planks', amount: 4 }],
    constructionSeconds: 6.5,
    workIntervalSeconds: 5.5,
    inputs: [{ resourceId: 'any_food', amount: 1, acceptedResources: ['fish', 'bread', 'meat'] }],
    outputs: [{ resourceId: 'gold_ore', amount: 1 }],
    workerProfession: 'miner',
    aiBuildStage: 4,
    aiPlacementStrategy: 'mountain_gold_deposit'
  },
  charcoal_burner: {
    id: 'charcoal_burner',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Uhlíř (Milíř)', en: 'Charcoal Burner' },
    category: 'mining',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/charcoal_burner.png',
    effectiveSpritePath: '/sprites/buildings/woodcutter.png',
    fallbackSpriteId: 'woodcutter',
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.52, y: 0.24 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 1 }
    ],
    constructionSeconds: 4.5,
    workIntervalSeconds: 5.2,
    inputs: [{ resourceId: 'timber', amount: 2 }],
    outputs: [{ resourceId: 'coal', amount: 1 }],
    workerProfession: 'charcoal_burner',
    aiBuildStage: 3,
    aiPlacementStrategy: 'near_woodcutter_when_mountain_coal_scarce'
  },
  iron_smelter: {
    id: 'iron_smelter',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Slévárna železa', en: 'Iron Smelter' },
    category: 'industry_crafting',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/iron_smelter.png',
    effectiveSpritePath: '/sprites/buildings/iron_smelter.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.45, y: 0.08 },
    maxSlopeDelta: 1.0,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 4.5,
    inputs: [
      { resourceId: 'iron_ore', amount: 1 },
      { resourceId: 'coal', amount: 1 }
    ],
    outputs: [{ resourceId: 'iron_bars', amount: 1 }],
    workerProfession: 'smelter',
    aiBuildStage: 3,
    aiPlacementStrategy: 'between_iron_mine_coal_mine_and_armory'
  },
  toolmaker: {
    id: 'toolmaker',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Nástrojář', en: "Toolmaker's Workshop" },
    category: 'industry_crafting',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/toolmaker.png',
    effectiveSpritePath: '/sprites/buildings/iron_smelter.png',
    fallbackSpriteId: 'iron_smelter',
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.48, y: 0.12 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 3 },
      { resourceId: 'stone', amount: 2 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 5.0,
    inputs: [
      { resourceId: 'iron_bars', amount: 1 },
      { resourceId: 'planks', amount: 1 }
    ],
    outputs: [{ resourceId: 'tools', amount: 1 }],
    workerProfession: 'toolmaker',
    aiBuildStage: 3,
    aiPlacementStrategy: 'near_iron_smelter_and_sawmill'
  },
  armory: {
    id: 'armory',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Zbrojírna', en: 'Weaponsmith / Armory' },
    category: 'industry_crafting',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/armory.png',
    effectiveSpritePath: '/sprites/buildings/iron_smelter.png',
    fallbackSpriteId: 'iron_smelter',
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.44, y: 0.10 },
    maxSlopeDelta: 1.0,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 4 }
    ],
    constructionSeconds: 6.0,
    workIntervalSeconds: 4.8,
    inputs: [
      { resourceId: 'iron_bars', amount: 1 },
      { resourceId: 'coal', amount: 1 }
    ],
    outputs: [{ resourceId: 'weapons', amount: 1 }],
    workerProfession: 'weaponsmith',
    aiBuildStage: 4,
    aiPlacementStrategy: 'between_iron_smelter_and_barracks'
  },
  mint: {
    id: 'mint',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Mincovna', en: 'Royal Mint' },
    category: 'industry_crafting',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/mint.png',
    effectiveSpritePath: '/sprites/buildings/stonecutter.png',
    fallbackSpriteId: 'stonecutter',
    recommendedScaleBoost: 0.52,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.52, y: 0.10 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 4 }
    ],
    constructionSeconds: 6.5,
    workIntervalSeconds: 5.0,
    inputs: [
      { resourceId: 'gold_ore', amount: 1 },
      { resourceId: 'coal', amount: 1 }
    ],
    outputs: [{ resourceId: 'gold_coins', amount: 1 }],
    workerProfession: 'minter',
    aiBuildStage: 4,
    aiPlacementStrategy: 'near_gold_mine_and_hq'
  },
  storehouse: {
    id: 'storehouse',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Skladiště', en: 'Storehouse / Warehouse' },
    category: 'logistics_trade',
    role: 'storage',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/storehouse.png',
    effectiveSpritePath: '/sprites/buildings/storehouse.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.54,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.0,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 4 },
      { resourceId: 'stone', amount: 4 }
    ],
    constructionSeconds: 6.5,
    workIntervalSeconds: 0,
    inputs: [],
    outputs: [],
    workerProfession: 'carrier',
    aiBuildStage: 3,
    aiPlacementStrategy: 'regional_logistics_hub_every_25_tiles'
  },
  donkey_farm: {
    id: 'donkey_farm',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Chov oslů', en: 'Donkey Farm' },
    category: 'logistics_trade',
    role: 'processor',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/donkey_farm.png',
    effectiveSpritePath: '/sprites/buildings/donkey_farm.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.54,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 0.9,
    allowedTerrain: ['meadow', 'forest_floor'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 4 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 6.0,
    workIntervalSeconds: 6.0,
    inputs: [
      { resourceId: 'grain', amount: 1 },
      { resourceId: 'water', amount: 1 }
    ],
    outputs: [{ resourceId: 'donkeys', amount: 1 }],
    workerProfession: 'breeder',
    aiBuildStage: 3,
    aiPlacementStrategy: 'near_farm_and_well'
  },
  market: {
    id: 'market',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Tržiště', en: 'Marketplace' },
    category: 'logistics_trade',
    role: 'trade',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/market.png',
    effectiveSpritePath: '/sprites/buildings/storehouse.png',
    fallbackSpriteId: 'storehouse',
    recommendedScaleBoost: 0.54,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 0.9,
    allowedTerrain: ['meadow', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 4 },
      { resourceId: 'stone', amount: 4 }
    ],
    constructionSeconds: 6.5,
    workIntervalSeconds: 0,
    inputs: [],
    outputs: [],
    workerProfession: 'merchant',
    aiBuildStage: 4,
    aiPlacementStrategy: 'central_road_junction_near_storehouse'
  },
  harbor: {
    id: 'harbor',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Přístav', en: 'Harbor' },
    category: 'logistics_trade',
    role: 'trade',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/harbor.png',
    effectiveSpritePath: '/sprites/buildings/storehouse.png',
    fallbackSpriteId: 'storehouse',
    recommendedScaleBoost: 0.54,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.15,
    allowedTerrain: ['meadow', 'rocky_ground'],
    requiresShoreline: true,
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 5 },
      { resourceId: 'stone', amount: 5 }
    ],
    constructionSeconds: 7.5,
    workIntervalSeconds: 0,
    inputs: [],
    outputs: [],
    workerProfession: 'sailor',
    aiBuildStage: 4,
    aiPlacementStrategy: 'coastal_or_river_shoreline'
  },
  watchtower: {
    id: 'watchtower',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Strážní věž', en: 'Watchtower' },
    category: 'military',
    role: 'military',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/watchtower.png',
    effectiveSpritePath: '/sprites/buildings/watchtower.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.52,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.15,
    allowedTerrain: ['meadow', 'forest_floor', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 3 },
      { resourceId: 'stone', amount: 5 }
    ],
    constructionSeconds: 6.5,
    workIntervalSeconds: 0,
    inputs: [],
    outputs: [],
    territoryRadius: 16,
    garrisonMax: 6,
    militaryTier: 2,
    workerProfession: 'soldier',
    aiBuildStage: 3,
    aiPlacementStrategy: 'contested_border_chokepoint'
  },
  barracks: {
    id: 'barracks',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Kasárna', en: 'Barracks' },
    category: 'military',
    role: 'recruitment',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/barracks.png',
    effectiveSpritePath: '/sprites/buildings/barracks.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.54,
    hasChimney: true,
    chimneyOffsetNormalized: { x: 0.35, y: 0.16 },
    maxSlopeDelta: 0.95,
    allowedTerrain: ['meadow', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 4 },
      { resourceId: 'stone', amount: 5 }
    ],
    constructionSeconds: 7.0,
    workIntervalSeconds: 5.5,
    inputs: [
      { resourceId: 'weapons', amount: 1 },
      { resourceId: 'beer', amount: 1 }
    ],
    outputs: [{ resourceId: 'soldier', amount: 1 }],
    workerProfession: 'soldier',
    aiBuildStage: 4,
    aiPlacementStrategy: 'near_armory_brewery_and_frontline_roads'
  },
  fortress: {
    id: 'fortress',
    status: 'generated',
    spriteAvailable: true,
    implementedInWebSim: false,
    names: { cs: 'Pevnost', en: 'Fortress' },
    category: 'military',
    role: 'military',
    footprintW: 3,
    footprintH: 3,
    spritePath: '/sprites/buildings/fortress.png',
    effectiveSpritePath: '/sprites/buildings/fortress.png',
    fallbackSpriteId: null,
    recommendedScaleBoost: 0.56,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.1,
    allowedTerrain: ['meadow', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 5 },
      { resourceId: 'stone', amount: 9 }
    ],
    constructionSeconds: 9.5,
    workIntervalSeconds: 0,
    inputs: [],
    outputs: [],
    territoryRadius: 22,
    garrisonMax: 10,
    militaryTier: 3,
    workerProfession: 'soldier',
    aiBuildStage: 5,
    aiPlacementStrategy: 'major_frontline_stronghold'
  },
  catapult: {
    id: 'catapult',
    status: 'pending_sprite_quota',
    spriteAvailable: false,
    implementedInWebSim: false,
    names: { cs: 'Katapult', en: 'Catapult Emplacement' },
    category: 'military',
    role: 'siege',
    footprintW: 2,
    footprintH: 2,
    spritePath: '/sprites/buildings/catapult.png',
    effectiveSpritePath: '/sprites/buildings/watchtower.png',
    fallbackSpriteId: 'watchtower',
    recommendedScaleBoost: 0.52,
    hasChimney: false,
    chimneyOffsetNormalized: null,
    maxSlopeDelta: 1.05,
    allowedTerrain: ['meadow', 'rocky_ground'],
    buildableByPlayer: true,
    constructionCosts: [
      { resourceId: 'planks', amount: 4 },
      { resourceId: 'stone', amount: 5 }
    ],
    constructionSeconds: 7.0,
    workIntervalSeconds: 8.0,
    inputs: [{ resourceId: 'stone', amount: 1 }],
    outputs: [],
    attackRadius: 20,
    workerProfession: 'siege_engineer',
    aiBuildStage: 5,
    aiPlacementStrategy: 'border_within_20_tiles_of_enemy_military'
  }
};
