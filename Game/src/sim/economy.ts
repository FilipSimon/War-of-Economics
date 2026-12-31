import { BLUEPRINTS, getEntranceFlagCoord } from './blueprints.ts';
import { MAX_FLAG_QUEUE, type RoadNetwork } from './roadNetwork.ts';
import type {
  BuildingBlueprint,
  BuildingInstance,
  GoodItem,
  GridCoord,
  PlacementResult,
  ResourceId
} from './types.ts';
import type { WorldGrid } from './worldGrid.ts';

export class EconomySystem {
  private readonly world: WorldGrid;
  private readonly roads: RoadNetwork;

  public readonly stockpile: Record<ResourceId, number> = {
    timber: 10,
    planks: 24,
    stone: 16
  };

  public readonly buildings: BuildingInstance[] = [];
  private readonly buildingsById = new Map<number, BuildingInstance>();
  private nextBuildingId = 1;
  private dispatchCooldown = 0;

  public hqBuilding: BuildingInstance | null = null;

  constructor(world: WorldGrid, roads: RoadNetwork) {
    this.world = world;
    this.roads = roads;
    this.roads.onGoodDelivered = (good) => this.handleGoodDelivered(good);
  }

  getBuilding(id: number): BuildingInstance | null {
    return this.buildingsById.get(id) ?? null;
  }

  getBuildingAtCell(x: number, y: number): BuildingInstance | null {
    const cell = this.world.tryGetCell(x, y);
    if (!cell || cell.buildingId < 0) return null;
    return this.getBuilding(cell.buildingId);
  }

  validatePlacement(blueprintId: string, origin: GridCoord): PlacementResult {
    const bp = BLUEPRINTS[blueprintId];
    if (!bp) return 'blocked';

    let minElev = Infinity;
    let maxElev = -Infinity;

    for (let dy = 0; dy < bp.footprintH; dy++) {
      for (let dx = 0; dx < bp.footprintW; dx++) {
        const cx = origin.x + dx;
        const cy = origin.y + dy;
        const cell = this.world.tryGetCell(cx, cy);
        if (!cell) return 'out_of_bounds';
        if (!this.world.isBuildable(cell) || this.roads.getFlagAt({ x: cx, y: cy })) {
          return 'blocked';
        }
        if (cell.elevation < minElev) minElev = cell.elevation;
        if (cell.elevation > maxElev) maxElev = cell.elevation;
      }
    }

    if (maxElev - minElev > bp.maxSlopeDelta) {
      return 'slope_too_steep';
    }

    const flagCoord = getEntranceFlagCoord(origin, bp);
    const flagCell = this.world.tryGetCell(flagCoord.x, flagCoord.y);
    if (!flagCell || flagCell.terrain === 'water' || flagCell.terrain === 'mountain' || flagCell.buildingId >= 0) {
      return 'entrance_blocked';
    }
    const existingFlag = this.roads.getFlagAt(flagCoord);
    if (existingFlag && existingFlag.attachedBuildingId >= 0) {
      return 'entrance_blocked';
    }
    if (!existingFlag && flagCell.resourceNode !== 'none') {
      return 'entrance_blocked';
    }

    return 'valid';
  }

  tryPlaceBuilding(blueprintId: string, origin: GridCoord, prebuilt = false): BuildingInstance | null {
    const bp = BLUEPRINTS[blueprintId];
    if (!bp) return null;
    if (this.validatePlacement(blueprintId, origin) !== 'valid') return null;

    const id = this.nextBuildingId++;
    const flagCoord = getEntranceFlagCoord(origin, bp);
    const flag = this.roads.placeOrGetFlag(flagCoord, id);
    if (!flag) return null;

    for (let dy = 0; dy < bp.footprintH; dy++) {
      for (let dx = 0; dx < bp.footprintW; dx++) {
        const cell = this.world.getCell(origin.x + dx, origin.y + dy);
        cell.buildingId = id;
      }
    }

    const instance: BuildingInstance = {
      id,
      blueprint: bp,
      origin: { x: origin.x, y: origin.y },
      entranceFlagId: flag.id,
      state: prebuilt || bp.role === 'headquarters' ? 'active' : 'under_construction',
      constructionProgress: prebuilt || bp.role === 'headquarters' ? 1 : 0,
      deliveredConstruction: { timber: 0, planks: 0, stone: 0 },
      inFlightConstruction: { timber: 0, planks: 0, stone: 0 },
      inputBuffer: { timber: 0, planks: 0, stone: 0 },
      inFlightInput: { timber: 0, planks: 0, stone: 0 },
      workTimer: 0,
      producedCount: 0,
      productivityPct: 100,
      recentCycles: [1, 1, 1, 1],
      connectedToHq: bp.role === 'headquarters'
    };

    this.buildings.push(instance);
    this.buildingsById.set(id, instance);
    if (bp.role === 'headquarters') {
      this.hqBuilding = instance;
    }

    return instance;
  }

