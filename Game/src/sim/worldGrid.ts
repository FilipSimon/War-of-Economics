import type { GridCell, GridCoord, TerrainType } from './types.ts';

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

export function hash2(x: number, y: number, seed: number): number {
  let n = Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(seed, 1442695041);
  n = (n ^ (n >>> 13)) | 0;
  n = Math.imul(n, 1274126177);
  return ((n ^ (n >>> 16)) >>> 0) / 4294967296;
}

export function valueNoise(x: number, y: number, seed: number): number {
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
    freq *= 2.03;
  }
  return val / norm;
}

export function ridgedFbm(x: number, y: number, seed: number, octaves = 4): number {
  let val = 0;
  let amp = 0.5;
  let freq = 1;
  let norm = 0;
  for (let i = 0; i < octaves; i++) {
    const n = 1 - Math.abs(valueNoise(x * freq, y * freq, seed + i * 131) * 2 - 1);
    val += n * n * amp;
    norm += amp;
    amp *= 0.52;
    freq *= 2.07;
  }
  return val / norm;
}

export const WATER_LEVEL = 0.86;

export interface ContinuousLandscapeSample {
  elevation: number;
  waterDepth: number;      // > 0 inside river/lagoon
  mountainMask: number;    // 0..1 alpine rock intensity
  forestWeight: number;    // 0..1 mossy forest understory
  quarryWeight: number;    // 0..1 rocky quarry soil
}

export const QUARRY_CENTERS: ReadonlyArray<{ x: number; y: number; radius: number }> = [
  { x: 47, y: 49, radius: 2.7 },
  { x: 34, y: 31, radius: 2.6 },
  { x: 54, y: 29, radius: 3.0 },
  { x: 14, y: 22, radius: 2.5 }
];

/**
 * 100% continuous floating-point landscape evaluator shared between WorldGrid and the
 * per-pixel high-resolution landscape renderer (ZERO blocky grid edges!).
 */
