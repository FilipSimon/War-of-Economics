import { BLUEPRINTS, getEntranceFlagCoord } from './blueprints.ts';
import { MAX_FLAG_QUEUE, type RoadNetwork } from './roadNetwork.ts';
import type {
  BuildingInstance,
  GoodItem,
  GridCell,
  GridCoord,
  PlacementResult,
  ResourceId
} from './types.ts';
import { WATER_LEVEL, type WorldGrid } from './worldGrid.ts';

export class EconomySystem {
  private readonly world: WorldGrid;
  private readonly roads: RoadNetwork;

  public readonly stockpile: Record<ResourceId, number> = {
    timber: 12,
    planks: 26,
    stone: 20,
    fish: 8
  };

  public readonly buildings: BuildingInstance[] = [];
  private readonly buildingsById = new Map<number, BuildingInstance>();
  private nextBuildingId = 1;
  private dispatchCooldown = 0;
  private saplingGrowTimer = 0;

  public hqBuilding: BuildingInstance | null = null;
  public territoryDirty = false;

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

  validatePlacement(blueprintId: string, origin: GridCoord, ignoreTerritory = false): PlacementResult {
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
        if (!ignoreTerritory && !cell.inTerritory) return 'outside_territory';
        if (!this.world.isBuildable(cell, ignoreTerritory) || this.roads.getFlagAt({ x: cx, y: cy })) {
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
    if (!ignoreTerritory && !flagCell.inTerritory) {
      return 'outside_territory';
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
    const ignoreTerr = bp.role === 'headquarters';
    if (this.validatePlacement(blueprintId, origin, ignoreTerr) !== 'valid') return null;

    const id = this.nextBuildingId++;
    const flagCoord = getEntranceFlagCoord(origin, bp);
    if (ignoreTerr) {
      // Ensure entrance cell is temporarily marked in territory before initial recompute
      const fc = this.world.tryGetCell(flagCoord.x, flagCoord.y);
      if (fc) fc.inTerritory = true;
    }

    const flag = this.roads.placeOrGetFlag(flagCoord, id);
    if (!flag) return null;

    for (let dy = 0; dy < bp.footprintH; dy++) {
      for (let dx = 0; dx < bp.footprintW; dx++) {
        this.world.getCell(origin.x + dx, origin.y + dy).buildingId = id;
      }
    }

    const hasOutdoorWorker = bp.role === 'gatherer' || bp.role === 'planter';
    const doorX = flagCoord.x + 0.5;
    const doorY = flagCoord.y + 0.1;

    const isDone = prebuilt || bp.role === 'headquarters';
    const instance: BuildingInstance = {
      id,
      blueprint: bp,
      origin: { x: origin.x, y: origin.y },
      entranceFlagId: flag.id,
      state: isDone ? 'active' : 'under_construction',
      constructionProgress: isDone ? 1 : 0,
      deliveredConstruction: { timber: 0, planks: 0, stone: 0, fish: 0 },
      inFlightConstruction: { timber: 0, planks: 0, stone: 0, fish: 0 },
      inputBuffer: { timber: 0, planks: 0, stone: 0, fish: 0 },
      inFlightInput: { timber: 0, planks: 0, stone: 0, fish: 0 },
      workTimer: 0,
      producedCount: 0,
      productivityPct: 100,
      recentCycles: [1, 1, 1, 1],
      connectedToHq: bp.role === 'headquarters',
      garrisonCount: isDone && bp.garrisonMax ? bp.garrisonMax : 0,
      fieldWorker: hasOutdoorWorker
        ? {
          state: 'inside',
          wx: doorX,
          wy: doorY,
          startX: doorX,
          startY: doorY,
          targetX: doorX,
          targetY: doorY,
          targetCell: null,
          progress: 0,
          timer: 0,
          carryingResource: null,
          facingRight: true
        }
        : null
    };

    this.buildings.push(instance);
    this.buildingsById.set(id, instance);
    if (bp.role === 'headquarters') {
      this.hqBuilding = instance;
    }

    if (isDone && bp.territoryRadius) {
      this.refreshTerritory();
    }

    return instance;
  }

  refreshTerritory(): void {
    const sources: Array<{ x: number; y: number; radius: number }> = [];
    for (const b of this.buildings) {
      if (b.state === 'under_construction') continue;
      if (b.blueprint.territoryRadius) {
        sources.push({
          x: b.origin.x + b.blueprint.footprintW * 0.5,
          y: b.origin.y + b.blueprint.footprintH * 0.5,
          radius: b.blueprint.territoryRadius
        });
      }
    }
    this.world.recomputeTerritory(sources);
    this.territoryDirty = true;
  }

  step(dt: number): void {
    this.dispatchCooldown -= dt;
    const canDispatch = this.dispatchCooldown <= 0;
    if (canDispatch) {
      this.dispatchCooldown = 0.8;
    }

    // Grow young saplings planted by Foresters into full harvestable trees!
    this.saplingGrowTimer += dt;
    if (this.saplingGrowTimer >= 1.5) {
      this.saplingGrowTimer = 0;
      for (const c of this.world.cells) {
        if ((c.resourceNode === 'timber_oak' || c.resourceNode === 'timber_spruce') && c.treeGrowth < 1.0) {
          c.treeGrowth = Math.min(1.0, c.treeGrowth + 0.045);
        }
      }
    }

    for (const b of this.buildings) {
      if (b.blueprint.role === 'headquarters') {
        b.connectedToHq = true;
        b.state = 'active';
        continue;
      }

      b.connectedToHq =
        this.hqBuilding !== null && this.roads.areConnected(b.entranceFlagId, this.hqBuilding.entranceFlagId);

      if (b.state === 'under_construction') {
        if (canDispatch && b.connectedToHq) {
          this.dispatchConstructionMaterials(b);
        }
        if (this.hasAllConstructionMaterials(b)) {
          b.constructionProgress += dt / Math.max(0.5, b.blueprint.constructionSeconds);
          if (b.constructionProgress >= 1) {
            b.constructionProgress = 1;
            b.state = b.connectedToHq ? 'active' : 'no_road';
            if (b.blueprint.garrisonMax) {
              b.garrisonCount = b.blueprint.garrisonMax;
            }
            if (b.blueprint.territoryRadius) {
              this.refreshTerritory();
            }
          }
        }
        continue;
      }

      if (!b.connectedToHq) {
        b.state = 'no_road';
        continue;
      }

      if (b.blueprint.role === 'military') {
        b.state = 'active';
        if (b.blueprint.garrisonMax && b.garrisonCount < b.blueprint.garrisonMax) {
          b.garrisonCount = b.blueprint.garrisonMax;
          this.refreshTerritory();
        }
        continue;
      }

      if (b.blueprint.role === 'gatherer') {
        this.stepFieldGatherer(b, dt);
      } else if (b.blueprint.role === 'planter') {
        this.stepForester(b, dt);
      } else if (b.blueprint.role === 'processor') {
        if (canDispatch) {
          this.dispatchProcessorInputs(b);
        }
        this.stepProcessor(b, dt);
      }
    }
  }

  private stepFieldGatherer(b: BuildingInstance, dt: number): void {
    const bp = b.blueprint;
    const fw = b.fieldWorker;
    const outRes = bp.outputResourceId;
    if (!fw || !outRes || !bp.gatherKind || !bp.gatherRadius) return;

    const flag = this.roads.getFlag(b.entranceFlagId);
    if (fw.state === 'inside') {
      if (!flag || flag.waitingGoods.length >= MAX_FLAG_QUEUE) {
        b.state = 'waiting_resources';
        return;
      }

      b.workTimer += dt;
      if (b.workTimer < 1.2) return;
      b.workTimer = 0;

      const target = this.findGatherTarget(b, bp.gatherKind, bp.gatherRadius);
      if (!target) {
        b.state = 'waiting_resources';
        this.recordCycle(b, 0);
        return;
      }

      b.state = 'active';
      fw.targetCell = { x: target.x, y: target.y };
      const rawTx = target.x + 0.5;
      const rawTy = target.y + 0.5;
      if (bp.gatherKind === 'water_fish') {
        fw.targetX = rawTx;
        fw.targetY = rawTy;
      } else {
        // Stand right beside the tree trunk or boulder face rather than inside its center!
        const dx = fw.startX - rawTx;
        const dy = fw.startY - rawTy;
        const len = Math.max(0.01, Math.hypot(dx, dy));
        fw.targetX = rawTx + (dx / len) * 0.44;
        fw.targetY = rawTy + (dy / len) * 0.44;
      }
      fw.progress = 0;
      fw.carryingResource = null;
      fw.state = 'walking_out';
      return;
    }

    const dist = Math.max(1, Math.hypot(fw.targetX - fw.startX, fw.targetY - fw.startY));
    const walkSpeed = 2.2 / dist;

    if (fw.state === 'walking_out') {
      fw.progress = Math.min(1, fw.progress + walkSpeed * dt);
      fw.wx = fw.startX + (fw.targetX - fw.startX) * fw.progress;
      fw.wy = fw.startY + (fw.targetY - fw.startY) * fw.progress;
      fw.facingRight = fw.targetX - fw.targetY >= fw.startX - fw.startY;
      if (fw.progress >= 1) {
        fw.state = 'working';
        fw.timer = 0;
      }
      return;
    }

    if (fw.state === 'working') {
      fw.timer += dt;
      const workDur = bp.gatherKind === 'water_fish' ? 3.6 : 2.6;
      if (fw.timer >= workDur) {
        // Harvest resource node
        if (fw.targetCell && bp.gatherKind !== 'water_fish') {
          const cell = this.world.tryGetCell(fw.targetCell.x, fw.targetCell.y);
          if (cell && cell.resourceAmount > 0) {
            cell.resourceAmount--;
            if (cell.resourceAmount <= 0) {
              cell.resourceNode = 'none';
            }
          }
        }
        fw.carryingResource = outRes;
        fw.progress = 0;
        fw.state = 'walking_back';
      }
      return;
    }

    if (fw.state === 'walking_back') {
      fw.progress = Math.min(1, fw.progress + walkSpeed * dt);
      fw.wx = fw.targetX + (fw.startX - fw.targetX) * fw.progress;
      fw.wy = fw.targetY + (fw.startY - fw.targetY) * fw.progress;
      fw.facingRight = fw.startX - fw.startY >= fw.targetX - fw.targetY;
      if (fw.progress >= 1) {
        fw.state = 'inside';
        fw.carryingResource = null;
        const outAmount = bp.outputAmount ?? 1;
        for (let i = 0; i < outAmount; i++) {
          this.sendProducedGood(b, outRes);
        }
        b.producedCount += outAmount;
        this.recordCycle(b, 1);
      }
    }
  }

  private stepForester(b: BuildingInstance, dt: number): void {
    const fw = b.fieldWorker;
    const radius = b.blueprint.gatherRadius ?? 7;
    if (!fw) return;

    if (fw.state === 'inside') {
      b.workTimer += dt;
      if (b.workTimer < b.blueprint.workIntervalSeconds) return;
      b.workTimer = 0;

      const plantSpot = this.findPlantSpot(b, radius);
      if (!plantSpot) {
        b.state = 'waiting_resources';
        this.recordCycle(b, 0);
        return;
      }

      b.state = 'active';
      fw.targetCell = { x: plantSpot.x, y: plantSpot.y };
      fw.targetX = plantSpot.x + 0.5;
      fw.targetY = plantSpot.y + 0.5;
      fw.progress = 0;
      fw.state = 'walking_out';
      return;
    }

    const dist = Math.max(1, Math.hypot(fw.targetX - fw.startX, fw.targetY - fw.startY));
    const walkSpeed = 2.2 / dist;

    if (fw.state === 'walking_out') {
      fw.progress = Math.min(1, fw.progress + walkSpeed * dt);
      fw.wx = fw.startX + (fw.targetX - fw.startX) * fw.progress;
      fw.wy = fw.startY + (fw.targetY - fw.startY) * fw.progress;
      fw.facingRight = fw.targetX - fw.targetY >= fw.startX - fw.startY;
      if (fw.progress >= 1) {
        fw.state = 'working';
        fw.timer = 0;
      }
      return;
    }

    if (fw.state === 'working') {
      fw.timer += dt;
      if (fw.timer >= 1.6) {
        if (fw.targetCell) {
          const cell = this.world.tryGetCell(fw.targetCell.x, fw.targetCell.y);
          if (cell && this.world.isBuildable(cell, true) && !this.roads.getFlagAt(fw.targetCell)) {
            cell.resourceNode = (cell.decorSeed & 1) === 0 ? 'timber_spruce' : 'timber_oak';
            cell.resourceAmount = 5;
            cell.treeGrowth = 0.24; // Starts as cute sapling and grows into full tree!
          }
        }
        fw.progress = 0;
        fw.state = 'walking_back';
      }
      return;
    }

    if (fw.state === 'walking_back') {
      fw.progress = Math.min(1, fw.progress + walkSpeed * dt);
      fw.wx = fw.targetX + (fw.startX - fw.targetX) * fw.progress;
      fw.wy = fw.targetY + (fw.startY - fw.targetY) * fw.progress;
      fw.facingRight = fw.startX - fw.startY >= fw.targetX - fw.targetY;
      if (fw.progress >= 1) {
        fw.state = 'inside';
        b.producedCount++;
        this.recordCycle(b, 1);
      }
    }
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
        return;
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
    if (!target || target.blueprint.role === 'headquarters') {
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

  private findGatherTarget(
    b: BuildingInstance,
    kind: 'timber' | 'stone' | 'water_fish',
    radius: number
  ): GridCell | null {
    const cx = b.origin.x + Math.floor(b.blueprint.footprintW / 2);
    const cy = b.origin.y + Math.floor(b.blueprint.footprintH / 2);
    let best: GridCell | null = null;
    let bestDistSq = Infinity;

    for (let dy = -radius; dy <= radius; dy++) {
      for (let dx = -radius; dx <= radius; dx++) {
        const dSq = dx * dx + dy * dy;
        if (dSq > radius * radius || dSq >= bestDistSq) continue;
        const cell = this.world.tryGetCell(cx + dx, cy + dy);
        if (!cell) continue;

        if (kind === 'water_fish') {
          // Sandy shoreline tile adjacent to river/lagoon water!
          if (cell.terrain !== 'water' && cell.elevation < WATER_LEVEL + 0.48) {
            const adjWater =
              this.world.tryGetCell(cell.x - 1, cell.y)?.terrain === 'water' ||
              this.world.tryGetCell(cell.x + 1, cell.y)?.terrain === 'water' ||
              this.world.tryGetCell(cell.x, cell.y - 1)?.terrain === 'water' ||
              this.world.tryGetCell(cell.x, cell.y + 1)?.terrain === 'water';
            if (adjWater) {
              best = cell;
              bestDistSq = dSq;
            }
          }
        } else if (kind === 'timber') {
          if (
            (cell.resourceNode === 'timber_oak' || cell.resourceNode === 'timber_spruce') &&
            cell.resourceAmount > 0 &&
            cell.treeGrowth >= 0.75
          ) {
            best = cell;
            bestDistSq = dSq;
          }
        } else if (kind === 'stone') {
          if (cell.resourceNode === 'stone' && cell.resourceAmount > 0) {
            best = cell;
            bestDistSq = dSq;
          }
        }
      }
    }
    return best;
  }

  private findPlantSpot(b: BuildingInstance, radius: number): GridCell | null {
    const cx = b.origin.x + Math.floor(b.blueprint.footprintW / 2);
    const cy = b.origin.y + Math.floor(b.blueprint.footprintH / 2);
    const candidates: GridCell[] = [];

    for (let dy = -radius; dy <= radius; dy++) {
      for (let dx = -radius; dx <= radius; dx++) {
        const dSq = dx * dx + dy * dy;
        if (dSq < 4 || dSq > radius * radius) continue;
        const cell = this.world.tryGetCell(cx + dx, cy + dy);
        if (!cell) continue;
        if (!this.world.isBuildable(cell, false)) continue;
        if (cell.elevation < WATER_LEVEL + 0.30) continue;
        if (this.roads.getFlagAt({ x: cell.x, y: cell.y })) continue;
        candidates.push(cell);
      }
    }

    if (candidates.length === 0) return null;
    const pickIdx = (b.producedCount * 7 + b.id * 13) % candidates.length;
    return candidates[pickIdx];
  }

  private recordCycle(b: BuildingInstance, worked: number): void {
    b.recentCycles.push(worked);
    if (b.recentCycles.length > 6) b.recentCycles.shift();
    const sum = b.recentCycles.reduce((acc, v) => acc + v, 0);
    b.productivityPct = Math.round((sum / b.recentCycles.length) * 100);
  }
}

