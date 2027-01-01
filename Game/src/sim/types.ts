export interface GridCoord {
  x: number;
  y: number;
}

export function coordKey(x: number, y: number): string {
  return `${x},${y}`;
}

export type TerrainType =
  | 'meadow'
  | 'forest_floor'
  | 'rocky_ground'
  | 'mountain'
  | 'water';

export type ResourceNodeType = 'none' | 'timber_oak' | 'timber_spruce' | 'stone';

export type ResourceId = 'timber' | 'planks' | 'stone' | 'fish';

export interface ResourceAmount {
  resourceId: ResourceId;
  amount: number;
}

export interface GridCell {
  x: number;
  y: number;
  terrain: TerrainType;
  elevation: number;
  waterDepth: number;
  resourceNode: ResourceNodeType;
  resourceAmount: number;
  treeGrowth: number; // 0.2 (newly planted sapling) .. 1.0 (mature harvestable tree)
  buildingId: number; // -1 if none
  hasRoad: boolean;
  isCobbleRoad: boolean;
  inTerritory: boolean;
  isBorderStone: boolean;
  decorSeed: number;
}

export type BuildingRole = 'headquarters' | 'gatherer' | 'planter' | 'processor' | 'military';

export type BuildingState = 'under_construction' | 'active' | 'waiting_resources' | 'no_road';

export interface BuildingBlueprint {
  id: string;
  displayName: string;
  role: BuildingRole;
  footprintW: number;
  footprintH: number;
  maxSlopeDelta: number;
  constructionCosts: ResourceAmount[];
  constructionSeconds: number;
  workIntervalSeconds: number;
  gatherKind?: 'timber' | 'stone' | 'water_fish';
  gatherRadius?: number;
  territoryRadius?: number;
  garrisonMax?: number;
  inputResourceId?: ResourceId;
  inputAmount?: number;
  outputResourceId?: ResourceId;
  outputAmount?: number;
  hasChimney?: boolean;
  spritePath: string;
  buildableByPlayer: boolean;
}

export type FieldWorkerState = 'inside' | 'walking_out' | 'working' | 'walking_back';

export interface FieldWorker {
  state: FieldWorkerState;
  wx: number;
  wy: number;
  startX: number;
  startY: number;
  targetX: number;
  targetY: number;
  targetCell: GridCoord | null;
  progress: number;
  timer: number;
  carryingResource: ResourceId | null;
  facingRight: boolean;
}

export interface BuildingInstance {
  id: number;
  blueprint: BuildingBlueprint;
  origin: GridCoord;
  entranceFlagId: number;
  state: BuildingState;
  constructionProgress: number; // 0..1
  deliveredConstruction: Record<ResourceId, number>;
  inFlightConstruction: Record<ResourceId, number>;
  inputBuffer: Record<ResourceId, number>;
  inFlightInput: Record<ResourceId, number>;
  workTimer: number;
  producedCount: number;
  productivityPct: number;
  recentCycles: number[];
  connectedToHq: boolean;
  garrisonCount: number;
  fieldWorker: FieldWorker | null;
}

export interface GoodItem {
  id: number;
  resourceId: ResourceId;
  sourceFlagId: number;
  targetFlagId: number;
  targetBuildingId: number;
  forConstruction: boolean;
  currentFlagId: number;
  routeSegmentIds: number[];
  routeIndex: number;
  inTransit: boolean;
}

export interface FlagNode {
  id: number;
  coord: GridCoord;
  attachedBuildingId: number;
  connectedSegmentIds: number[];
  waitingGoods: GoodItem[];
}

export interface RoadSegment {
  id: number;
  flagAId: number;
  flagBId: number;
  pathCells: GridCoord[];
  isCobble: boolean;
  trafficCount: number;
  carrier: CarrierAgent;
}

export type CarrierState = 'idle_center' | 'to_pickup' | 'delivering';

export interface CarrierAgent {
  id: number;
  segmentId: number;
  progress: number;
  targetProgress: number;
  facingRight: boolean;
  state: CarrierState;
  carriedGood: GoodItem | null;
  pickupFlagId: number;
  dropoffFlagId: number;
}

export type PlacementResult =
  | 'valid'
  | 'out_of_bounds'
  | 'outside_territory'
  | 'blocked'
  | 'slope_too_steep'
  | 'entrance_blocked';

