import type { GridCoord } from '../sim/types.ts';
import type { WorldGrid } from '../sim/worldGrid.ts';

export const TILE_W = 58;
export const TILE_H = 29;
export const ELEV_PX = 16;

export interface CameraState {
  x: number;    // World isometric X at screen center
  y: number;    // World isometric Y at screen center
  zoom: number; // 0.45 .. 2.2
}

export interface ScreenPoint {
  x: number;
  y: number;
}

export function gridToIso(gx: number, gy: number, elevation = 0): ScreenPoint {
  return {
    x: (gx - gy) * (TILE_W * 0.5),
    y: (gx + gy) * (TILE_H * 0.5) - elevation * ELEV_PX
  };
}

export function isoToScreen(isoX: number, isoY: number, cam: CameraState, viewW: number, viewH: number): ScreenPoint {
  return {
    x: (isoX - cam.x) * cam.zoom + viewW * 0.5,
    y: (isoY - cam.y) * cam.zoom + viewH * 0.5
  };
}

export function gridToScreen(
  gx: number,
  gy: number,
  elevation: number,
  cam: CameraState,
  viewW: number,
  viewH: number
): ScreenPoint {
  const iso = gridToIso(gx, gy, elevation);
  return isoToScreen(iso.x, iso.y, cam, viewW, viewH);
}

export function screenToIso(sx: number, sy: number, cam: CameraState, viewW: number, viewH: number): ScreenPoint {
  return {
    x: (sx - viewW * 0.5) / cam.zoom + cam.x,
    y: (sy - viewH * 0.5) / cam.zoom + cam.y
  };
}

/**
 * Accurate elevation-aware screen -> grid raycast using 4 fixed-point height iterations.
 */
export function screenToGrid(
  sx: number,
  sy: number,
  cam: CameraState,
  viewW: number,
  viewH: number,
  world: WorldGrid
): GridCoord | null {
  const iso = screenToIso(sx, sy, cam, viewW, viewH);
  let elev = 1.45;
  let gx = 0;
  let gy = 0;

  for (let i = 0; i < 5; i++) {
    const adjY = iso.y + elev * ELEV_PX;
    const a = iso.x / (TILE_W * 0.5);
    const b = adjY / (TILE_H * 0.5);
    gx = (a + b) * 0.5;
    gy = (b - a) * 0.5;
    elev = world.sampleElevation(gx, gy);
  }

  const rx = Math.floor(gx);
  const ry = Math.floor(gy);
  if (!world.inBounds(rx, ry)) return null;
  return { x: rx, y: ry };
}
