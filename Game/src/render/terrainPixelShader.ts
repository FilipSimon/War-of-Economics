import { evaluateLandscapeAt, WATER_LEVEL, type WorldGrid } from '../sim/worldGrid.ts';
import { ELEV_PX, TILE_H, TILE_W } from './isoProjection.ts';

export interface RawTextureBuffer {
  width: number;
  height: number;
  data: Uint8ClampedArray;
}

export interface TerrainTextureSet {
  meadow: RawTextureBuffer;
  rock: RawTextureBuffer;
  dirt: RawTextureBuffer;
}

export interface TerrainBounds {
  originIsoX: number;
  originIsoY: number;
  isoWidth: number;
  isoHeight: number;
  pixelWidth: number;
  pixelHeight: number;
  scale: number;
}

function clamp(v: number, lo: number, hi: number): number {
  return v < lo ? lo : v > hi ? hi : v;
}

export function computeTerrainBounds(world: WorldGrid, scale = 1.2): TerrainBounds {
  const w = world.width;
  const h = world.height;
  const minIsoX = -h * (TILE_W * 0.5) - 90;
  const maxIsoX = w * (TILE_W * 0.5) + 90;
  const minIsoY = -13.5 * ELEV_PX - 90;
  const maxIsoY = (w + h) * (TILE_H * 0.5) + 90;
  const isoWidth = maxIsoX - minIsoX;
  const isoHeight = maxIsoY - minIsoY;

  return {
    originIsoX: minIsoX,
    originIsoY: minIsoY,
    isoWidth,
    isoHeight,
    pixelWidth: Math.ceil(isoWidth * scale),
    pixelHeight: Math.ceil(isoHeight * scale),
    scale
  };
}

/**
 * Pure per-pixel continuous painterly landscape shader (shared by Browser Canvas & Offline Verifier!).
 * ZERO flat diamond tiles, ZERO stepped shorelines: every single pixel evaluates smooth continuous
 * height, hillshade surface normals, anti-tiled painted textures, sandy beaches, azure water & alpine peaks.
 */
