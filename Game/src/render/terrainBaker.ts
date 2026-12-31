import { fbm, WATER_LEVEL, type WorldGrid } from '../sim/worldGrid.ts';
import { ELEV_PX, gridToIso, TILE_H, TILE_W } from './isoProjection.ts';

export interface BakedTerrain {
  canvas: HTMLCanvasElement;
  originIsoX: number;
  originIsoY: number;
  width: number;
  height: number;
  scale: number;
}

function clamp(v: number, lo: number, hi: number): number {
  return v < lo ? lo : v > hi ? hi : v;
}

function lerp(a: number, b: number, t: number): number {
  return a + (b - a) * t;
}

function lerpRgb(
  a: [number, number, number],
  b: [number, number, number],
  t: number
): [number, number, number] {
  const k = clamp(t, 0, 1);
  return [
    a[0] + (b[0] - a[0]) * k,
    a[1] + (b[1] - a[1]) * k,
    a[2] + (b[2] - a[2]) * k
  ];
}

/**
 * Bakes the entire 80x80 sunlit painterly European landscape onto a crisp high-res offscreen canvas:
 * - Fresh sunlit spring-emerald European meadows with subtle wildflower/clover mottling
 * - Directional hillshade lighting across rolling hills & sculpted NE alpine mountain massif
 * - Golden sandy-pebble riverbanks blending smoothly into sparkling azure water
 * - Rich mossy forest understory under spruce & oak groves
 */
