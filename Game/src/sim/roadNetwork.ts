import { findGridPath } from './pathfinder.ts';
import {
  coordKey,
  type CarrierAgent,
  type FlagNode,
  type GoodItem,
  type GridCoord,
  type ResourceId,
  type RoadSegment
} from './types.ts';
import type { WorldGrid } from './worldGrid.ts';

export const MAX_FLAG_QUEUE = 8;

export interface DeliveredGoodCallback {
  (good: GoodItem): void;
}

export class RoadNetwork {
  private readonly world: WorldGrid;
  private readonly flagsById = new Map<number, FlagNode>();
  private readonly flagsByCoord = new Map<string, FlagNode>();
  private readonly segmentsById = new Map<number, RoadSegment>();
  private readonly segments: RoadSegment[] = [];
  private readonly roadCells = new Set<string>();

  private nextFlagId = 1;
  private nextSegmentId = 1;
  private nextCarrierId = 1;
  private nextGoodId = 1;

  public totalGoodsDelivered = 0;
  public peakFlagQueue = 0;
  public onGoodDelivered: DeliveredGoodCallback | null = null;

  constructor(world: WorldGrid) {
    this.world = world;
  }

  get allFlags(): FlagNode[] {
    return Array.from(this.flagsById.values());
  }

  get allSegments(): RoadSegment[] {
    return this.segments;
  }

  getFlag(id: number): FlagNode | null {
    return this.flagsById.get(id) ?? null;
  }

  getFlagAt(coord: GridCoord): FlagNode | null {
    return this.flagsByCoord.get(coordKey(coord.x, coord.y)) ?? null;
  }

  getSegment(id: number): RoadSegment | null {
    return this.segmentsById.get(id) ?? null;
  }

  findSegmentAtCell(coord: GridCoord): RoadSegment | null {
    for (const seg of this.segments) {
      for (const c of seg.pathCells) {
        if (c.x === coord.x && c.y === coord.y) return seg;
      }
    }
    return null;
  }

  placeOrGetFlag(coord: GridCoord, attachedBuildingId = -1): FlagNode | null {
    const key = coordKey(coord.x, coord.y);
    const existing = this.flagsByCoord.get(key);
    if (existing) {
      if (attachedBuildingId >= 0 && existing.attachedBuildingId < 0) {
        existing.attachedBuildingId = attachedBuildingId;
      }
      return existing;
    }

    const cell = this.world.tryGetCell(coord.x, coord.y);
    if (!cell || cell.terrain === 'water' || cell.terrain === 'mountain' || cell.buildingId >= 0) {
      return null;
    }

    if (attachedBuildingId >= 0 && cell.resourceNode !== 'none') {
      cell.resourceNode = 'none';
      cell.resourceAmount = 0;
    } else if (cell.resourceNode !== 'none') {
      return null;
    }

    const flag: FlagNode = {
      id: this.nextFlagId++,
      coord: { x: coord.x, y: coord.y },
      attachedBuildingId,
      connectedSegmentIds: [],
      waitingGoods: []
    };

    this.flagsById.set(flag.id, flag);
    this.flagsByCoord.set(key, flag);
    cell.hasRoad = true;
    this.roadCells.add(key);
    return flag;
  }

  previewRoadPath(startFlagId: number, targetCoord: GridCoord): GridCoord[] | null {
    const startFlag = this.getFlag(startFlagId);
    if (!startFlag) return null;
    if (startFlag.coord.x === targetCoord.x && startFlag.coord.y === targetCoord.y) return null;

    const targetCell = this.world.tryGetCell(targetCoord.x, targetCoord.y);
    if (!targetCell || targetCell.terrain === 'water' || targetCell.terrain === 'mountain' || targetCell.buildingId >= 0) {
      return null;
    }
    if (!this.getFlagAt(targetCoord) && targetCell.resourceNode !== 'none') {
      return null;
    }

    return findGridPath(
      startFlag.coord,
      targetCoord,
      this.world.width,
      this.world.height,
      (x, y) => this.isRoadBuildableCell(x, y, startFlag.coord, targetCoord),
      (x, y) => this.getRoadBuildCost(x, y)
    );
  }

