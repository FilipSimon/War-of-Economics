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

  constructor(seed = 1348, setupStarterHamlet = true) {
    this.world = new WorldGrid(80, 80, seed);
    this.roads = new RoadNetwork(this.world);
    this.economy = new EconomySystem(this.world, this.roads);

    // Place Headquarters castle in the central valley
    const hq = this.economy.tryPlaceBuilding('headquarters', this.world.hqStartCoord, true);

    if (setupStarterHamlet && hq) {
      this.setupLivingStarterVillage(hq.origin.x, hq.origin.y, hq.entranceFlagId);
    }
  }

  private setupLivingStarterVillage(hx: number, hy: number, hqFlagId: number): void {
    // Find valid spots around HQ for a lively starting Settlers-2 hamlet (Woodcutter + Sawmill + Stonecutter)
    const wc = this.placeNear('woodcutter', hx + 5, hy - 5, 6);
    const sm = this.placeNear('sawmill', hx - 6, hy + 2, 6);
    const sc = this.placeNear('stonecutter', hx + 6, hy + 5, 6);

    // Add a central crossroads junction flag south of HQ so roads branch naturally!
    const junction = this.roads.placeOrGetFlag({ x: hx + 1, y: hy + 6 }, -1);
    const hqFlag = this.roads.getFlag(hqFlagId);

    if (hqFlag && junction) {
      this.roads.tryBuildAutoRoad(hqFlag.id, junction.coord);
    }
    if (wc && hqFlag) {
      const wf = this.roads.getFlag(wc.entranceFlagId);
      if (wf) this.roads.tryBuildAutoRoad(hqFlag.id, wf.coord);
    }
    if (sm && junction) {
      const sf = this.roads.getFlag(sm.entranceFlagId);
      if (sf) this.roads.tryBuildAutoRoad(junction.id, sf.coord);
    }
    if (sc && junction) {
      const scf = this.roads.getFlag(sc.entranceFlagId);
      if (scf) this.roads.tryBuildAutoRoad(junction.id, scf.coord);
    }

    // Warm up 12 seconds of simulation so goods & carriers are visibly flowing from frame 1!
    for (let i = 0; i < 120; i++) {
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