export function renderTerrainPixels(
  outRgba: Uint8ClampedArray,
  bounds: TerrainBounds,
  world: WorldGrid,
  textures: TerrainTextureSet
): void {
  const w = world.width;
  const h = world.height;
  const seed = world.seed;

  // 1. Pre-evaluate continuous landscape fields on a dense 4x sub-grid (337 x 337) for fast bicubic-smooth lookup
  const SUB = 4;
  const sw = w * SUB + 1;
  const sh = h * SUB + 1;
  const totalSub = sw * sh;

  const subElev = new Float32Array(totalSub);
  const subWater = new Float32Array(totalSub);
  const subMtn = new Float32Array(totalSub);
  const subForest = new Float32Array(totalSub);
  const subQuarry = new Float32Array(totalSub);
  const subShade = new Float32Array(totalSub);
  const subSlope = new Float32Array(totalSub);

  for (let sy = 0; sy < sh; sy++) {
    const gy = sy / SUB;
    for (let sx = 0; sx < sw; sx++) {
      const gx = sx / SUB;
      const idx = sy * sw + sx;
      const s = evaluateLandscapeAt(gx, gy, w, h, seed);
      // Surface height (water surface sits flat at WATER_LEVEL for accurate isometric ray inversion)
      subElev[idx] = s.waterDepth > 0 ? WATER_LEVEL : s.elevation;
      subWater[idx] = s.waterDepth;
      subMtn[idx] = s.mountainMask;
      subForest[idx] = s.forestWeight;
      subQuarry[idx] = s.quarryWeight;
    }
  }

  // Compute smooth analytic surface normals & directional golden upper-left sunlight on sub-grid
  // Upper-left screen light corresponds to (-X, -Y) in isometric grid space!
  const step = 2 / SUB;
  for (let sy = 0; sy < sh; sy++) {
    const y0 = Math.max(0, sy - 1);
    const y1 = Math.min(sh - 1, sy + 1);
    for (let sx = 0; sx < sw; sx++) {
      const x0 = Math.max(0, sx - 1);
      const x1 = Math.min(sw - 1, sx + 1);
      const dhdx = (subElev[sy * sw + x1] - subElev[sy * sw + x0]) / step;
      const dhdy = (subElev[y1 * sw + sx] - subElev[y0 * sw + sx]) / step;

      const slope = Math.hypot(dhdx, dhdy);
      // Normal = (-dhdx, -dhdy, 1) normalized; light dir = (-0.62, -0.48, 0.62) -> dot = (0.62*dhdx ... wait:
      // Screen-left is gx - gy < 0, Screen-up is gx + gy < 0 => Upper-left screen is (-gx, -gy*0.2)!
      // A slope facing upper-left has dh/d(gx) > 0 (rises as gx increases to bottom-right)!
      const nx = -dhdx * 1.35;
      const ny = -dhdy * 1.35;
      const nz = 1.0;
      const invLen = 1 / Math.hypot(nx, ny, nz);
      // Light coming from upper-left (-X, -0.25*Y, +Z) shines onto faces whose normal points toward (-X, -Y, +Z):
      const lx = -0.66;
      const ly = -0.22;
      const lz = 0.72;
      const dot = (nx * lx + ny * ly + nz * lz) * invLen;
      const idx = sy * sw + sx;
      subShade[idx] = clamp(0.45 + dot * 0.78, 0.34, 1.32);
      subSlope[idx] = slope;
    }
  }

  const sampleSub = (arr: Float32Array, gx: number, gy: number): number => {
    const fx = clamp(gx * SUB, 0, sw - 1.001);
    const fy = clamp(gy * SUB, 0, sh - 1.001);
    const x0 = fx | 0;
    const y0 = fy | 0;
    const tx = fx - x0;
    const ty = fy - y0;
    const row0 = y0 * sw + x0;
    const row1 = row0 + sw;
    const a = arr[row0] + (arr[row0 + 1] - arr[row0]) * tx;
    const b = arr[row1] + (arr[row1 + 1] - arr[row1]) * tx;
    return a + (b - a) * ty;
  };

  // Texture samplers (assume power-of-two 256x256 wrapped textures for ultra-fast bitwise wrap!)
  const mData = textures.meadow.data;
  const mMaskW = textures.meadow.width - 1;
  const mMaskH = textures.meadow.height - 1;

  const rData = textures.rock.data;
  const rMaskW = textures.rock.width - 1;
  const rMaskH = textures.rock.height - 1;

  const dData = textures.dirt.data;
  const dMaskW = textures.dirt.width - 1;
  const dMaskH = textures.dirt.height - 1;

  const pw = bounds.pixelWidth;
  const ph = bounds.pixelHeight;
  const invScale = 1 / bounds.scale;
  const halfTileW = TILE_W * 0.5;
  const halfTileH = TILE_H * 0.5;
  const invHalfW = 1 / halfTileW;
  const invHalfH = 1 / halfTileH;

  // 2. Per-pixel continuous landscape shading
  for (let py = 0; py < ph; py++) {
    const isoY = bounds.originIsoY + (py + 0.5) * invScale;
    const rowOffset = py * pw * 4;

    for (let px = 0; px < pw; px++) {
      const isoX = bounds.originIsoX + (px + 0.5) * invScale;
      const outIdx = rowOffset + px * 4;

      // 4-step elevation-aware inverse isometric raycast (converges to <0.01 tile accuracy even on high mountains!)
      const a = isoX * invHalfW;
      let elev = 1.46;
      let gx = 0;
      let gy = 0;
      for (let it = 0; it < 4; it++) {
        const b = (isoY + elev * ELEV_PX) * invHalfH;
        gx = (a + b) * 0.5;
        gy = (b - a) * 0.5;
        elev = sampleSub(subElev, gx, gy);
      }
      const bFinal = (isoY + elev * ELEV_PX) * invHalfH;
      gx = (a + bFinal) * 0.5;
      gy = (bFinal - a) * 0.5;

      // Outside map diamond -> deep atmospheric forest-horizon background
      if (gx < 0 || gy < 0 || gx >= w - 0.01 || gy >= h - 0.01) {
        outRgba[outIdx] = 34;
        outRgba[outIdx + 1] = 46;
        outRgba[outIdx + 2] = 28;
        outRgba[outIdx + 3] = 255;
        continue;
      }

      const waterDepth = sampleSub(subWater, gx, gy);
      const shade = sampleSub(subShade, gx, gy);

      let r = 0;
      let g = 0;
      let b = 0;

      if (waterDepth > 0.005) {
        // === CRYSTAL-CLEAR SUNLIT AZURE RIVER & LAGOON ===
        // Dual-scale dirt/pebble underwater river bed visible in shallows
        const pu = ((gx * 34) | 0) & dMaskW;
        const pv = ((gy * 34) | 0) & dMaskH;
        const pIdx = (pv * textures.dirt.width + pu) * 4;
        const bedR = dData[pIdx] * 0.85;
        const bedG = dData[pIdx + 1] * 0.82;
        const bedB = dData[pIdx + 2] * 0.72;

        const normDepth = clamp(waterDepth / 0.66, 0, 1);
        const smoothD = Math.sqrt(normDepth);

        // Sunlit turquoise shallows -> rich azure channel -> deep tranquil sapphire
        const shallowR = 88, shallowG = 176, shallowB = 196;
        const midR = 46, midG = 128, midB = 178;
        const deepR = 28, deepG = 86, deepB = 142;

        let watR: number, watG: number, watB: number;
        if (smoothD < 0.5) {
          const t = smoothD * 2;
          watR = shallowR + (midR - shallowR) * t;
          watG = shallowG + (midG - shallowG) * t;
          watB = shallowB + (midB - shallowB) * t;
        } else {
          const t = (smoothD - 0.5) * 2;
          watR = midR + (deepR - midR) * t;
          watG = midG + (deepG - midG) * t;
          watB = midB + (deepB - midB) * t;
        }

        // Underwater translucent sandy-pebble visibility near sandy beach
        const bedVis = Math.max(0, 1 - waterDepth / 0.22) * 0.58;
        r = watR * (1 - bedVis) + bedR * bedVis;
        g = watG * (1 - bedVis) + bedG * bedVis;
        b = watB * (1 - bedVis) + bedB * bedVis;

        // Subtle organic water flow shimmer & sky reflection
        const flowWave =
          Math.sin(gx * 2.8 + gy * 1.4) * 0.5 +
          Math.cos(gx * 1.3 - gy * 3.1) * 0.5;
        r += flowWave * 6;
        g += flowWave * 8;
        b += flowWave * 9;

        // Soft organic white shoreline foam ribbon right along the beach edge (ZERO stair-steps!)
        const foamNoise = Math.sin(gx * 4.2 + gy * 3.7) * 0.012 + Math.cos(gx * 7.1 - gy * 5.3) * 0.008;
        const foamDist = Math.abs(waterDepth - (0.032 + foamNoise));
        if (foamDist < 0.028) {
          const foamT = (1 - foamDist / 0.028) * 0.46;
          r = r * (1 - foamT) + 236 * foamT;
          g = g * (1 - foamT) + 248 * foamT;
          b = b * (1 - foamT) + 252 * foamT;
        }
      } else {
        // === SUN-DRENCHED PAINTERLY EUROPEAN LANDSCAPE ===
        const mtn = sampleSub(subMtn, gx, gy);
        const forest = sampleSub(subForest, gx, gy);
        const quarry = sampleSub(subQuarry, gx, gy);
        const slope = sampleSub(subSlope, gx, gy);

        // Anti-tiled dual-scale painted meadow texture (preserves clover, grass blades & tiny wildflowers!)
        const u1 = ((gx * 36) | 0) & mMaskW;
        const v1 = ((gy * 36) | 0) & mMaskH;
        const u2 = (((gx * 0.78 - gy * 0.62) * 15 + 1000) | 0) & mMaskW;
        const v2 = (((gx * 0.62 + gy * 0.78) * 15 + 1000) | 0) & mMaskH;
        const mIdx1 = (v1 * textures.meadow.width + u1) * 4;
        const mIdx2 = (v2 * textures.meadow.width + u2) * 4;

        const texR = mData[mIdx1] * 0.62 + mData[mIdx2] * 0.38;
        const texG = mData[mIdx1 + 1] * 0.62 + mData[mIdx2 + 1] * 0.38;
        const texB = mData[mIdx1 + 2] * 0.62 + mData[mIdx2 + 2] * 0.38;

        // Remap dark olive texture around its mean (96, 112, 52) into fresh, sunlit Settlers-2 spring green!
        // Preserves bright yellow/white wildflower flecks when texR & texG spike!
        r = 104 + (texR - 96) * 0.82;
        g = 158 + (texG - 112) * 0.88;
        b = 54 + (texB - 52) * 0.75;

        // Gentle warm sunlit clover patches across rolling meadows
        const macroWarm = Math.sin(gx * 0.22 + 1.1) * Math.cos(gy * 0.19 + 0.4) * 0.5 + 0.5;
        r += macroWarm * 14;
        g += macroWarm * 11;
        b -= macroWarm * 4;

        // Deep mossy pine-needle & woodland loam understory beneath dense forests
        if (forest > 0.01) {
          const du = ((gx * 28) | 0) & dMaskW;
          const dv = ((gy * 28) | 0) & dMaskH;
          const dIdx = (dv * textures.dirt.width + du) * 4;
          const fR = 68 + (texR - 96) * 0.45 + (dData[dIdx] - 128) * 0.18;
          const fG = 116 + (texG - 112) * 0.52 + (dData[dIdx + 1] - 118) * 0.14;
          const fB = 42 + (texB - 52) * 0.40;
          const ft = clamp(forest * 0.82, 0, 0.82);
          r = r * (1 - ft) + fR * ft;
          g = g * (1 - ft) + fG * ft;
          b = b * (1 - ft) + fB * ft;
        }

        // Earthy limestone-gravel ground around stone quarries
        if (quarry > 0.01) {
          const du = ((gx * 32) | 0) & dMaskW;
          const dv = ((gy * 32) | 0) & dMaskH;
          const dIdx = (dv * textures.dirt.width + du) * 4;
          const ru = ((gx * 26) | 0) & rMaskW;
          const rv = ((gy * 26) | 0) & rMaskH;
          const rIdx = (rv * textures.rock.width + ru) * 4;
          const qR = dData[dIdx] * 0.55 + rData[rIdx] * 0.45;
          const qG = dData[dIdx + 1] * 0.55 + rData[rIdx + 1] * 0.45;
          const qB = dData[dIdx + 2] * 0.55 + rData[rIdx + 2] * 0.45;
          const qt = clamp(quarry * 0.80, 0, 0.80);
          r = r * (1 - qt) + qR * qt;
          g = g * (1 - qt) + qG * qt;
          b = b * (1 - qt) + qB * qt;
        }

        // Golden sandy-pebble beach & wet shoreline rim along river and lagoon!
        const aboveWater = elev - WATER_LEVEL;
        if (aboveWater < 0.44) {
          const du = ((gx * 38) | 0) & dMaskW;
          const dv = ((gy * 38) | 0) & dMaskH;
          const dIdx = (dv * textures.dirt.width + du) * 4;
          let sandR = 204 + (dData[dIdx] - 135) * 0.48;
          let sandG = 184 + (dData[dIdx + 1] - 122) * 0.46;
          let sandB = 132 + (dData[dIdx + 2] - 98) * 0.42;

          // Damp dark sand right where water laps the shore
          if (aboveWater < 0.11) {
            const wet = (1 - aboveWater / 0.11) * 0.32;
            sandR *= 1 - wet;
            sandG *= 1 - wet;
            sandB *= 1 - wet * 0.85;
          }

          const bankT = clamp(1 - aboveWater / 0.44, 0, 1);
          const smoothBank = bankT * bankT * (3 - 2 * bankT) * (1 - mtn);
          r = r * (1 - smoothBank) + sandR * smoothBank;
          g = g * (1 - smoothBank) + sandG * smoothBank;
          b = b * (1 - smoothBank) + sandB * smoothBank;
        }

        // Sculpted North-East Alpine Mountain Range (elevation-warped painted rock + sharp ridge lighting!)
        const slopeMtn = clamp((slope - 0.52) / 0.55, 0, 1);
        const rockMask = Math.max(mtn, slopeMtn * 0.85);
        if (rockMask > 0.01) {
          const ru1 = (((gx * 30 + elev * 11) | 0) & rMaskW);
          const rv1 = (((gy * 30 - elev * 14 + 2048) | 0) & rMaskH);
          const ru2 = ((((gx * 0.7 - gy * 0.7) * 14 + 1024) | 0) & rMaskW);
          const rv2 = ((((gx * 0.7 + gy * 0.7) * 14 + 1024) | 0) & rMaskH);
          const ri1 = (rv1 * textures.rock.width + ru1) * 4;
          const ri2 = (rv2 * textures.rock.width + ru2) * 4;

          let rkR = (rData[ri1] * 0.65 + rData[ri2] * 0.35) * 0.92;
          let rkG = (rData[ri1 + 1] * 0.65 + rData[ri2 + 1] * 0.35) * 0.90;
          let rkB = (rData[ri1 + 2] * 0.65 + rData[ri2 + 2] * 0.35) * 0.88;

          // Pale alpine limestone & snow-dusted high peaks
          if (elev > 6.8) {
            const snowT = clamp((elev - 6.8) / 4.2, 0, 0.72);
            rkR = rkR * (1 - snowT) + 228 * snowT;
            rkG = rkG * (1 - snowT) + 226 * snowT;
            rkB = rkB * (1 - snowT) + 222 * snowT;
          }

          const rm = clamp(rockMask, 0, 1);
          r = r * (1 - rm) + rkR * rm;
          g = g * (1 - rm) + rkG * rm;
          b = b * (1 - rm) + rkB * rm;
        }

        // Apply velvety directional golden sunlight & cool blue-tinted alpine shadows
        if (shade >= 1.0) {
          const sunBoost = shade;
          const warm = (shade - 1.0) * 26;
          r = r * sunBoost + warm;
          g = g * sunBoost + warm * 0.72;
          b = b * (sunBoost * 0.95);
        } else {
          // Cool atmospheric ambient shadow tint so valleys & SE cliffs have rich depth
          r = r * (shade * 0.96);
          g = g * (shade * 0.99);
          b = b * (shade * 1.06 + 0.03);
        }
      }

      // Soft map-border vignette frame (within 1.6 tiles of map edge)
      const edgeDist = Math.min(gx, gy, w - 1 - gx, h - 1 - gy);
      if (edgeDist < 1.6) {
        const vig = clamp(edgeDist / 1.6, 0, 1);
        const sv = vig * vig * (3 - 2 * vig);
        r = 34 + (r - 34) * sv;
        g = 46 + (g - 46) * sv;
        b = 28 + (b - 28) * sv;
      }

      outRgba[outIdx] = clamp(r | 0, 0, 255);
      outRgba[outIdx + 1] = clamp(g | 0, 0, 255);
      outRgba[outIdx + 2] = clamp(b | 0, 0, 255);
      outRgba[outIdx + 3] = 255;
    }
  }
}