  tryBuildAutoRoad(startFlagId: number, targetCoord: GridCoord): RoadSegment | null {
    const startFlag = this.getFlag(startFlagId);
    if (!startFlag) return null;

    const path = this.previewRoadPath(startFlagId, targetCoord);
    if (!path || path.length < 2) return null;

    let endFlag = this.getFlagAt(targetCoord);
    if (!endFlag) {
      endFlag = this.placeOrGetFlag(targetCoord, -1);
      if (!endFlag) return null;
    }

    if (this.areDirectlyConnected(startFlag.id, endFlag.id)) {
      return null;
    }

    const segmentId = this.nextSegmentId++;
    const carrier: CarrierAgent = {
      id: this.nextCarrierId++,
      segmentId,
      progress: 0.5,
      targetProgress: 0.5,
      facingRight: true,
      state: 'idle_center',
      carriedGood: null,
      pickupFlagId: -1,
      dropoffFlagId: -1
    };

    const seg: RoadSegment = {
      id: segmentId,
      flagAId: startFlag.id,
      flagBId: endFlag.id,
      pathCells: path,
      isCobble: false,
      carrier
    };

    this.segmentsById.set(seg.id, seg);
    this.segments.push(seg);
    startFlag.connectedSegmentIds.push(seg.id);
    endFlag.connectedSegmentIds.push(seg.id);

    for (const c of path) {
      const cell = this.world.getCell(c.x, c.y);
      cell.hasRoad = true;
      this.roadCells.add(coordKey(c.x, c.y));
    }

    return seg;
  }

  upgradeRoadToCobble(segmentId: number): boolean {
    const seg = this.getSegment(segmentId);
    if (!seg || seg.isCobble) return false;
    seg.isCobble = true;
    for (const c of seg.pathCells) {
      const cell = this.world.getCell(c.x, c.y);
      cell.isCobbleRoad = true;
    }
    return true;
  }

  areConnected(flagAId: number, flagBId: number): boolean {
    if (flagAId === flagBId) return true;
    return this.findFlagRoute(flagAId, flagBId) !== null;
  }

  areDirectlyConnected(flagAId: number, flagBId: number): boolean {
    const flagA = this.getFlag(flagAId);
    if (!flagA) return false;
    for (const segId of flagA.connectedSegmentIds) {
      const seg = this.getSegment(segId);
      if (!seg) continue;
      if ((seg.flagAId === flagAId && seg.flagBId === flagBId) || (seg.flagAId === flagBId && seg.flagBId === flagAId)) {
        return true;
      }
    }
    return false;
  }

  findFlagRoute(fromFlagId: number, toFlagId: number): number[] | null {
    if (fromFlagId === toFlagId) return [];
    if (!this.flagsById.has(fromFlagId) || !this.flagsById.has(toFlagId)) return null;

    const dist = new Map<number, number>([[fromFlagId, 0]]);
    const prevFlag = new Map<number, number>();
    const prevSeg = new Map<number, number>();
    const visited = new Set<number>();
    const open: number[] = [fromFlagId];

    while (open.length > 0) {
      let bestIdx = 0;
      let bestCost = dist.get(open[0]) ?? Infinity;
      for (let i = 1; i < open.length; i++) {
        const c = dist.get(open[i]) ?? Infinity;
        if (c < bestCost) {
          bestCost = c;
          bestIdx = i;
        }
      }
      const curId = open.splice(bestIdx, 1)[0];
      if (visited.has(curId)) continue;
      visited.add(curId);

      if (curId === toFlagId) {
        const route: number[] = [];
        let node = toFlagId;
        while (node !== fromFlagId) {
          const segId = prevSeg.get(node)!;
          route.push(segId);
          node = prevFlag.get(node)!;
        }
        route.reverse();
        return route;
      }

      const curFlag = this.flagsById.get(curId)!;
      for (const segId of curFlag.connectedSegmentIds) {
        const seg = this.segmentsById.get(segId);
        if (!seg) continue;
        const otherId = seg.flagAId === curId ? seg.flagBId : seg.flagAId;
        if (visited.has(otherId)) continue;
        const otherFlag = this.flagsById.get(otherId)!;

        // Congestion-aware Dijkstra cost (prefers cobble roads & uncongested flags)
        const speedFactor = seg.isCobble ? 0.65 : 1.0;
        const edgeCost = seg.pathCells.length * speedFactor + otherFlag.waitingGoods.length * 2.2;
        const alt = bestCost + edgeCost;
        if (alt < (dist.get(otherId) ?? Infinity)) {
          dist.set(otherId, alt);
          prevFlag.set(otherId, curId);
          prevSeg.set(otherId, segId);
          open.push(otherId);
        }
      }
    }

    return null;
  }