export function evaluateLandscapeAt(
  gx: number,
  gy: number,
  width: number,
  height: number,
  seed: number
): ContinuousLandscapeSample {
  const hx = Math.floor(width * 0.46) + 1.5;
  const hy = Math.floor(height * 0.49) + 1.5;

  // 1. Winding Western Azure River + Tranquil Southern Lagoon (smooth continuous S-curve!)
  // Screen-left in isometric (gx - gy negative) corresponds to low gx / higher gy!
  const riverSpineX =
    width * 0.24 +
    Math.sin(gy * 0.082 + 0.4) * 5.8 +
    Math.cos(gy * 0.036) * 2.8;
  const riverHalfW = 2.55 + (fbm(gx * 0.09, gy * 0.09, seed + 11, 2) - 0.5) * 1.1;
  const distRiver = Math.abs(gx - riverSpineX);

  // Scenic lagoon/lake in the south-west (visible bottom-left on screen, like classic Settlers 2!)
  const lakeNoise = (fbm(gx * 0.12, gy * 0.12, seed + 19, 2) - 0.5) * 0.22;
  const lakeDx = (gx - width * 0.29) / 8.8;
  const lakeDy = (gy - height * 0.78) / 6.2;
  const lakeDist = Math.hypot(lakeDx, lakeDy) + lakeNoise;

  // 2. Sculpted North-East Alpine Mountain Massif (visible in upper-right valley view!)
  const mWarpX = (fbm(gx * 0.07, gy * 0.07, seed + 41, 2) - 0.5) * 4.5;
  const mWarpY = (fbm(gx * 0.07 + 9.1, gy * 0.07 + 3.4, seed + 43, 2) - 0.5) * 4.5;
  const mDx = (gx + mWarpX - width * 0.75) / 21.5;
  const mDy = (gy + mWarpY - height * 0.19) / 18.5;
  const mDist = Math.hypot(mDx, mDy);
  const mEnvelope = Math.max(0, 1 - mDist);
  const mSmooth = mEnvelope * mEnvelope * (3 - 2 * mEnvelope);
  const ridges = ridgedFbm(gx * 0.095, gy * 0.095, seed + 71, 4);
  const mountainHeight = mSmooth * (2.6 + ridges * 9.8);

  // 3. Gentle sunlit European rolling hills across the valley
  const rollingHills =
    1.44 +
    (fbm(gx * 0.048, gy * 0.048, seed + 3, 3) - 0.5) * 1.12 +
    (fbm(gx * 0.11, gy * 0.11, seed + 7, 2) - 0.5) * 0.28;

  // Gentle playable heartland around HQ castle
  const distHq = Math.hypot(gx - hx, gy - hy);
  const hqFlat = Math.max(0, 1 - distHq / 13.5);
  const hqSmooth = hqFlat * hqFlat * (3 - 2 * hqFlat);

  let elev = rollingHills * (1 - hqSmooth * 0.72) + 1.46 * (hqSmooth * 0.72) + mountainHeight;

  // Smooth river & lagoon channel carving
  const riverT = Math.max(0, 1 - distRiver / (riverHalfW + 2.5));
  const lakeT = Math.max(0, 1 - lakeDist / 1.18);
  const waterT = Math.max(riverT, lakeT);
  if (waterT > 0) {
    const carve = waterT * waterT * (3 - 2 * waterT);
    elev = elev * (1 - carve) + 0.14 * carve;
  }

  const waterDepth = Math.max(0, WATER_LEVEL - elev);
  const mountainMask = Math.max(0, Math.min(1, (elev - 2.85) / 1.85));

  // Continuous mossy forest understory weight
  let forestWeight = 0;
  if (waterDepth <= 0 && mountainMask < 0.45 && distHq > 7.5) {
    const fVal = fbm(gx * 0.082, gy * 0.082, seed + 201, 3);
    const eastNorthBias = Math.max(0, (gx / width - 0.48) * 0.52) + Math.max(0, (0.46 - gy / height) * 0.32);
    const oakGrove = fbm(gx * 0.105 + 5.2, gy * 0.105 + 1.9, seed + 313, 3);
    const w1 = Math.max(0, Math.min(1, (fVal + eastNorthBias - 0.60) * 4.2));
    const w2 = Math.max(0, Math.min(1, (oakGrove - 0.59) * 4.5));
    const clearFade = Math.max(0, Math.min(1, (distHq - 7.5) / 3.5));
    forestWeight = Math.max(w1, w2) * clearFade * (1 - mountainMask);
  }

  // Continuous rocky quarry ground weight
  let quarryWeight = 0;
  for (const q of QUARRY_CENTERS) {
    const d = Math.hypot(gx - q.x, gy - q.y);
    if (d < q.radius + 1.4) {
      const qw = Math.max(0, Math.min(1, 1 - (d - (q.radius - 0.8)) / 2.2));
      if (qw > quarryWeight) quarryWeight = qw;
    }
  }

  return {
    elevation: elev,
    waterDepth,
    mountainMask,
    forestWeight,
    quarryWeight
  };
}

export class WorldGrid {
  readonly width: number;
  readonly height: number;
  readonly seed: number;
  readonly cells: GridCell[];
  readonly hqStartCoord: GridCoord;

