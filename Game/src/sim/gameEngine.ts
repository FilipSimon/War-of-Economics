import { EconomySystem } from './economy.ts';
import { RoadNetwork } from './roadNetwork.ts';
import { WorldGrid } from './worldGrid.ts';

export class GameEngine {
  public readonly world: WorldGrid;
  public readonly roads: RoadNetwork;
  public readonly economy: EconomySystem;

  public speedMultiplier = 1;
  public simTime = 0;
  public totalTicks = 0;

  private accumulator = 0;
  private readonly fixedDt = 0.1;

  constructor(seed = 1348, setupStarterSettlement = true) {
    this.world = new WorldGrid(84, 84, seed);
    this.roads = new RoadNetwork(this.world);
    this.economy = new EconomySystem(this.world, this.roads);

    const hq = this.economy.tryPlaceBuilding('headquarters', this.world.hqStartCoord, true);

    if (setupStarterSettlement && hq) {
      this.setupIdyllicStarterSettlement(hq.origin.x, hq.origin.y, hq.entranceFlagId);
    }
  }

  private setupIdyllicStarterSettlement(hx: number, hy: number, hqFlagId: number): void {
    // Build an organic, living Settlers-2 medieval settlement:
    // Hrad + Dřevorubec + Lesník + Pila + Kameník + Strážnice + Rybář u řeky!
    const wc = this.placeNear('woodcutter', hx + 6, hy - 5, 6);
    const fr = this.placeNear('forester', hx + 9, hy - 2, 6);
    const sm = this.placeNear('sawmill', hx - 5, hy + 1, 6);
    const sc = this.placeNear('stonecutter', hx + 6, hy + 5, 6);
    const gh = this.placeNear('guardhouse', hx + 8, hy - 9, 6);
    const fh = this.placeNear('fisherman', hx - 12, hy + 2, 7);

    const hqFlag = this.roads.getFlag(hqFlagId);
    // Natural intermediate flags like a real Settlers 2 road network!
    const eastJunc = this.roads.placeOrGetFlag({ x: hx + 5, y: hy + 2 }, -1);
    const northEastJunc = this.roads.placeOrGetFlag({ x: hx + 6, y: hy - 2 }, -1);
    const westJunc = this.roads.placeOrGetFlag({ x: hx - 3, y: hy + 4 }, -1);

    if (hqFlag && eastJunc) {
      const seg = this.roads.tryBuildAutoRoad(hqFlag.id, eastJunc.coord);
      if (seg) this.roads.upgradeRoadToCobble(seg.id); // Main castle avenue paved with cobbles!
    }
    if (eastJunc && northEastJunc) this.roads.tryBuildAutoRoad(eastJunc.id, northEastJunc.coord);
    if (hqFlag && westJunc) {
      const seg = this.roads.tryBuildAutoRoad(hqFlag.id, westJunc.coord);
      if (seg) this.roads.upgradeRoadToCobble(seg.id);
    }

    if (wc && northEastJunc) {
      const f = this.roads.getFlag(wc.entranceFlagId);
      if (f) this.roads.tryBuildAutoRoad(northEastJunc.id, f.coord);
    }
    if (fr && northEastJunc) {
      const f = this.roads.getFlag(fr.entranceFlagId);
      if (f) this.roads.tryBuildAutoRoad(northEastJunc.id, f.coord);
    }
    if (gh && wc) {
      const f1 = this.roads.getFlag(wc.entranceFlagId);
      const f2 = this.roads.getFlag(gh.entranceFlagId);
      if (f1 && f2) this.roads.tryBuildAutoRoad(f1.id, f2.coord);
    }
    if (sc && eastJunc) {
      const f = this.roads.getFlag(sc.entranceFlagId);
      if (f) this.roads.tryBuildAutoRoad(eastJunc.id, f.coord);
    }
    if (sm && westJunc) {
      const f = this.roads.getFlag(sm.entranceFlagId);
      if (f) this.roads.tryBuildAutoRoad(westJunc.id, f.coord);
    }
    if (fh && westJunc) {
      const f = this.roads.getFlag(fh.entranceFlagId);
      if (f) this.roads.tryBuildAutoRoad(westJunc.id, f.coord);
    }

    // Advance 18 seconds so outdoor woodcutters, foresters, stonecutters, fishermen & road carriers are all bustling!
    for (let i = 0; i < 180; i++) {
      this.stepFixed(this.fixedDt);
    }
  }

  private placeNear(blueprintId: string, targetX: number, targetY: number, maxRadius: number) {
    for (let r = 0; r <= maxRadius; r++) {
      for (let dy = -r; dy <= r; dy++) {
        for (let dx = -r; dx <= r; dx++) {
          if (Math.abs(dx) !== r && Math.abs(dy) !== r) continue;
          const b = this.economy.tryPlaceBuilding(blueprintId, { x: targetX + dx, y: targetY + dy }, true);
          if (b) return b;
        }
      }
    }
    return null;
  }

  update(frameDtSeconds: number): void {
    if (this.speedMultiplier <= 0) return;
    const clamped = Math.min(0.25, Math.max(0, frameDtSeconds));
    this.accumulator += clamped * this.speedMultiplier;

    let guard = 0;
    while (this.accumulator >= this.fixedDt && guard < 12) {
      this.stepFixed(this.fixedDt);
      this.accumulator -= this.fixedDt;
      guard++;
    }
  }

  stepFixed(dt: number): void {
    this.simTime += dt;
    this.totalTicks++;
    this.roads.step(dt);
    this.economy.step(dt);
  }
}