  dispatchGood(
    resourceId: ResourceId,
    sourceFlagId: number,
    targetFlagId: number,
    targetBuildingId: number,
    forConstruction: boolean
  ): GoodItem | null {
    const srcFlag = this.getFlag(sourceFlagId);
    if (!srcFlag) return null;
    if (srcFlag.waitingGoods.length >= MAX_FLAG_QUEUE) return null;

    const route = this.findFlagRoute(sourceFlagId, targetFlagId);
    if (!route) return null;

    const good: GoodItem = {
      id: this.nextGoodId++,
      resourceId,
      sourceFlagId,
      targetFlagId,
      targetBuildingId,
      forConstruction,
      currentFlagId: sourceFlagId,
      routeSegmentIds: route,
      routeIndex: 0,
      inTransit: false
    };

    if (route.length === 0) {
      this.totalGoodsDelivered++;
      this.onGoodDelivered?.(good);
      return good;
    }

    srcFlag.waitingGoods.push(good);
    if (srcFlag.waitingGoods.length > this.peakFlagQueue) {
      this.peakFlagQueue = srcFlag.waitingGoods.length;
    }
    return good;
  }

  step(dt: number): void {
    for (const seg of this.segments) {
      this.stepCarrier(seg, dt);
    }
  }

  private stepCarrier(seg: RoadSegment, dt: number): void {
    const c = seg.carrier;
    const flagA = this.flagsById.get(seg.flagAId);
    const flagB = this.flagsById.get(seg.flagBId);
    if (!flagA || !flagB) return;

    const segLengthCells = Math.max(1.5, seg.pathCells.length - 1);
    const cellsPerSecond = seg.isCobble ? 3.5 : 2.35;
    const progressPerSec = cellsPerSecond / segLengthCells;

    if (c.state === 'idle_center') {
      const pickup = this.findWaitingJobForSegment(seg, flagA, flagB);
      if (pickup) {
        c.pickupFlagId = pickup.fromFlagId;
        c.dropoffFlagId = pickup.toFlagId;
        c.targetProgress = pickup.fromFlagId === seg.flagAId ? 0 : 1;
        c.state = 'to_pickup';
      } else if (Math.abs(c.progress - 0.5) > 0.01) {
        this.moveTowards(c, 0.5, progressPerSec * 0.85 * dt);
      }
      return;
    }

    if (c.state === 'to_pickup') {
      const arrived = this.moveTowards(c, c.targetProgress, progressPerSec * dt);
      if (!arrived) return;

      const pickupFlag = this.flagsById.get(c.pickupFlagId);
      const dropoffFlag = this.flagsById.get(c.dropoffFlagId);
      if (!pickupFlag || !dropoffFlag) {
        c.state = 'idle_center';
        return;
      }

      const goodIdx = pickupFlag.waitingGoods.findIndex(
        (g) => !g.inTransit && g.routeSegmentIds[g.routeIndex] === seg.id
      );

      if (goodIdx === -1) {
        c.state = 'idle_center';
        c.targetProgress = 0.5;
        return;
      }

      // Respect destination queue limit (unless final destination flag!)
      const candidate = pickupFlag.waitingGoods[goodIdx];
      const isFinalHop = candidate.routeIndex >= candidate.routeSegmentIds.length - 1;
      if (!isFinalHop && dropoffFlag.waitingGoods.length >= MAX_FLAG_QUEUE) {
        return; // Wait briefly until downstream flag clears
      }

      const [picked] = pickupFlag.waitingGoods.splice(goodIdx, 1);
      picked.inTransit = true;
      c.carriedGood = picked;
      c.targetProgress = c.dropoffFlagId === seg.flagAId ? 0 : 1;
      c.state = 'delivering';
      return;
    }

    if (c.state === 'delivering') {
      const arrived = this.moveTowards(c, c.targetProgress, progressPerSec * dt);
      if (!arrived) return;

      const good = c.carriedGood;
      c.carriedGood = null;

      if (good) {
        good.inTransit = false;
        good.currentFlagId = c.dropoffFlagId;
        good.routeIndex++;

        if (good.currentFlagId === good.targetFlagId || good.routeIndex >= good.routeSegmentIds.length) {
          this.totalGoodsDelivered++;
          this.onGoodDelivered?.(good);
        } else {
          const dropFlag = this.flagsById.get(c.dropoffFlagId);
          if (dropFlag) {
            dropFlag.waitingGoods.push(good);
            if (dropFlag.waitingGoods.length > this.peakFlagQueue) {
              this.peakFlagQueue = dropFlag.waitingGoods.length;
            }
          }
        }
      }

      // Immediately check for return cargo from this end before walking back to center!
      const nextJob = this.findWaitingJobForSegment(seg, flagA, flagB);
      if (nextJob) {
        c.pickupFlagId = nextJob.fromFlagId;
        c.dropoffFlagId = nextJob.toFlagId;
        c.targetProgress = nextJob.fromFlagId === seg.flagAId ? 0 : 1;
        c.state = 'to_pickup';
      } else {
        c.state = 'idle_center';
        c.targetProgress = 0.5;
      }
    }
  }