  step(dt: number): void {
    this.dispatchCooldown -= dt;
    const canDispatch = this.dispatchCooldown <= 0;
    if (canDispatch) {
      this.dispatchCooldown = 0.85;
    }

    for (const b of this.buildings) {
      if (b.blueprint.role === 'headquarters') {
        b.connectedToHq = true;
        b.state = 'active';
        continue;
      }

      b.connectedToHq = this.hqBuilding !== null && this.roads.areConnected(b.entranceFlagId, this.hqBuilding.entranceFlagId);

      if (b.state === 'under_construction') {
        if (canDispatch && b.connectedToHq) {
          this.dispatchConstructionMaterials(b);
        }
        if (this.hasAllConstructionMaterials(b)) {
          b.constructionProgress += dt / Math.max(0.5, b.blueprint.constructionSeconds);
          if (b.constructionProgress >= 1) {
            b.constructionProgress = 1;
            b.state = b.connectedToHq ? 'active' : 'no_road';
          }
        }
        continue;
      }

      if (!b.connectedToHq) {
        b.state = 'no_road';
        continue;
      }

      if (b.blueprint.role === 'gatherer') {
        this.stepGatherer(b, dt);
      } else if (b.blueprint.role === 'processor') {
        if (canDispatch) {
          this.dispatchProcessorInputs(b);
        }
        this.stepProcessor(b, dt);
      }
    }
  }

  private stepGatherer(b: BuildingInstance, dt: number): void {
    const bp = b.blueprint;
    const outRes = bp.outputResourceId;
    if (!outRes || !bp.gatherKind || !bp.gatherRadius) return;

    const flag = this.roads.getFlag(b.entranceFlagId);
    if (!flag || flag.waitingGoods.length >= MAX_FLAG_QUEUE) {
      b.state = 'waiting_resources';
      return;
    }

    const nearest = this.findNearestResourceNode(b, bp.gatherKind, bp.gatherRadius);
    if (!nearest) {
      b.state = 'waiting_resources';
      b.workTimer += dt;
      if (b.workTimer >= bp.workIntervalSeconds) {
        b.workTimer = 0;
        this.recordCycle(b, 0);
      }
      return;
    }

    b.state = 'active';
    b.workTimer += dt;
    if (b.workTimer < bp.workIntervalSeconds) return;
    b.workTimer = 0;

    nearest.resourceAmount = Math.max(0, nearest.resourceAmount - 1);
    if (nearest.resourceAmount === 0) {
      nearest.resourceNode = 'none';
    }

    const outAmount = bp.outputAmount ?? 1;
    for (let i = 0; i < outAmount; i++) {
      this.sendProducedGood(b, outRes);
    }
    b.producedCount += outAmount;
    this.recordCycle(b, 1);
  }

  private stepProcessor(b: BuildingInstance, dt: number): void {
    const bp = b.blueprint;
    const inRes = bp.inputResourceId;
    const outRes = bp.outputResourceId;
    if (!inRes || !outRes) return;

    const need = bp.inputAmount ?? 1;
    const flag = this.roads.getFlag(b.entranceFlagId);
    if (b.inputBuffer[inRes] < need || !flag || flag.waitingGoods.length >= MAX_FLAG_QUEUE) {
      b.state = 'waiting_resources';
      b.workTimer += dt;
      if (b.workTimer >= bp.workIntervalSeconds) {
        b.workTimer = 0;
        this.recordCycle(b, 0);
      }
      return;
    }

    b.state = 'active';
    b.workTimer += dt;
    if (b.workTimer < bp.workIntervalSeconds) return;
    b.workTimer = 0;

    b.inputBuffer[inRes] -= need;
    const outAmount = bp.outputAmount ?? 1;
    for (let i = 0; i < outAmount; i++) {
      this.sendProducedGood(b, outRes);
    }
    b.producedCount += outAmount;
    this.recordCycle(b, 1);
  }

