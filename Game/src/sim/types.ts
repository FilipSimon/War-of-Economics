export interface GridCoord {
  x: number;
  y: number;
}

export function coordKey(x: number, y: number): string {
  return `${x},${y}`;
}

export function sameCoord(a: GridCoord, b: GridCoord): boolean {
  return a.x === b.x && a.y === b.y;
}

export type TerrainType =
  | 'meadow'
  | 'forest_floor'
  | 'rocky_ground'
  | 'mountain'
  | 'water'
  | 'dirt_road'
  | 'cobble_road';

export type ResourceNodeType = 'none' | 'timber_oak' | 'timber_spruce' | 'stone';

export type ResourceId = 'timber' | 'planks' | 'stone';

export interface ResourceAmount {
  resourceId: ResourceId;
  amount: number;
}

export interface GridCell {
  x: number;
  y: number;
  terrain: TerrainType;
  elevation: number; // 0..14 (water < 0.85, meadow ~1.2..2.2, hills ~2.5..4.5, alpine mountain ~5..13)
  resourceNode: ResourceNodeType;
  resourceAmount: number;
  buildingId: number; // -1 if none
  hasRoad: boolean;
  isCobbleRoad: boolean;
  decorSeed: number;
}

export type BuildingRole = 'headquarters' | 'gatherer' | 'processor';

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
  gatherKind?: 'timber' | 'stone';
  gatherRadius?: number;
  inputResourceId?: ResourceId;
  inputAmount?: number;
  outputResourceId?: ResourceId;
  outputAmount?: number;
  spritePath: string;
  buildableByPlayer: boolean;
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
  productivityPct: number; // Rolling 0..100% displayed on badge
  recentCycles: number[];  // 1 = worked, 0 = idle/waiting
  connectedToHq: boolean;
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
  attachedBuildingId: number; // -1 if junction flag
  connectedSegmentIds: number[];
  waitingGoods: GoodItem[];
}

export interface RoadSegment {
  id: number;
  flagAId: number;
  flagBId: number;
  pathCells: GridCoord[];
  isCobble: boolean;
  carrier: CarrierAgent;
}

export type CarrierState = 'idle_center' | 'to_pickup' | 'delivering';

export interface CarrierAgent {
  id: number;
  segmentId: number;
  progress: number;       // 0 = flagA, 1 = flagB
  targetProgress: number; // 0, 0.5, or 1
  facingRight: boolean;
  state: CarrierState;
  carriedGood: GoodItem | null;
  pickupFlagId: number;
  dropoffFlagId: number;
}

export type PlacementResult =
  | 'valid'
  | 'out_of_bounds'
  | 'blocked'
  | 'slope_too_steep'
  | 'entrance_blocked';