  private findWaitingJobForSegment(
    seg: RoadSegment,
    flagA: FlagNode,
    flagB: FlagNode
  ): { fromFlagId: number; toFlagId: number } | null {
    const aHas = flagA.waitingGoods.some(
      (g) => !g.inTransit && g.routeSegmentIds[g.routeIndex] === seg.id
    );
    const bHas = flagB.waitingGoods.some(
      (g) => !g.inTransit && g.routeSegmentIds[g.routeIndex] === seg.id
    );

    if (aHas && bHas) {
      return seg.carrier.progress <= 0.5
        ? { fromFlagId: flagA.id, toFlagId: flagB.id }
        : { fromFlagId: flagB.id, toFlagId: flagA.id };
    }
    if (aHas) return { fromFlagId: flagA.id, toFlagId: flagB.id };
    if (bHas) return { fromFlagId: flagB.id, toFlagId: flagA.id };
    return null;
  }

  private moveTowards(c: CarrierAgent, target: number, step: number): boolean {
    const diff = target - c.progress;
    if (Math.abs(diff) <= step) {
      c.progress = target;
      return true;
    }
    c.progress += Math.sign(diff) * step;
    c.facingRight = diff >= 0;
    return false;
  }

  private isRoadBuildableCell(x: number, y: number, start: GridCoord, goal: GridCoord): boolean {
    if ((x === start.x && y === start.y) || (x === goal.x && y === goal.y)) return true;
    const cell = this.world.tryGetCell(x, y);
    if (!cell) return false;
    if (cell.terrain === 'water' || cell.terrain === 'mountain' || cell.buildingId >= 0) return false;
    if (this.flagsByCoord.has(coordKey(x, y))) return false;
    if (cell.resourceNode !== 'none' && !cell.hasRoad) return false;
    return true;
  }

  private getRoadBuildCost(x: number, y: number): number {
    const cell = this.world.getCell(x, y);
    if (cell.hasRoad) return 0.72;
    if (cell.terrain === 'rocky_ground') return 1.25;
    if (cell.terrain === 'forest_floor') return 1.15;
    return 1.0;
  }
}
