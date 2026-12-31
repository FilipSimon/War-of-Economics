import type { GridCell, GridCoord, ResourceNodeType, TerrainType } from './types.ts';

function mulberry32(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a |= 0;
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function hash2(x: number, y: number, seed: number): number {
  let n = Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(seed, 1442695041);
  n = (n ^ (n >>> 13)) | 0;
  n = Math.imul(n, 1274126177);
  return ((n ^ (n >>> 16)) >>> 0) / 4294967296;
}

function valueNoise(x: number, y: number, seed: number): number {
  const xi = Math.floor(x);
  const yi = Math.floor(y);
  const xf = x - xi;
  const yf = y - yi;
  const u = xf * xf * (3 - 2 * xf);
  const v = yf * yf * (3 - 2 * yf);
  const a = hash2(xi, yi, seed);
  const b = hash2(xi + 1, yi, seed);
  const c = hash2(xi, yi + 1, seed);
  const d = hash2(xi + 1, yi + 1, seed);
  return (a * (1 - u) + b * u) * (1 - v) + (c * (1 - u) + d * u) * v;
}

export function fbm(x: number, y: number, seed: number, octaves = 4): number {
  let val = 0;
  let amp = 0.5;
  let freq = 1;
  let norm = 0;
  for (let i = 0; i < octaves; i++) {
    val += valueNoise(x * freq, y * freq, seed + i * 97) * amp;
    norm += amp;
    amp *= 0.5;
    freq *= 2.04;
  }
  return val / norm;
}

export const WATER_LEVEL = 0.86;

export class WorldGrid {
  readonly width: number;
  readonly height: number;
  readonly seed: number;
  readonly cells: GridCell[];
  readonly hqStartCoord: GridCoord;

  constructor(width = 80, height = 80, seed = 1348) {
    this.width = width;
    this.height = height;
    this.seed = seed;
    this.cells = new Array<GridCell>(width * height);
    this.hqStartCoord = { x: Math.floor(width * 0.48), y: Math.floor(height * 0.50) };
    this.generate();
  }

  inBounds(x: number, y: number): boolean {
    return x >= 0 && y >= 0 && x < this.width && y < this.height;
  }

  getCell(x: number, y: number): GridCell {
    return this.cells[y * this.width + x];
  }

  tryGetCell(x: number, y: number): GridCell | null {
    if (!this.inBounds(x, y)) return null;
    return this.cells[y * this.width + x];
  }

  isBuildable(cell: GridCell): boolean {
    return (
      cell.terrain !== 'water' &&
      cell.terrain !== 'mountain' &&
      cell.buildingId < 0 &&
      !cell.hasRoad &&
      cell.resourceNode === 'none'
    );
  }

  sampleElevation(fx: number, fy: number): number {
    const cx = Math.max(0, Math.min(this.width - 1, fx));
    const cy = Math.max(0, Math.min(this.height - 1, fy));
    const x0 = Math.floor(cx);
    const y0 = Math.floor(cy);
    const x1 = Math.min(this.width - 1, x0 + 1);
    const y1 = Math.min(this.height - 1, y0 + 1);
    const tx = cx - x0;
    const ty = cy - y0;
    const e00 = this.getCell(x0, y0).elevation;
    const e10 = this.getCell(x1, y0).elevation;
    const e01 = this.getCell(x0, y1).elevation;
    const e11 = this.getCell(x1, y1).elevation;
    return (e00 * (1 - tx) + e10 * tx) * (1 - ty) + (e01 * (1 - tx) + e11 * tx) * ty;
  }

  private generate(): void {
    const rng = mulberry32(this.seed);
    const hx = this.hqStartCoord.x + 1.5;
    const hy = this.hqStartCoord.y + 1.5;

    // 1. Sculpt sunlit European valley: gentle rolling hills, western winding river + south pond, NE alpine mountains!
    for (let y = 0; y < this.height; y++) {
      for (let x = 0; x < this.width; x++) {
        // Sweeping western river channel (curved S-bend)
        const riverCenterX =
          this.width * 0.24 +
          Math.sin(y * 0.085 + 0.5) * 6.5 +
          Math.cos(y * 0.035) * 3.0;
        const distRiver = Math.abs(x - riverCenterX);
        const riverWidth = 2.6 + fbm(x * 0.08, y * 0.08, this.seed + 11, 2) * 1.4;

        // Small scenic lake/pond along lower-southwest bank
        const pondDx = (x - this.width * 0.28) / 7.5;
        const pondDy = (y - this.height * 0.80) / 5.5;
        const pondDist = Math.hypot(pondDx, pondDy);

        // Dramatic Alpine Mountain massif in North-East quadrant (just like classic Settlers!)
        const mDx = (x - this.width * 0.83) / 19;
        const mDy = (y - this.height * 0.16) / 16;
        const mDist = Math.hypot(mDx, mDy);
        const ridgeNoise = 1 - Math.abs(fbm(x * 0.09, y * 0.09, this.seed + 71, 4) * 2 - 1);
        const mountainHeight = Math.max(0, 1 - mDist) * (4.2 + ridgeNoise * 8.5);

        // Base gentle rolling meadow hills
        const baseHill = 1.42 + (fbm(x * 0.055, y * 0.055, this.seed + 3, 3) - 0.5) * 0.95;

        // Flatten buildable heartland gently around HQ
        const distHq = Math.hypot(x - hx, y - hy);
        const hqFlat = Math.max(0, 1 - distHq / 14);
        let elev = baseHill * (1 - hqFlat * 0.72) + 1.45 * (hqFlat * 0.72) + mountainHeight;

        // Carve river & pond smoothly
        const waterFactorRiver = Math.max(0, 1 - distRiver / (riverWidth + 2.4));
        const waterFactorPond = Math.max(0, 1 - pondDist / 1.25);
        const waterCarve = Math.max(waterFactorRiver, waterFactorPond);
        if (waterCarve > 0) {
          const smoothCarve = waterCarve * waterCarve * (3 - 2 * waterCarve);
          elev = elev * (1 - smoothCarve) + 0.18 * smoothCarve;
        }

        let terrain: TerrainType = 'meadow';
        if (elev < WATER_LEVEL) {
          terrain = 'water';
        } else if (elev > 3.65) {
          terrain = 'mountain';
        }

        this.cells[y * this.width + x] = {
          x,
          y,
          terrain,
          elevation: elev,
          resourceNode: 'none',
          resourceAmount: 0,
          buildingId: -1,
          hasRoad: false,
          isCobbleRoad: false,
          decorSeed: Math.floor(rng() * 100000)
        };
      }
    }

    // 2. Populate lush European forests (dense alpine Spruce woods on eastern/northern flanks + Oak groves in lowlands)
    for (let y = 2; y < this.height - 2; y++) {
      for (let x = 2; x < this.width - 2; x++) {
        const cell = this.getCell(x, y);
        if (cell.terrain !== 'meadow') continue;

        const distHq = Math.hypot(x - hx, y - hy);
        if (distHq < 9.5) continue; // Keep central village clearing open & welcoming!

        // Avoid placing trees directly in wet bank sand
        if (cell.elevation < WATER_LEVEL + 0.28) continue;

        const forestVal = fbm(x * 0.085, y * 0.085, this.seed + 201, 3);
        // Stronger spruce density toward eastern highlands and northern hills
        const spruceBias = Math.max(0, (x / this.width - 0.50) * 0.55) + Math.max(0, (0.45 - y / this.height) * 0.35);
        const oakCluster = fbm(x * 0.11 + 5.2, y * 0.11 + 1.9, this.seed + 313, 3);

        if (forestVal + spruceBias > 0.66) {
          cell.terrain = 'forest_floor';
          const density = Math.min(0.84, (forestVal + spruceBias - 0.62) * 2.4);
          if (rng() < density) {
            const isSpruce = cell.elevation > 1.72 || x > this.width * 0.56 || rng() < 0.72;
            cell.resourceNode = isSpruce ? 'timber_spruce' : 'timber_oak';
            cell.resourceAmount = 5;
          }
        } else if (oakCluster > 0.63) {
          cell.terrain = 'forest_floor';
          if (rng() < 0.62) {
            cell.resourceNode = rng() < 0.80 ? 'timber_oak' : 'timber_spruce';
            cell.resourceAmount = 5;
          }
        }
      }
    }

    // 3. Place rich Mineable Stone Quarries (3 distinct accessible deposits near village + mountain foothills!)
    const quarryCenters: Array<{ x: number; y: number; radius: number }> = [
      { x: this.hqStartCoord.x + 11, y: this.hqStartCoord.y + 8, radius: 3.3 },
      { x: this.hqStartCoord.x - 10, y: this.hqStartCoord.y - 11, radius: 3.2 },
      { x: Math.floor(this.width * 0.67), y: Math.floor(this.height * 0.32), radius: 3.8 },
      { x: Math.floor(this.width * 0.14), y: Math.floor(this.height * 0.24), radius: 3.0 }
    ];

    for (const q of quarryCenters) {
      for (let dy = -4; dy <= 4; dy++) {
        for (let dx = -4; dx <= 4; dx++) {
          const cx = q.x + dx;
          const cy = q.y + dy;
          const cell = this.tryGetCell(cx, cy);
          if (!cell || cell.terrain === 'water' || cell.terrain === 'mountain') continue;
          const d = Math.hypot(dx, dy);
          if (d <= q.radius) {
            cell.terrain = 'rocky_ground';
            if (d <= q.radius - 0.5 && rng() < 0.64) {
              cell.resourceNode = 'stone';
              cell.resourceAmount = 14;
            } else {
              cell.resourceNode = 'none';
              cell.resourceAmount = 0;
            }
          }
        }
      }
    }
  }
}