  constructor(width = 84, height = 84, seed = 1348) {
    this.width = width;
    this.height = height;
    this.seed = seed;
    this.cells = new Array<GridCell>(width * height);
    this.hqStartCoord = { x: Math.floor(width * 0.46), y: Math.floor(height * 0.49) };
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

  isBuildable(cell: GridCell, ignoreTerritory = false): boolean {
    return (
      (ignoreTerritory || cell.inTerritory) &&
      cell.terrain !== 'water' &&
      cell.terrain !== 'mountain' &&
      cell.buildingId < 0 &&
      !cell.hasRoad &&
      cell.resourceNode === 'none'
    );
  }

  sampleElevation(fx: number, fy: number): number {
    return evaluateLandscapeAt(fx, fy, this.width, this.height, this.seed).elevation;
  }

  recomputeTerritory(sources: Array<{ x: number; y: number; radius: number }>): void {
    for (const c of this.cells) {
      c.inTerritory = false;
      c.isBorderStone = false;
    }

    for (let y = 0; y < this.height; y++) {
      for (let x = 0; x < this.width; x++) {
        for (const s of sources) {
          const dx = x + 0.5 - s.x;
          const dy = y + 0.5 - s.y;
          if (dx * dx + dy * dy <= s.radius * s.radius) {
            this.cells[y * this.width + x].inTerritory = true;
            break;
          }
        }
      }
    }

    // Place Settlers-2 border stones cleanly along every 2nd frontier boundary cell (not underwater!)
    for (let y = 1; y < this.height - 1; y++) {
      for (let x = 1; x < this.width - 1; x++) {
        const c = this.getCell(x, y);
        if (!c.inTerritory || c.terrain === 'water') continue;
        const onEdge =
          !this.getCell(x - 1, y).inTerritory ||
          !this.getCell(x + 1, y).inTerritory ||
          !this.getCell(x, y - 1).inTerritory ||
          !this.getCell(x, y + 1).inTerritory;
        if (onEdge && (x + y) % 2 === 0) {
          c.isBorderStone = true;
        }
      }
    }
  }

  private generate(): void {
    const rng = mulberry32(this.seed);
    const hx = this.hqStartCoord.x + 1.5;
    const hy = this.hqStartCoord.y + 1.5;

    for (let y = 0; y < this.height; y++) {
      for (let x = 0; x < this.width; x++) {
        const s = evaluateLandscapeAt(x + 0.5, y + 0.5, this.width, this.height, this.seed);
        let terrain: TerrainType = 'meadow';
        if (s.waterDepth > 0) {
          terrain = 'water';
        } else if (s.elevation > 3.35) {
          terrain = 'mountain';
        } else if (s.quarryWeight > 0.45) {
          terrain = 'rocky_ground';
        } else if (s.forestWeight > 0.35) {
          terrain = 'forest_floor';
        }

        this.cells[y * this.width + x] = {
          x,
          y,
          terrain,
          elevation: s.elevation,
          waterDepth: s.waterDepth,
          resourceNode: 'none',
          resourceAmount: 0,
          treeGrowth: 1.0,
          buildingId: -1,
          hasRoad: false,
          isCobbleRoad: false,
          inTerritory: false,
          isBorderStone: false,
          decorSeed: Math.floor(rng() * 1000000)
        };
      }
    }

    // Lush dense Settlers-2 woodlands (deep alpine spruce forests + warm oak groves + scattered lone meadow trees!)
    for (let y = 2; y < this.height - 2; y++) {
      for (let x = 2; x < this.width - 2; x++) {
        const cell = this.getCell(x, y);
        if (cell.terrain === 'water' || cell.terrain === 'mountain' || cell.terrain === 'rocky_ground') continue;
        if (cell.elevation < WATER_LEVEL + 0.24) continue;

        const distHq = Math.hypot(x + 0.5 - hx, y + 0.5 - hy);
        if (distHq < 8.5) continue;

        const s = evaluateLandscapeAt(x + 0.5, y + 0.5, this.width, this.height, this.seed);
        if (s.forestWeight > 0.25) {
          const chance = Math.min(0.88, 0.35 + s.forestWeight * 0.65);
          if (rng() < chance) {
            const spruceProb = x > this.width * 0.50 || y < this.height * 0.42 ? 0.78 : 0.32;
            cell.resourceNode = rng() < spruceProb ? 'timber_spruce' : 'timber_oak';
            cell.resourceAmount = 5;
            cell.treeGrowth = 0.88 + rng() * 0.12;
          }
        } else if (distHq > 12 && rng() < 0.025) {
          // Picturesque lone meadow oak/spruce trees like in classic Settlers 2!
          cell.resourceNode = rng() < 0.7 ? 'timber_oak' : 'timber_spruce';
          cell.resourceAmount = 5;
          cell.treeGrowth = 0.9 + rng() * 0.1;
        }
      }
    }

    // Populate Mineable Granite Quarries (compact varied clusters: big central crag + smaller flanking boulders)
    for (const q of QUARRY_CENTERS) {
      for (let dy = -3; dy <= 3; dy++) {
        for (let dx = -3; dx <= 3; dx++) {
          const cell = this.tryGetCell(q.x + dx, q.y + dy);
          if (!cell || cell.terrain === 'water' || cell.terrain === 'mountain') continue;
          const d = Math.hypot(dx, dy);
          if (d <= 0.8 || (d <= q.radius - 0.3 && rng() < 0.52)) {
            cell.resourceNode = 'stone';
            cell.resourceAmount = 22;
            // Store distance factor in treeGrowth (0.68..1.25) for natural central-peak -> small-edge boulder sizing!
            cell.treeGrowth = Math.max(0.68, 1.24 - (d / Math.max(1, q.radius)) * 0.52);
          }
        }
      }
    }
  }
}