export function bakePainterlyTerrain(world: WorldGrid): BakedTerrain {
  const w = world.width;
  const h = world.height;

  // Compute bounding box in isometric coordinates
  const minIsoX = -h * (TILE_W * 0.5) - 120;
  const maxIsoX = w * (TILE_W * 0.5) + 120;
  const minIsoY = -14 * ELEV_PX - 120;
  const maxIsoY = (w + h) * (TILE_H * 0.5) + 120;

  // 0.85 scale keeps canvas sharp (~4000x2100 px) and super fast to bake (<120ms) and blit at 60 FPS!
  const scale = 0.85;
  const canvasW = Math.ceil((maxIsoX - minIsoX) * scale);
  const canvasH = Math.ceil((maxIsoY - minIsoY) * scale);

  const canvas = document.createElement('canvas');
  canvas.width = canvasW;
  canvas.height = canvasH;
  const ctx = canvas.getContext('2d')!;
  ctx.save();
  ctx.scale(scale, scale);
  ctx.translate(-minIsoX, -minIsoY);

  // Warm parchment-olive void outside map edges
  ctx.fillStyle = '#38462c';
  ctx.fillRect(minIsoX, minIsoY, maxIsoX - minIsoX, maxIsoY - minIsoY);

  // Precompute smoothed vertex heights for seamless organic slopes
  const vw = w + 1;
  const vh = h + 1;
  const vElev = new Float32Array(vw * vh);
  for (let vy = 0; vy < vh; vy++) {
    for (let vx = 0; vx < vw; vx++) {
      let sum = 0;
      let cnt = 0;
      for (let dy = -1; dy <= 0; dy++) {
        for (let dx = -1; dx <= 0; dx++) {
          const c = world.tryGetCell(vx + dx, vy + dy);
          if (c) {
            sum += c.elevation;
            cnt++;
          }
        }
      }
      const raw = cnt > 0 ? sum / cnt : 1.4;
      // Water vertices sit cleanly at WATER_LEVEL for flat river surface
      vElev[vy * vw + vx] = raw < WATER_LEVEL ? WATER_LEVEL : raw;
    }
  }

  const getV = (vx: number, vy: number) => vElev[vy * vw + vx];

  // Palette inspired by sunny warm painterly medieval Europe (Anno / mature Settlers!)
  const MEADOW_FRESH: [number, number, number] = [132, 169, 64];
  const MEADOW_SUNLIT: [number, number, number] = [154, 185, 76];
  const MEADOW_DEEP: [number, number, number] = [104, 142, 54];
  const FOREST_FLOOR: [number, number, number] = [84, 122, 48];
  const FOREST_LOAM: [number, number, number] = [102, 114, 54];
  const ROCKY_DIRT: [number, number, number] = [148, 137, 110];
  const SAND_BANK: [number, number, number] = [194, 174, 124];
  const MOUNTAIN_BASE: [number, number, number] = [136, 124, 108];
  const MOUNTAIN_ROCK: [number, number, number] = [158, 146, 132];
  const MOUNTAIN_PEAK: [number, number, number] = [196, 188, 176];
  const WATER_SHALLOW: [number, number, number] = [102, 168, 192];
  const WATER_DEEP: [number, number, number] = [56, 116, 158];

  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      const cell = world.getCell(x, y);
      const e00 = getV(x, y);
      const e10 = getV(x + 1, y);
      const e11 = getV(x + 1, y + 1);
      const e01 = getV(x, y + 1);

      const p00 = gridToIso(x, y, e00);
      const p10 = gridToIso(x + 1, y, e10);
      const p11 = gridToIso(x + 1, y + 1, e11);
      const p01 = gridToIso(x, y + 1, e01);

      // Compute directional hillshade (sun from upper-left: (-0.65, -0.55, +0.52))
      const dxElev = (e10 + e11 - e00 - e01) * 0.5;
      const dyElev = (e01 + e11 - e00 - e10) * 0.5;
      const slopeMag = Math.hypot(dxElev, dyElev);
      // Light hits slopes facing -X, -Y strongly
      const sunDot = clamp(0.82 - dxElev * 0.34 - dyElev * 0.28, 0.50, 1.24);

      const macro = fbm(x * 0.08, y * 0.08, world.seed + 505, 3);
      const detail = fbm(x * 0.32 + 12.4, y * 0.32 + 4.1, world.seed + 911, 2);

      let rgb: [number, number, number];

      if (cell.terrain === 'water') {
        const depth = clamp((WATER_LEVEL - cell.elevation) / 0.65, 0, 1);
        rgb = lerpRgb(WATER_SHALLOW, WATER_DEEP, Math.pow(depth, 0.72));
        // Subtle sunlit water sparkle variation
        const ripple = (detail - 0.5) * 14;
        rgb = [rgb[0] + ripple, rgb[1] + ripple * 1.1, rgb[2] + ripple * 0.9];
      } else {
        // Base sunlit meadow
        rgb = lerpRgb(MEADOW_DEEP, MEADOW_FRESH, clamp(macro * 1.25, 0, 1));
        rgb = lerpRgb(rgb, MEADOW_SUNLIT, clamp((detail - 0.45) * 0.9, 0, 0.55));

        if (cell.terrain === 'forest_floor') {
          const fRgb = lerpRgb(FOREST_FLOOR, FOREST_LOAM, detail * 0.65);
          rgb = lerpRgb(rgb, fRgb, 0.68);
        } else if (cell.terrain === 'rocky_ground') {
          rgb = lerpRgb(rgb, ROCKY_DIRT, 0.72);
        }

        // Sculpted Alpine Mountain peaks & steep crags
        const heightRock = clamp((cell.elevation - 2.95) / 1.5, 0, 1);
        const slopeRock = clamp((slopeMag - 0.45) / 0.65, 0, 1);
        const mMask = Math.max(heightRock, slopeRock);
        if (mMask > 0.02) {
          let mRgb = lerpRgb(MOUNTAIN_BASE, MOUNTAIN_ROCK, detail);
          const ridge = clamp((cell.elevation - 5.2) / 3.8, 0, 1);
          mRgb = lerpRgb(mRgb, MOUNTAIN_PEAK, ridge * 0.72);
          rgb = lerpRgb(rgb, mRgb, clamp(mMask * 0.95, 0, 1));
        }

        // Golden sandy-pebble riverbank near water
        const aboveWater = cell.elevation - WATER_LEVEL;
        if (aboveWater < 0.48) {
          const bankT = clamp(1 - aboveWater / 0.48, 0, 1);
          const smoothBank = bankT * bankT * (3 - 2 * bankT);
          rgb = lerpRgb(rgb, SAND_BANK, smoothBank * 0.88);
        }

        // Apply warm directional sunlight & cool ambient hillshade
        const r = clamp(Math.round(rgb[0] * sunDot + (sunDot > 1 ? (sunDot - 1) * 18 : 0)), 0, 255);
        const g = clamp(Math.round(rgb[1] * sunDot + (sunDot > 1 ? (sunDot - 1) * 14 : 0)), 0, 255);
        const b = clamp(Math.round(rgb[2] * (sunDot * 0.96 + 0.04)), 0, 255);
        rgb = [r, g, b];
      }

      const fill = `rgb(${Math.round(rgb[0])},${Math.round(rgb[1])},${Math.round(rgb[2])})`;
      ctx.fillStyle = fill;
      ctx.strokeStyle = fill;
      ctx.lineWidth = 1.1; // Eliminates subpixel hairline seams between quads!

      ctx.beginPath();
      ctx.moveTo(p00.x, p00.y);
      ctx.lineTo(p10.x, p10.y);
      ctx.lineTo(p11.x, p11.y);
      ctx.lineTo(p01.x, p01.y);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();

      // Subtle painterly wildflower & grass tuft dabs on open meadow
      if (cell.terrain === 'meadow' && cell.elevation > WATER_LEVEL + 0.35 && cell.decorSeed % 5 === 0) {
        const cx = (p00.x + p10.x + p11.x + p01.x) * 0.25;
        const cy = (p00.y + p10.y + p11.y + p01.y) * 0.25;
        ctx.fillStyle = cell.decorSeed % 15 === 0
          ? 'rgba(242, 224, 134, 0.38)' // Sunlit dandelion/meadow flower glint
          : 'rgba(84, 124, 38, 0.26)';  // Subtle dark grass tuft
        ctx.beginPath();
        ctx.ellipse(cx, cy, 4.5, 2.2, 0, 0, Math.PI * 2);
        ctx.fill();
      }

      // Subtle mountain rock facet crags on high slopes
      if (cell.terrain === 'mountain' && slopeMag > 0.32) {
        const midX = (p00.x + p11.x) * 0.5;
        const midY = (p00.y + p11.y) * 0.5;
        ctx.strokeStyle = dxElev > 0 ? 'rgba(54, 46, 38, 0.24)' : 'rgba(242, 232, 210, 0.22)';
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        ctx.moveTo(p00.x, p00.y);
        ctx.lineTo(midX, midY);
        ctx.lineTo(p11.x, p11.y);
        ctx.stroke();
      }
    }
  }

  // Soft shoreline foam outline where river meets sandy banks
  ctx.lineWidth = 2.4;
  ctx.strokeStyle = 'rgba(228, 244, 248, 0.42)';
  for (let y = 1; y < h - 1; y++) {
    for (let x = 1; x < w - 1; x++) {
      const cell = world.getCell(x, y);
      if (cell.terrain !== 'water') continue;
      if (world.getCell(x + 1, y).terrain !== 'water') {
        const a = gridToIso(x + 1, y, WATER_LEVEL);
        const b = gridToIso(x + 1, y + 1, WATER_LEVEL);
        ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke();
      }
      if (world.getCell(x - 1, y).terrain !== 'water') {
        const a = gridToIso(x, y, WATER_LEVEL);
        const b = gridToIso(x, y + 1, WATER_LEVEL);
        ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke();
      }
      if (world.getCell(x, y + 1).terrain !== 'water') {
        const a = gridToIso(x, y + 1, WATER_LEVEL);
        const b = gridToIso(x + 1, y + 1, WATER_LEVEL);
        ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke();
      }
      if (world.getCell(x, y - 1).terrain !== 'water') {
        const a = gridToIso(x, y, WATER_LEVEL);
        const b = gridToIso(x + 1, y, WATER_LEVEL);
        ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke();
      }
    }
  }

  ctx.restore();

  return {
    canvas,
    originIsoX: minIsoX,
    originIsoY: minIsoY,
    width: maxIsoX - minIsoX,
    height: maxIsoY - minIsoY,
    scale
  };
}