  private sendProducedGood(producer: BuildingInstance, resourceId: ResourceId): void {
    // Prefer routing directly to a connected processor that needs this input (e.g. Woodcutter -> Sawmill!)
    for (const target of this.buildings) {
      if (target.id === producer.id || target.state === 'under_construction') continue;
      if (target.blueprint.role !== 'processor') continue;
      if (target.blueprint.inputResourceId !== resourceId) continue;
      const queued = target.inputBuffer[resourceId] + target.inFlightInput[resourceId];
      if (queued >= 3) continue;
      if (!this.roads.areConnected(producer.entranceFlagId, target.entranceFlagId)) continue;

      const sent = this.roads.dispatchGood(resourceId, producer.entranceFlagId, target.entranceFlagId, target.id, false);
      if (sent) {
        target.inFlightInput[resourceId]++;
        return;
      }
    }

    // Otherwise ship to Headquarters stockpile!
    if (this.hqBuilding) {
      this.roads.dispatchGood(resourceId, producer.entranceFlagId, this.hqBuilding.entranceFlagId, this.hqBuilding.id, false);
    }
  }

  private dispatchConstructionMaterials(b: BuildingInstance): void {
    if (!this.hqBuilding) return;
    for (const cost of b.blueprint.constructionCosts) {
      const covered = b.deliveredConstruction[cost.resourceId] + b.inFlightConstruction[cost.resourceId];
      if (covered >= cost.amount) continue;
      if (this.stockpile[cost.resourceId] <= 0) continue;

      const sent = this.roads.dispatchGood(
        cost.resourceId,
        this.hqBuilding.entranceFlagId,
        b.entranceFlagId,
        b.id,
        true
      );
      if (sent) {
        this.stockpile[cost.resourceId]--;
        b.inFlightConstruction[cost.resourceId]++;
        return; // Dispatch 1 unit per tick interval so flags don't flood
      }
    }
  }

  private dispatchProcessorInputs(b: BuildingInstance): void {
    if (!this.hqBuilding) return;
    const inRes = b.blueprint.inputResourceId;
    if (!inRes) return;
    const queued = b.inputBuffer[inRes] + b.inFlightInput[inRes];
    if (queued >= 2) return;
    if (this.stockpile[inRes] <= 0) return;

    const sent = this.roads.dispatchGood(
      inRes,
      this.hqBuilding.entranceFlagId,
      b.entranceFlagId,
      b.id,
      false
    );
    if (sent) {
      this.stockpile[inRes]--;
      b.inFlightInput[inRes]++;
    }
  }

  private handleGoodDelivered(good: GoodItem): void {
    const target = this.getBuilding(good.targetBuildingId);
    if (!target) {
      this.stockpile[good.resourceId]++;
      return;
    }

    if (target.blueprint.role === 'headquarters') {
      this.stockpile[good.resourceId]++;
      return;
    }

    if (good.forConstruction) {
      target.inFlightConstruction[good.resourceId] = Math.max(0, target.inFlightConstruction[good.resourceId] - 1);
      target.deliveredConstruction[good.resourceId]++;
    } else {
      target.inFlightInput[good.resourceId] = Math.max(0, target.inFlightInput[good.resourceId] - 1);
      target.inputBuffer[good.resourceId]++;
    }
  }

  private hasAllConstructionMaterials(b: BuildingInstance): boolean {
    for (const cost of b.blueprint.constructionCosts) {
      if (b.deliveredConstruction[cost.resourceId] < cost.amount) return false;
    }
    return true;
  }

  private findNearestResourceNode(b: BuildingInstance, kind: 'timber' | 'stone', radius: number) {
    const cx = b.origin.x + Math.floor(b.blueprint.footprintW / 2);
    const cy = b.origin.y + Math.floor(b.blueprint.footprintH / 2);
    let best = null;
    let bestDistSq = Infinity;

    for (let dy = -radius; dy <= radius; dy++) {
      for (let dx = -radius; dx <= radius; dx++) {
        const dSq = dx * dx + dy * dy;
        if (dSq > radius * radius || dSq >= bestDistSq) continue;
        const cell = this.world.tryGetCell(cx + dx, cy + dy);
        if (!cell || cell.resourceAmount <= 0) continue;
        const match =
          kind === 'timber'
            ? cell.resourceNode === 'timber_oak' || cell.resourceNode === 'timber_spruce'
            : cell.resourceNode === 'stone';
        if (match) {
          best = cell;
          bestDistSq = dSq;
        }
      }
    }
    return best;
  }

  private recordCycle(b: BuildingInstance, worked: number): void {
    b.recentCycles.push(worked);
    if (b.recentCycles.length > 6) b.recentCycles.shift();
    const sum = b.recentCycles.reduce((acc, v) => acc + v, 0);
    b.productivityPct = Math.round((sum / b.recentCycles.length) * 100);
  }
}
