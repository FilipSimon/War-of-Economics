import { BLUEPRINTS, getEntranceFlagCoord } from '../sim/blueprints.ts';
import type { GameEngine } from '../sim/gameEngine.ts';
import type {
  BuildingInstance,
  GridCoord,
  ResourceId,
  RoadSegment
} from '../sim/types.ts';
import { WATER_LEVEL } from '../sim/worldGrid.ts';
import {
  gridToIso,
  TILE_H,
  TILE_W,
  type CameraState,
  type ScreenPoint
} from './isoProjection.ts';
import {
  drawAnimatedSettler,
  type SettlerAction,
  type SettlerProfession
} from './settlerRenderer.ts';
import type { SpriteAtlas } from './spriteAtlas.ts';
import type { BakedTerrain } from './terrainBaker.ts';

export type ActiveTool =
  | 'select'
  | 'flag'
  | 'woodcutter'
  | 'forester'
  | 'sawmill'
  | 'stonecutter'
  | 'fisherman'
  | 'guardhouse'
  | 'upgrade_road';

export interface RenderInteractionState {
  activeTool: ActiveTool;
  hoveredCell: GridCoord | null;
  selectedFlagId: number | null;
  selectedBuildingId: number | null;
  roadPreviewPath: GridCoord[] | null;
  showGrid: boolean;
  showLabels: boolean;
}

interface DrawableItem {
  depth: number;
  draw: (ctx: CanvasRenderingContext2D) => void;
}

interface SmokeParticle {
  isoX: number;
  isoY: number;
  age: number;
  maxAge: number;
  driftX: number;
  size: number;
}

export class WorldRenderer {
  private readonly engine: GameEngine;
  private readonly terrain: BakedTerrain;
  private readonly atlas: SpriteAtlas;

  private readonly roadCurveCache = new Map<number, ScreenPoint[]>();
  private readonly decorativeBushes: Array<{ gx: number; gy: number; elev: number; scale: number; flip: boolean }> = [];
  private readonly waterShimmerCells: Array<{ isoX: number; isoY: number; phase: number }> = [];
  private readonly smokeParticles: SmokeParticle[] = [];
  private lastSmokeSpawn = 0;

  constructor(engine: GameEngine, terrain: BakedTerrain, atlas: SpriteAtlas) {
    this.engine = engine;
    this.terrain = terrain;
    this.atlas = atlas;
    this.precomputeDecor();
  }

  private precomputeDecor(): void {
    const world = this.engine.world;
    const hq = world.hqStartCoord;

    for (let y = 2; y < world.height - 2; y++) {
      for (let x = 2; x < world.width - 2; x++) {
        const cell = world.getCell(x, y);
        if (cell.terrain === 'water') {
          if ((x * 3 + y * 5) % 5 === 0 && cell.waterDepth > 0.14) {
            const p = gridToIso(x + 0.5, y + 0.5, WATER_LEVEL);
            this.waterShimmerCells.push({ isoX: p.x, isoY: p.y, phase: (cell.decorSeed % 100) * 0.063 });
          }
          continue;
        }

        if (cell.terrain === 'mountain' || cell.resourceNode !== 'none' || cell.buildingId >= 0) continue;
        const distHq = Math.hypot(x - (hq.x + 1.5), y - (hq.y + 1.5));
        if (distHq < 7.5) continue;

        const mod = cell.terrain === 'forest_floor' ? 9 : 29;
        if (cell.decorSeed % mod === 0) {
          const jx = ((cell.decorSeed % 17) / 17 - 0.5) * 0.65;
          const jy = (((cell.decorSeed >> 4) % 17) / 17 - 0.5) * 0.65;
          const gx = x + 0.5 + jx;
          const gy = y + 0.5 + jy;
          const elev = world.sampleElevation(gx, gy);
          if (elev > WATER_LEVEL + 0.24) {
            this.decorativeBushes.push({
              gx,
              gy,
              elev,
              scale: 0.68 + ((cell.decorSeed % 10) / 10) * 0.52,
              flip: (cell.decorSeed & 1) === 1
            });
          }
        }
      }
    }
  }

  render(
    ctx: CanvasRenderingContext2D,
    viewW: number,
    viewH: number,
    cam: CameraState,
    ui: RenderInteractionState,
    timeSec: number,
    dtSec = 0.016
  ): void {
    ctx.save();
    ctx.imageSmoothingEnabled = true;
    ctx.imageSmoothingQuality = 'high';

    ctx.fillStyle = '#222e1c';
    ctx.fillRect(0, 0, viewW, viewH);

    // Apply isometric world camera transform
    ctx.translate(viewW * 0.5, viewH * 0.5);
    ctx.scale(cam.zoom, cam.zoom);
    ctx.translate(-cam.x, -cam.y);

    // 1. High-resolution per-pixel baked sunlit painterly landscape (ZERO flat diamond tiles!)
    ctx.drawImage(
      this.terrain.canvas,
      this.terrain.originIsoX,
      this.terrain.originIsoY,
      this.terrain.width,
      this.terrain.height
    );

    const pad = 280 / cam.zoom;
    const visMinX = cam.x - (viewW * 0.5) / cam.zoom - pad;
    const visMaxX = cam.x + (viewW * 0.5) / cam.zoom + pad;
    const visMinY = cam.y - (viewH * 0.5) / cam.zoom - pad;
    const visMaxY = cam.y + (viewH * 0.5) / cam.zoom + pad;

    // 2. Gentle animated sunlit water ripples & glints
    this.drawAnimatedWater(ctx, visMinX, visMaxX, visMinY, visMaxY, timeSec);

    // 3. Soft earthy village courtyard ground patches underneath every building & flag (melts buildings into terrain!)
    this.drawCourtyardGroundBlends(ctx);

    // 4. Organic winding Settlers-2 footpaths & hand-laid cobblestone avenues
    this.drawAllRoads(ctx, ui.activeTool === 'upgrade_road', ui.hoveredCell);

    // 5. Optional subtle square grid overlay (only when toggled [G] or placing a building)
    const isBuildingTool =
      ui.activeTool !== 'select' && ui.activeTool !== 'flag' && ui.activeTool !== 'upgrade_road';
    if (ui.showGrid) {
      this.drawGridOverlay(ctx, visMinX, visMaxX, visMinY, visMaxY, 0.16);
    }

    // 6. Dotted road-building spline preview
    if (ui.selectedFlagId !== null && ui.roadPreviewPath && ui.roadPreviewPath.length >= 2) {
      this.drawRoadPreview(ctx, ui.roadPreviewPath, timeSec);
    }

    // 7. Subtle hovered tile diamond when placing flags or inspecting
    if (ui.hoveredCell && !isBuildingTool) {
      this.drawHoveredCellHighlight(ctx, ui.hoveredCell, ui.activeTool);
    }

    // 8. Collect & Y-sort all 2.5D sprites & Settlers-2 world life
    const drawables: DrawableItem[] = [];
    this.collectEnvironmentDrawables(drawables, visMinX, visMaxX, visMinY, visMaxY, timeSec);
    this.collectBorderStones(drawables, visMinX, visMaxX, visMinY, visMaxY);
    this.collectBuildingDrawables(drawables, ui.selectedBuildingId, timeSec);
    this.collectFlagDrawables(drawables, ui.selectedFlagId, timeSec);
    this.collectCarrierDrawables(drawables, timeSec);
    this.collectFieldWorkerDrawables(drawables, timeSec);

    drawables.sort((a, b) => a.depth - b.depth);
    for (let i = 0; i < drawables.length; i++) {
      drawables[i].draw(ctx);
    }

    // 9. Gentle chimney smoke wisps drifting above active medieval cottages
    this.updateAndDrawSmoke(ctx, timeSec, dtSec);

    // 10. Building placement ghost + local buildable grid halo
    if (isBuildingTool && ui.hoveredCell) {
      this.drawLocalBuildGridHalo(ctx, ui.hoveredCell, 7);
      this.drawBuildingGhost(ctx, ui.activeTool, ui.hoveredCell);
    }

    // 11. Crisp Settlers-2 floating building status pills (toggleable with [Tab])
    if (ui.showLabels) {
      this.drawBuildingBadges(ctx, cam.zoom);
    }

    ctx.restore();
  }

  private drawAnimatedWater(
    ctx: CanvasRenderingContext2D,
    minX: number,
    maxX: number,
    minY: number,
    maxY: number,
    t: number
  ): void {
    ctx.save();
    ctx.lineCap = 'round';
    for (const s of this.waterShimmerCells) {
      if (s.isoX < minX || s.isoX > maxX || s.isoY < minY || s.isoY > maxY) continue;
      const wave = Math.sin(t * 1.7 + s.phase);
      const drift = ((t * 8 + s.phase * 16) % 22) - 11;
      const alpha = 0.10 + (wave * 0.5 + 0.5) * 0.20;
      ctx.strokeStyle = `rgba(224, 248, 255, ${alpha.toFixed(2)})`;
      ctx.lineWidth = 1.4;
      ctx.beginPath();
      ctx.moveTo(s.isoX - 8 + drift * 0.35, s.isoY - 2 + drift * 0.16);
      ctx.lineTo(s.isoX + 8 + drift * 0.35, s.isoY + 2 + drift * 0.16);
      ctx.stroke();
    }
    ctx.restore();
  }

  private drawCourtyardGroundBlends(ctx: CanvasRenderingContext2D): void {
    const world = this.engine.world;
    ctx.save();

    // Soft trodden earth apron under every building so stone/timber walls sit naturally in worn village soil
    for (const b of this.engine.economy.buildings) {
      const bp = b.blueprint;
      const cx = b.origin.x + bp.footprintW * 0.5;
      const cy = b.origin.y + bp.footprintH * 0.5;
      const pos = gridToIso(cx, cy, world.sampleElevation(cx, cy));
      const rx = (bp.footprintW + bp.footprintH) * (TILE_W * 0.30);
      const ry = rx * 0.50;

      ctx.save();
      ctx.translate(pos.x, pos.y + 4);
      ctx.scale(1, ry / rx);
      const grad = ctx.createRadialGradient(0, 0, rx * 0.2, 0, 0, rx);
      grad.addColorStop(0, 'rgba(156, 132, 86, 0.62)');
      grad.addColorStop(0.65, 'rgba(138, 122, 74, 0.34)');
      grad.addColorStop(1, 'rgba(116, 132, 62, 0)');
      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.arc(0, 0, rx, 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }

    // Worn dirt patch right around each Flag junction
    for (const f of this.engine.roads.allFlags) {
      const gx = f.coord.x + 0.5;
      const gy = f.coord.y + 0.5;
      const pos = gridToIso(gx, gy, world.sampleElevation(gx, gy));
      ctx.save();
      ctx.translate(pos.x, pos.y);
      ctx.scale(1, 0.5);
      const grad = ctx.createRadialGradient(0, 0, 2, 0, 0, 17);
      grad.addColorStop(0, 'rgba(168, 138, 88, 0.68)');
      grad.addColorStop(0.7, 'rgba(148, 122, 76, 0.28)');
      grad.addColorStop(1, 'rgba(148, 122, 76, 0)');
      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.arc(0, 0, 17, 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }

    ctx.restore();
  }

  private getRoadCurve(seg: RoadSegment): ScreenPoint[] {
    const cached = this.roadCurveCache.get(seg.id);
    if (cached) return cached;
    const pts = this.buildSmoothIsoCurve(seg.pathCells, 4);
    this.roadCurveCache.set(seg.id, pts);
    return pts;
  }

  private buildSmoothIsoCurve(cells: GridCoord[], chaikinPasses: number): ScreenPoint[] {
    const world = this.engine.world;
    const raw: ScreenPoint[] = cells.map((c) => {
      const elev = world.sampleElevation(c.x + 0.5, c.y + 0.5);
      return gridToIso(c.x + 0.5, c.y + 0.5, elev);
    });
    if (raw.length <= 2) return raw;

    const simplified = simplifyDouglasPeucker(raw, 13);

    if (simplified.length === 2) {
      const a = simplified[0];
      const b = simplified[1];
      const dist = Math.hypot(b.x - a.x, b.y - a.y);
      if (dist > 60) {
        const dx = (b.x - a.x) / dist;
        const dy = (b.y - a.y) / dist;
        const side = (cells[0].x + cells[cells.length - 1].y) % 2 === 0 ? 1 : -1;
        const bend = Math.min(16, dist * 0.08) * side;
        simplified.splice(1, 0, {
          x: (a.x + b.x) * 0.5 - dy * bend,
          y: (a.y + b.y) * 0.5 + dx * bend
        });
      }
    }

    let cur = simplified;
    for (let pass = 0; pass < chaikinPasses; pass++) {
      if (cur.length < 3) break;
      const next: ScreenPoint[] = [cur[0]];
      for (let i = 0; i < cur.length - 1; i++) {
        const p0 = cur[i];
        const p1 = cur[i + 1];
        next.push({ x: p0.x * 0.75 + p1.x * 0.25, y: p0.y * 0.75 + p1.y * 0.25 });
        next.push({ x: p0.x * 0.25 + p1.x * 0.75, y: p0.y * 0.25 + p1.y * 0.75 });
      }
      next.push(cur[cur.length - 1]);
      cur = next;
    }

    return cur;
  }

  private drawAllRoads(ctx: CanvasRenderingContext2D, highlightUpgrade: boolean, hoveredCell: GridCoord | null): void {
    const hoveredSeg = highlightUpgrade && hoveredCell ? this.engine.roads.findSegmentAtCell(hoveredCell) : null;

    ctx.save();
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';

    for (const seg of this.engine.roads.allSegments) {
      const pts = this.getRoadCurve(seg);
      if (pts.length < 2) continue;

      const trace = () => {
        ctx.beginPath();
        ctx.moveTo(pts[0].x, pts[0].y);
        for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i].x, pts[i].y);
      };

      if (seg.isCobble) {
        // Soft earthy verge
        ctx.strokeStyle = 'rgba(84, 78, 58, 0.34)';
        ctx.lineWidth = 15;
        trace(); ctx.stroke();

        // Mortar stone bed
        ctx.strokeStyle = '#8b8579';
        ctx.lineWidth = 10.5;
        trace(); ctx.stroke();

        // Individual hand-laid medieval rounded cobblestones along the path!
        const stones = samplePointsAlongCurve(pts, 5.5);
        for (let i = 0; i < stones.length; i++) {
          const sp = stones[i];
          const ox = ((i * 37) % 5) - 2;
          const oy = ((i * 53) % 3) - 1;
          ctx.fillStyle = i % 3 === 0 ? '#c5bfb0' : i % 3 === 1 ? '#aea89a' : '#9c9689';
          ctx.beginPath();
          ctx.ellipse(sp.x + ox * 0.7, sp.y + oy * 0.6, 2.5, 1.5, 0, 0, Math.PI * 2);
          ctx.fill();
        }
      } else {
        // Feathered outer grass-soil verge (3 soft translucent passes = silky organic dirt blend!)
        ctx.strokeStyle = 'rgba(104, 96, 48, 0.20)';
        ctx.lineWidth = 16.5;
        trace(); ctx.stroke();

        ctx.strokeStyle = 'rgba(138, 108, 64, 0.46)';
        ctx.lineWidth = 12.2;
        trace(); ctx.stroke();

        // Warm sunlit trodden Settlers-2 footpath core
        ctx.strokeStyle = '#c49e63';
        ctx.lineWidth = 8.4;
        trace(); ctx.stroke();

        // Subtle sunlit center crown
        ctx.strokeStyle = 'rgba(228, 202, 148, 0.46)';
        ctx.lineWidth = 3.4;
        trace(); ctx.stroke();
      }

      if (hoveredSeg && hoveredSeg.id === seg.id && !seg.isCobble) {
        ctx.strokeStyle = 'rgba(130, 232, 255, 0.65)';
        ctx.lineWidth = 14;
        trace(); ctx.stroke();
      }
    }

    ctx.restore();
  }

  private drawLocalBuildGridHalo(ctx: CanvasRenderingContext2D, center: GridCoord, radius: number): void {
    const world = this.engine.world;
    ctx.save();
    ctx.lineWidth = 0.9;

    for (let dy = -radius; dy <= radius; dy++) {
      for (let dx = -radius; dx <= radius; dx++) {
        const d = Math.hypot(dx, dy);
        if (d > radius) continue;
        const x = center.x + dx;
        const y = center.y + dy;
        const cell = world.tryGetCell(x, y);
        if (!cell || cell.terrain === 'water' || cell.terrain === 'mountain') continue;

        const fade = (1 - d / (radius + 0.5)) * 0.26;
        ctx.strokeStyle = cell.inTerritory
          ? `rgba(255, 248, 218, ${fade.toFixed(2)})`
          : `rgba(255, 110, 96, ${(fade * 0.8).toFixed(2)})`;

        const p0 = gridToIso(x, y, world.sampleElevation(x, y));
        const p1 = gridToIso(x + 1, y, world.sampleElevation(x + 1, y));
        const p2 = gridToIso(x + 1, y + 1, world.sampleElevation(x + 1, y + 1));
        const p3 = gridToIso(x, y + 1, world.sampleElevation(x, y + 1));

        ctx.beginPath();
        ctx.moveTo(p0.x, p0.y);
        ctx.lineTo(p1.x, p1.y);
        ctx.lineTo(p2.x, p2.y);
        ctx.lineTo(p3.x, p3.y);
        ctx.closePath();
        ctx.stroke();
      }
    }
    ctx.restore();
  }

  private drawGridOverlay(
    ctx: CanvasRenderingContext2D,
    minX: number,
    maxX: number,
    minY: number,
    maxY: number,
    alpha: number
  ): void {
    const world = this.engine.world;
    ctx.save();
    ctx.strokeStyle = `rgba(255, 250, 232, ${alpha})`;
    ctx.lineWidth = 0.8;
    ctx.beginPath();

    for (let y = 0; y < world.height; y++) {
      for (let x = 0; x < world.width; x++) {
        const cell = world.getCell(x, y);
        if (cell.terrain === 'water' || cell.terrain === 'mountain') continue;
        const p = gridToIso(x + 0.5, y + 0.5, cell.elevation);
        if (p.x < minX || p.x > maxX || p.y < minY || p.y > maxY) continue;

        const p0 = gridToIso(x, y, world.sampleElevation(x, y));
        const p1 = gridToIso(x + 1, y, world.sampleElevation(x + 1, y));
        const p2 = gridToIso(x + 1, y + 1, world.sampleElevation(x + 1, y + 1));
        const p3 = gridToIso(x, y + 1, world.sampleElevation(x, y + 1));

        ctx.moveTo(p0.x, p0.y);
        ctx.lineTo(p1.x, p1.y);
        ctx.lineTo(p2.x, p2.y);
        ctx.lineTo(p3.x, p3.y);
        ctx.closePath();
      }
    }
    ctx.stroke();
    ctx.restore();
  }

  private drawRoadPreview(ctx: CanvasRenderingContext2D, path: GridCoord[], timeSec: number): void {
    const pts = this.buildSmoothIsoCurve(path, 3);
    if (pts.length < 2) return;

    ctx.save();
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    ctx.strokeStyle = 'rgba(255, 224, 96, 0.90)';
    ctx.lineWidth = 4.6;
    ctx.setLineDash([8, 8]);
    ctx.lineDashOffset = -timeSec * 34;
    ctx.beginPath();
    ctx.moveTo(pts[0].x, pts[0].y);
    for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i].x, pts[i].y);
    ctx.stroke();
    ctx.setLineDash([]);

    const end = pts[pts.length - 1];
    ctx.fillStyle = 'rgba(255, 218, 82, 0.30)';
    ctx.strokeStyle = '#ffe066';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.ellipse(end.x, end.y, 12, 6, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.restore();
  }

  private drawHoveredCellHighlight(ctx: CanvasRenderingContext2D, coord: GridCoord, tool: ActiveTool): void {
    const world = this.engine.world;
    const cell = world.tryGetCell(coord.x, coord.y);
    if (!cell || cell.terrain === 'water' || cell.terrain === 'mountain') return;

    const p0 = gridToIso(coord.x, coord.y, world.sampleElevation(coord.x, coord.y));
    const p1 = gridToIso(coord.x + 1, coord.y, world.sampleElevation(coord.x + 1, coord.y));
    const p2 = gridToIso(coord.x + 1, coord.y + 1, world.sampleElevation(coord.x + 1, coord.y + 1));
    const p3 = gridToIso(coord.x, coord.y + 1, world.sampleElevation(coord.x, coord.y + 1));

    const isFlag = tool === 'flag';
    const validFlag = world.isBuildable(cell) && !this.engine.roads.getFlagAt(coord);

    ctx.save();
    ctx.fillStyle = isFlag
      ? validFlag ? 'rgba(255, 224, 96, 0.30)' : 'rgba(230, 74, 62, 0.30)'
      : 'rgba(255, 255, 255, 0.10)';
    ctx.strokeStyle = isFlag
      ? validFlag ? 'rgba(255, 224, 96, 0.85)' : 'rgba(235, 82, 72, 0.85)'
      : 'rgba(255, 255, 255, 0.28)';
    ctx.lineWidth = 1.3;

    ctx.beginPath();
    ctx.moveTo(p0.x, p0.y);
    ctx.lineTo(p1.x, p1.y);
    ctx.lineTo(p2.x, p2.y);
    ctx.lineTo(p3.x, p3.y);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
    ctx.restore();
  }

  private collectBorderStones(
    out: DrawableItem[],
    minX: number,
    maxX: number,
    minY: number,
    maxY: number
  ): void {
    const world = this.engine.world;
    for (let y = 0; y < world.height; y++) {
      for (let x = 0; x < world.width; x++) {
        const c = world.getCell(x, y);
        if (!c.isBorderStone) continue;
        const pos = gridToIso(x + 0.5, y + 0.5, c.elevation);
        if (pos.x < minX || pos.x > maxX || pos.y < minY || pos.y > maxY) continue;

        out.push({
          depth: x + y + 0.9,
          draw: (ctx) => {
            // Classic Settlers 2 heraldic stone boundary marker with player crest band!
            drawDirectionalShadow(ctx, pos.x + 3, pos.y + 1, 6, 2.8, 0.32);
            ctx.save();
            ctx.fillStyle = '#cfc8b8';
            ctx.strokeStyle = '#5a5448';
            ctx.lineWidth = 0.9;
            ctx.beginPath();
            ctx.moveTo(pos.x - 3.2, pos.y + 1);
            ctx.lineTo(pos.x - 2.6, pos.y - 8.5);
            ctx.arc(pos.x, pos.y - 8.5, 2.6, Math.PI, 0);
            ctx.lineTo(pos.x + 3.2, pos.y + 1);
            ctx.closePath();
            ctx.fill();
            ctx.stroke();

            // Red-and-gold royal border ribbon
            ctx.fillStyle = '#c8322b';
            ctx.fillRect(pos.x - 2.6, pos.y - 7.5, 5.2, 2.6);
            ctx.fillStyle = '#f2c94c';
            ctx.fillRect(pos.x - 1.1, pos.y - 7.0, 2.2, 1.5);
            ctx.restore();
          }
        });
      }
    }
  }

  private collectEnvironmentDrawables(
    out: DrawableItem[],
    minX: number,
    maxX: number,
    minY: number,
    maxY: number,
    timeSec: number
  ): void {
    const world = this.engine.world;

    for (let y = 0; y < world.height; y++) {
      for (let x = 0; x < world.width; x++) {
        const cell = world.getCell(x, y);
        if (cell.resourceNode === 'none') continue;

        const jx = ((cell.decorSeed % 23) / 23 - 0.5) * 0.52;
        const jy = (((cell.decorSeed >> 5) % 23) / 23 - 0.5) * 0.52;
        const gx = x + 0.5 + jx;
        const gy = y + 0.5 + jy;
        const elev = world.sampleElevation(gx, gy);
        const pos = gridToIso(gx, gy, elev);

        if (pos.x < minX || pos.x > maxX || pos.y < minY || pos.y > maxY) continue;

        const flip = (cell.decorSeed & 1) === 1;
        const growth = cell.treeGrowth;
        const sizeVar = (0.86 + ((cell.decorSeed % 13) / 13) * 0.34) * growth;
        const sway = Math.sin(timeSec * 1.3 + (cell.decorSeed % 50)) * 0.012;
        const depth = gx + gy;

        if (cell.resourceNode === 'timber_spruce') {
          const img = this.atlas.treeSpruce[cell.decorSeed % this.atlas.treeSpruce.length];
          const drawW = 68 * sizeVar;
          const drawH = drawW * (img.height / img.width);
          out.push({
            depth,
            draw: (ctx) => {
              drawDirectionalShadow(ctx, pos.x + drawW * 0.24, pos.y + 1, drawW * 0.44, drawW * 0.18, 0.36);
              drawAnchoredSpriteSway(ctx, img, pos.x, pos.y + 4, drawW, drawH, flip, sway);
            }
          });
        } else if (cell.resourceNode === 'timber_oak') {
          const img = this.atlas.treeOak[cell.decorSeed % this.atlas.treeOak.length];
          const drawW = 78 * sizeVar;
          const drawH = drawW * (img.height / img.width);
          out.push({
            depth,
            draw: (ctx) => {
              drawDirectionalShadow(ctx, pos.x + drawW * 0.22, pos.y + 1, drawW * 0.46, drawW * 0.20, 0.36);
              drawAnchoredSpriteSway(ctx, img, pos.x, pos.y + 5, drawW, drawH, flip, sway);
            }
          });
        } else if (cell.resourceNode === 'stone') {
          const img = this.atlas.rockQuarry;
          const drawW = 68 * cell.treeGrowth;
          const drawH = drawW * (img.height / img.width);
          out.push({
            depth,
            draw: (ctx) => {
              drawDirectionalShadow(ctx, pos.x + drawW * 0.16, pos.y + 2, drawW * 0.46, drawW * 0.22, 0.34);
              drawAnchoredSprite(ctx, img, pos.x, pos.y + 6, drawW, drawH, flip);
            }
          });
        }
      }
    }

    for (const b of this.decorativeBushes) {
      const pos = gridToIso(b.gx, b.gy, b.elev);
      if (pos.x < minX || pos.x > maxX || pos.y < minY || pos.y > maxY) continue;
      const img = this.atlas.bushWild;
      const drawW = 28 * b.scale;
      const drawH = drawW * (img.height / img.width);
      out.push({
        depth: b.gx + b.gy - 0.08,
        draw: (ctx) => {
          drawDirectionalShadow(ctx, pos.x + 4, pos.y + 1, drawW * 0.42, drawW * 0.18, 0.28);
          drawAnchoredSprite(ctx, img, pos.x, pos.y + 3, drawW, drawH, b.flip);
        }
      });
    }
  }

  private collectBuildingDrawables(
    out: DrawableItem[],
    selectedBuildingId: number | null,
    timeSec: number
  ): void {
    const world = this.engine.world;

    for (const b of this.engine.economy.buildings) {
      const bp = b.blueprint;
      const cx = b.origin.x + bp.footprintW * 0.5;
      const cy = b.origin.y + bp.footprintH * 0.5;
      const elev = world.sampleElevation(cx, cy);
      const centerIso = gridToIso(cx, cy, elev);
      const img = this.atlas.buildings[bp.id];
      if (!img) continue;

      const scaleBoost = bp.id === 'guardhouse' ? 0.50 : bp.id === 'headquarters' ? 0.55 : 0.52;
      const drawW = (bp.footprintW + bp.footprintH) * (TILE_W * scaleBoost);
      const drawH = drawW * (img.height / img.width);
      const anchorY = centerIso.y + (bp.footprintW + bp.footprintH) * (TILE_H * 0.18);
      const depth = cx + cy + 0.35;
      const isSelected = selectedBuildingId === b.id;

      out.push({
        depth,
        draw: (ctx) => {
          // Warm directional cast shadow extending to lower-right from building walls!
          drawDirectionalShadow(
            ctx,
            centerIso.x + drawW * 0.16,
            centerIso.y + 4,
            drawW * 0.48,
            drawW * 0.23,
            0.40
          );

          if (isSelected) {
            ctx.save();
            ctx.strokeStyle = 'rgba(255, 224, 102, 0.92)';
            ctx.lineWidth = 2.2;
            ctx.beginPath();
            ctx.ellipse(centerIso.x, centerIso.y + 2, drawW * 0.46, drawW * 0.22, 0, 0, Math.PI * 2);
            ctx.stroke();
            ctx.restore();
          }

          if (b.state === 'under_construction') {
            const matRatio = getMaterialDeliveryRatio(b);
            const reveal = Math.min(0.98, 0.22 + matRatio * 0.26 + b.constructionProgress * 0.52);

            ctx.save();
            ctx.globalAlpha = 0.32;
            drawAnchoredSprite(ctx, img, centerIso.x, anchorY, drawW, drawH, false);
            ctx.restore();

            ctx.save();
            const topY = anchorY - drawH * reveal;
            ctx.beginPath();
            ctx.rect(centerIso.x - drawW * 0.6, topY, drawW * 1.2, drawH * reveal + 10);
            ctx.clip();
            drawAnchoredSprite(ctx, img, centerIso.x, anchorY, drawW, drawH, false);
            ctx.restore();

            // Wooden medieval construction scaffolding poles
            ctx.save();
            ctx.strokeStyle = '#6c4928';
            ctx.lineWidth = 2.0;
            const pulse = Math.sin(timeSec * 4) * 0.5 + 0.5;
            ctx.globalAlpha = 0.70 + pulse * 0.18;
            ctx.strokeRect(centerIso.x - drawW * 0.32, topY, drawW * 0.64, drawH * reveal * 0.64);
            ctx.restore();
          } else {
            drawAnchoredSprite(ctx, img, centerIso.x, anchorY, drawW, drawH, false);
          }
        }
      });
    }
  }

  private collectFlagDrawables(out: DrawableItem[], selectedFlagId: number | null, timeSec: number): void {
    const world = this.engine.world;

    for (const flag of this.engine.roads.allFlags) {
      const gx = flag.coord.x + 0.5;
      const gy = flag.coord.y + 0.5;
      const elev = world.sampleElevation(gx, gy);
      const pos = gridToIso(gx, gy, elev);
      const isSelected = selectedFlagId === flag.id;

      out.push({
        depth: gx + gy + 0.12,
        draw: (ctx) => {
          drawDirectionalShadow(ctx, pos.x + 4, pos.y + 1, 9, 4, 0.30);

          if (isSelected) {
            const pulse = 1 + Math.sin(timeSec * 6) * 0.13;
            ctx.save();
            ctx.strokeStyle = '#ffe066';
            ctx.fillStyle = 'rgba(255, 224, 102, 0.25)';
            ctx.lineWidth = 2.0;
            ctx.beginPath();
            ctx.ellipse(pos.x, pos.y, 13 * pulse, 6.5 * pulse, 0, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            ctx.restore();
          }

          for (let i = 0; i < flag.waitingGoods.length; i++) {
            const angle = (i / Math.max(1, flag.waitingGoods.length)) * Math.PI * 2 + 0.4;
            const ox = Math.cos(angle) * 10.5;
            const oy = Math.sin(angle) * 5.0;
            drawCargoIcon(ctx, flag.waitingGoods[i].resourceId, pos.x + ox, pos.y + oy, 1.0);
          }

          ctx.save();
          ctx.fillStyle = '#c8c0ad';
          ctx.strokeStyle = '#5c5548';
          ctx.lineWidth = 0.9;
          ctx.beginPath();
          ctx.ellipse(pos.x, pos.y, 4.2, 2.1, 0, 0, Math.PI * 2);
          ctx.fill();
          ctx.stroke();

          ctx.strokeStyle = '#4e331c';
          ctx.lineWidth = 2.0;
          ctx.beginPath();
          ctx.moveTo(pos.x, pos.y);
          ctx.lineTo(pos.x, pos.y - 21);
          ctx.stroke();

          ctx.fillStyle = '#f2c94c';
          ctx.beginPath();
          ctx.arc(pos.x, pos.y - 22, 1.9, 0, Math.PI * 2);
          ctx.fill();

          const flutter = Math.sin(timeSec * 5.2 + flag.id * 1.7) * 1.6;
          ctx.fillStyle = isSelected ? '#f5b82e' : '#cc2929';
          ctx.strokeStyle = '#5e1414';
          ctx.lineWidth = 0.8;
          ctx.beginPath();
          ctx.moveTo(pos.x + 1, pos.y - 20.5);
          ctx.lineTo(pos.x + 13.5, pos.y - 18.2 + flutter);
          ctx.lineTo(pos.x + 10.5, pos.y - 15.2 + flutter * 0.7);
          ctx.lineTo(pos.x + 13.5, pos.y - 12.2 + flutter);
          ctx.lineTo(pos.x + 1, pos.y - 12.5);
          ctx.closePath();
          ctx.fill();
          ctx.stroke();

          ctx.fillStyle = '#ffe27a';
          ctx.beginPath();
          ctx.arc(pos.x + 5.8, pos.y - 16.2 + flutter * 0.35, 1.5, 0, Math.PI * 2);
          ctx.fill();
          ctx.restore();
        }
      });
    }
  }

  private collectCarrierDrawables(out: DrawableItem[], timeSec: number): void {
    for (const seg of this.engine.roads.allSegments) {
      const pts = this.getRoadCurve(seg);
      if (pts.length < 2) continue;

      const c = seg.carrier;
      const { pos, tangent } = evaluatePolyline(pts, c.progress);
      const isWalking = c.state !== 'idle_center';

      const moveSign = c.targetProgress >= c.progress ? 1 : -1;
      const dirX = isWalking ? tangent.x * moveSign : c.facingRight ? 1 : -1;
      const dirY = isWalking ? tangent.y * moveSign : 0.25; // Idle carriers face gently toward camera!

      const pathFloat = c.progress * (seg.pathCells.length - 1);
      const i0 = Math.max(0, Math.min(seg.pathCells.length - 1, Math.floor(pathFloat)));
      const i1 = Math.min(seg.pathCells.length - 1, i0 + 1);
      const frac = pathFloat - i0;
      const gx = seg.pathCells[i0].x * (1 - frac) + seg.pathCells[i1].x * frac + 0.5;
      const gy = seg.pathCells[i0].y * (1 - frac) + seg.pathCells[i1].y * frac + 0.5;

      const action: SettlerAction = !isWalking ? 'idle' : c.carriedGood ? 'carry' : 'walk';

      out.push({
        depth: gx + gy + 0.16,
        draw: (ctx) => {
          drawAnimatedSettler(ctx, {
            x: pos.x,
            y: pos.y + 1,
            profession: 'carrier',
            action,
            dirX,
            dirY,
            timeSec,
            variantId: c.id,
            cargo: c.carriedGood ? c.carriedGood.resourceId : null
          });
        }
      });
    }
  }

  private collectFieldWorkerDrawables(out: DrawableItem[], timeSec: number): void {
    const world = this.engine.world;

    for (const b of this.engine.economy.buildings) {
      const fw = b.fieldWorker;
      if (!fw || fw.state === 'inside') continue;

      const elev = world.sampleElevation(fw.wx, fw.wy);
      const pos = gridToIso(fw.wx, fw.wy, elev);

      const profession: SettlerProfession =
        b.blueprint.id === 'woodcutter'
          ? 'woodcutter'
          : b.blueprint.id === 'forester'
            ? 'forester'
            : b.blueprint.id === 'stonecutter'
              ? 'stonecutter'
              : 'fisherman';

      let action: SettlerAction = 'walk';
      let dirX = 1;
      let dirY = 0.2;

      if (fw.state === 'walking_out') {
        const destIso = gridToIso(fw.targetX, fw.targetY, world.sampleElevation(fw.targetX, fw.targetY));
        const startIso = gridToIso(fw.startX, fw.startY, world.sampleElevation(fw.startX, fw.startY));
        dirX = destIso.x - startIso.x;
        dirY = destIso.y - startIso.y;
        action = 'walk';
      } else if (fw.state === 'walking_back') {
        const destIso = gridToIso(fw.targetX, fw.targetY, world.sampleElevation(fw.targetX, fw.targetY));
        const startIso = gridToIso(fw.startX, fw.startY, world.sampleElevation(fw.startX, fw.startY));
        dirX = startIso.x - destIso.x;
        dirY = startIso.y - destIso.y;
        action = fw.carryingResource ? 'carry' : 'walk';
      } else if (fw.state === 'working') {
        if (profession === 'woodcutter') action = 'chop';
        else if (profession === 'forester') action = 'plant';
        else if (profession === 'stonecutter') action = 'mine';
        else action = 'fish';

        // Aim worker directly toward target tree, boulder, or open river water!
        if (profession === 'fisherman' && fw.targetCell) {
          // Find adjacent water cell so rod & bobber always cast out over the river!
          let waterGx = fw.targetCell.x - 1 + 0.5;
          let waterGy = fw.targetCell.y + 0.5;
          const dirs = [
            [-1, 0],
            [1, 0],
            [0, -1],
            [0, 1],
            [-1, -1],
            [-1, 1]
          ];
          for (const [dx, dy] of dirs) {
            const wc = world.tryGetCell(fw.targetCell.x + dx, fw.targetCell.y + dy);
            if (wc && wc.terrain === 'water') {
              waterGx = wc.x + 0.5;
              waterGy = wc.y + 0.5;
              break;
            }
          }
          const wIso = gridToIso(waterGx, waterGy, WATER_LEVEL);
          dirX = wIso.x - pos.x;
          dirY = 0.25; // Keep fisherman in 3/4 side-front profile for crisp straw hat & rod view
        } else if (fw.targetCell) {
          const tGx = fw.targetCell.x + 0.5;
          const tGy = fw.targetCell.y + 0.5;
          const tIso = gridToIso(tGx, tGy, world.sampleElevation(tGx, tGy));
          dirX = tIso.x - pos.x;
          dirY = tIso.y - pos.y;
        }
      }

      out.push({
        depth: fw.wx + fw.wy + 0.15,
        draw: (ctx) => {
          drawAnimatedSettler(ctx, {
            x: pos.x,
            y: pos.y + 1,
            profession,
            action,
            dirX,
            dirY,
            timeSec,
            variantId: b.id * 11,
            cargo: fw.carryingResource
          });
        }
      });
    }
  }

  private updateAndDrawSmoke(ctx: CanvasRenderingContext2D, timeSec: number, dtSec: number): void {
    const world = this.engine.world;
    if (timeSec - this.lastSmokeSpawn > 0.55 && this.engine.speedMultiplier > 0) {
      this.lastSmokeSpawn = timeSec;
      for (const b of this.engine.economy.buildings) {
        if (b.state !== 'active' || !b.blueprint.hasChimney) continue;
        if (Math.random() > 0.55) continue;
        const bp = b.blueprint;
        const cx = b.origin.x + bp.footprintW * 0.5;
        const cy = b.origin.y + bp.footprintH * 0.5;
        const centerIso = gridToIso(cx, cy, world.sampleElevation(cx, cy));
        const drawW = (bp.footprintW + bp.footprintH) * (TILE_W * 0.52);
        const img = this.atlas.buildings[bp.id];
        const drawH = img ? drawW * (img.height / img.width) : 70;
        this.smokeParticles.push({
          isoX: centerIso.x + (bp.id === 'headquarters' ? 24 : 6),
          isoY: centerIso.y - drawH * 0.68,
          age: 0,
          maxAge: 3.2 + Math.random() * 1.2,
          driftX: 6 + Math.random() * 5,
          size: 3.5 + Math.random() * 2.5
        });
      }
    }

    ctx.save();
    for (let i = this.smokeParticles.length - 1; i >= 0; i--) {
      const p = this.smokeParticles[i];
      p.age += dtSec;
      if (p.age >= p.maxAge) {
        this.smokeParticles.splice(i, 1);
        continue;
      }
      const t = p.age / p.maxAge;
      const x = p.isoX + p.driftX * t + Math.sin(p.age * 2.2) * 2.2;
      const y = p.isoY - p.age * 11;
      const r = p.size * (1 + t * 1.5);
      const alpha = Math.sin(t * Math.PI) * 0.26;
      ctx.fillStyle = `rgba(238, 236, 230, ${alpha.toFixed(3)})`;
      ctx.beginPath();
      ctx.arc(x, y, r, 0, Math.PI * 2);
      ctx.fill();
    }
    ctx.restore();
  }

  private drawBuildingGhost(ctx: CanvasRenderingContext2D, blueprintId: string, origin: GridCoord): void {
    const bp = BLUEPRINTS[blueprintId];
    if (!bp) return;
    const world = this.engine.world;
    const valid = this.engine.economy.validatePlacement(blueprintId, origin) === 'valid';

    ctx.save();
    for (let dy = 0; dy < bp.footprintH; dy++) {
      for (let dx = 0; dx < bp.footprintW; dx++) {
        const cx = origin.x + dx;
        const cy = origin.y + dy;
        if (!world.inBounds(cx, cy)) continue;
        const p0 = gridToIso(cx, cy, world.sampleElevation(cx, cy));
        const p1 = gridToIso(cx + 1, cy, world.sampleElevation(cx + 1, cy));
        const p2 = gridToIso(cx + 1, cy + 1, world.sampleElevation(cx + 1, cy + 1));
        const p3 = gridToIso(cx, cy + 1, world.sampleElevation(cx, cy + 1));

        ctx.fillStyle = valid ? 'rgba(78, 222, 102, 0.34)' : 'rgba(232, 68, 58, 0.36)';
        ctx.strokeStyle = valid ? 'rgba(140, 250, 156, 0.9)' : 'rgba(255, 112, 102, 0.9)';
        ctx.lineWidth = 1.5;
        ctx.beginPath();
        ctx.moveTo(p0.x, p0.y);
        ctx.lineTo(p1.x, p1.y);
        ctx.lineTo(p2.x, p2.y);
        ctx.lineTo(p3.x, p3.y);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
      }
    }

    const flagCoord = getEntranceFlagCoord(origin, bp);
    if (world.inBounds(flagCoord.x, flagCoord.y)) {
      const fPos = gridToIso(
        flagCoord.x + 0.5,
        flagCoord.y + 0.5,
        world.sampleElevation(flagCoord.x + 0.5, flagCoord.y + 0.5)
      );
      ctx.fillStyle = valid ? 'rgba(255, 224, 92, 0.55)' : 'rgba(232, 68, 58, 0.45)';
      ctx.strokeStyle = valid ? '#ffe066' : '#ff7066';
      ctx.lineWidth = 1.8;
      ctx.beginPath();
      ctx.ellipse(fPos.x, fPos.y, 9, 4.5, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
    }

    const img = this.atlas.buildings[bp.id];
    if (img) {
      const cx = origin.x + bp.footprintW * 0.5;
      const cy = origin.y + bp.footprintH * 0.5;
      const elev = world.sampleElevation(cx, cy);
      const centerIso = gridToIso(cx, cy, elev);
      const scaleBoost = bp.id === 'guardhouse' ? 0.50 : 0.52;
      const drawW = (bp.footprintW + bp.footprintH) * (TILE_W * scaleBoost);
      const drawH = drawW * (img.height / img.width);
      const anchorY = centerIso.y + (bp.footprintW + bp.footprintH) * (TILE_H * 0.18);

      ctx.globalAlpha = valid ? 0.75 : 0.45;
      drawAnchoredSprite(ctx, img, centerIso.x, anchorY, drawW, drawH, false);
    }
    ctx.restore();
  }

  private drawBuildingBadges(ctx: CanvasRenderingContext2D, zoom: number): void {
    const world = this.engine.world;
    const badgeScale = Math.max(0.76, Math.min(1.12, 1 / Math.sqrt(zoom)));

    ctx.save();
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';

    for (const b of this.engine.economy.buildings) {
      const bp = b.blueprint;
      const cx = b.origin.x + bp.footprintW * 0.5;
      const cy = b.origin.y + bp.footprintH * 0.5;
      const elev = world.sampleElevation(cx, cy);
      const centerIso = gridToIso(cx, cy, elev);

      const scaleBoost = bp.id === 'guardhouse' ? 0.50 : bp.id === 'headquarters' ? 0.55 : 0.52;
      const spriteW = (bp.footprintW + bp.footprintH) * (TILE_W * scaleBoost);
      const img = this.atlas.buildings[bp.id];
      const spriteH = img ? spriteW * (img.height / img.width) : 80;
      const badgeX = centerIso.x;
      const badgeY = centerIso.y - spriteH * 0.74;

      const title = bp.displayName;
      let subText = '';
      let subColor = '#93ef6b';

      if (bp.role === 'headquarters') {
        subText = '';
      } else if (b.state === 'under_construction') {
        const pct = Math.round(b.constructionProgress * 100);
        subText = b.connectedToHq ? `Stavba ${pct} %` : 'Bez cesty';
        subColor = b.connectedToHq ? '#ffd166' : '#ff6b6b';
      } else if (!b.connectedToHq || b.state === 'no_road') {
        subText = 'Bez cesty';
        subColor = '#ff6b6b';
      } else if (bp.role === 'military') {
        subText = `${b.garrisonCount}/${bp.garrisonMax ?? 3}`;
        subColor = '#8ef068';
      } else {
        subText = `${b.productivityPct} %`;
        subColor = b.productivityPct >= 75 ? '#8ef068' : b.productivityPct >= 30 ? '#ffd166' : '#ff8c66';
      }

      ctx.save();
      ctx.translate(badgeX, badgeY);
      ctx.scale(badgeScale, badgeScale);

      ctx.font = '600 11px Inter, -apple-system, sans-serif';
      const titleW = ctx.measureText(title).width;
      const subW = subText ? ctx.measureText(subText).width : 0;
      const boxW = Math.max(titleW, subW) + 14;
      const boxH = subText ? 28 : 19;

      ctx.fillStyle = 'rgba(16, 20, 14, 0.80)';
      ctx.strokeStyle = 'rgba(218, 198, 142, 0.32)';
      ctx.lineWidth = 1;
      roundRect(ctx, -boxW * 0.5, -boxH * 0.5, boxW, boxH, 5);
      ctx.fill();
      ctx.stroke();

      ctx.fillStyle = '#f5f1e2';
      ctx.fillText(title, 0, subText ? -5.5 : 0.5);

      if (subText) {
        ctx.font = '700 10.5px Inter, -apple-system, sans-serif';
        ctx.fillStyle = subColor;
        ctx.fillText(subText, 0, 7);
      }

      ctx.restore();
    }

    ctx.restore();
  }
}

function drawDirectionalShadow(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  rx: number,
  ry: number,
  maxAlpha: number
): void {
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(0.16); // Angled toward ESE matching upper-left golden sun!
  ctx.scale(1, ry / Math.max(1, rx));
  const grad = ctx.createRadialGradient(0, 0, rx * 0.08, 0, 0, rx);
  grad.addColorStop(0, `rgba(14, 26, 12, ${maxAlpha})`);
  grad.addColorStop(0.6, `rgba(14, 26, 12, ${maxAlpha * 0.48})`);
  grad.addColorStop(1, 'rgba(14, 26, 12, 0)');
  ctx.fillStyle = grad;
  ctx.beginPath();
  ctx.arc(0, 0, rx, 0, Math.PI * 2);
  ctx.fill();
  ctx.restore();
}

function drawAnchoredSprite(
  ctx: CanvasRenderingContext2D,
  img: HTMLImageElement,
  x: number,
  bottomY: number,
  w: number,
  h: number,
  flipX: boolean
): void {
  ctx.save();
  ctx.translate(x, bottomY);
  if (flipX) ctx.scale(-1, 1);
  ctx.drawImage(img, -w * 0.5, -h, w, h);
  ctx.restore();
}

function drawAnchoredSpriteSway(
  ctx: CanvasRenderingContext2D,
  img: HTMLImageElement,
  x: number,
  bottomY: number,
  w: number,
  h: number,
  flipX: boolean,
  swayRad: number
): void {
  ctx.save();
  ctx.translate(x, bottomY);
  ctx.rotate(swayRad);
  if (flipX) ctx.scale(-1, 1);
  ctx.drawImage(img, -w * 0.5, -h, w, h);
  ctx.restore();
}

function drawCargoIcon(
  ctx: CanvasRenderingContext2D,
  res: ResourceId,
  x: number,
  y: number,
  scale: number
): void {
  ctx.save();
  ctx.translate(x, y);
  ctx.scale(scale, scale);

  if (res === 'timber') {
    ctx.fillStyle = '#5c3a1e';
    ctx.strokeStyle = '#2e1b0c';
    ctx.lineWidth = 0.8;
    roundRect(ctx, -5, -2.5, 10, 5, 1.5);
    ctx.fill();
    ctx.stroke();
    ctx.fillStyle = '#d4aa72';
    ctx.beginPath();
    ctx.arc(4, 0, 1.8, 0, Math.PI * 2);
    ctx.fill();
  } else if (res === 'planks') {
    ctx.fillStyle = '#d9a45b';
    ctx.strokeStyle = '#6b471e';
    ctx.lineWidth = 0.8;
    ctx.fillRect(-5.5, -3.5, 11, 3.2);
    ctx.strokeRect(-5.5, -3.5, 11, 3.2);
    ctx.fillStyle = '#ecc078';
    ctx.fillRect(-4.5, -0.5, 10.5, 3.2);
    ctx.strokeRect(-4.5, -0.5, 10.5, 3.2);
  } else if (res === 'fish') {
    ctx.fillStyle = '#7bb4c8';
    ctx.strokeStyle = '#2a4d5c';
    ctx.lineWidth = 0.8;
    ctx.beginPath();
    ctx.ellipse(-0.5, 0, 4.8, 2.4, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(3.8, 0);
    ctx.lineTo(6.2, -2.2);
    ctx.lineTo(6.2, 2.2);
    ctx.closePath();
    ctx.fill();
  } else {
    ctx.fillStyle = '#b4b2a8';
    ctx.strokeStyle = '#4e4d47';
    ctx.lineWidth = 0.9;
    ctx.beginPath();
    ctx.moveTo(-4.5, 2.5);
    ctx.lineTo(-4, -3);
    ctx.lineTo(1.5, -4);
    ctx.lineTo(5, -1);
    ctx.lineTo(4.2, 3);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
  }

  ctx.restore();
}

function roundRect(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  w: number,
  h: number,
  r: number
): void {
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.arcTo(x + w, y, x + w, y + h, r);
  ctx.arcTo(x + w, y + h, x, y + h, r);
  ctx.arcTo(x, y + h, x, y, r);
  ctx.arcTo(x, y, x + w, y, r);
  ctx.closePath();
}

function simplifyDouglasPeucker(pts: ScreenPoint[], eps: number): ScreenPoint[] {
  if (pts.length <= 2) return pts.slice();
  let maxDist = 0;
  let splitIdx = 0;
  const a = pts[0];
  const b = pts[pts.length - 1];
  const dx = b.x - a.x;
  const dy = b.y - a.y;
  const lenSq = dx * dx + dy * dy;

  for (let i = 1; i < pts.length - 1; i++) {
    let d: number;
    if (lenSq < 0.001) {
      d = Math.hypot(pts[i].x - a.x, pts[i].y - a.y);
    } else {
      const t = Math.max(0, Math.min(1, ((pts[i].x - a.x) * dx + (pts[i].y - a.y) * dy) / lenSq));
      d = Math.hypot(pts[i].x - (a.x + t * dx), pts[i].y - (a.y + t * dy));
    }
    if (d > maxDist) {
      maxDist = d;
      splitIdx = i;
    }
  }

  if (maxDist > eps) {
    const left = simplifyDouglasPeucker(pts.slice(0, splitIdx + 1), eps);
    const right = simplifyDouglasPeucker(pts.slice(splitIdx), eps);
    left.pop();
    return left.concat(right);
  }
  return [a, b];
}

function samplePointsAlongCurve(pts: ScreenPoint[], spacing: number): ScreenPoint[] {
  if (pts.length === 0) return [];
  const res: ScreenPoint[] = [pts[0]];
  let accum = 0;
  for (let i = 1; i < pts.length; i++) {
    const p0 = pts[i - 1];
    const p1 = pts[i];
    const segLen = Math.hypot(p1.x - p0.x, p1.y - p0.y);
    if (segLen < 0.001) continue;
    let d = spacing - accum;
    while (d <= segLen) {
      const t = d / segLen;
      res.push({ x: p0.x + (p1.x - p0.x) * t, y: p0.y + (p1.y - p0.y) * t });
      d += spacing;
    }
    accum = segLen - (d - spacing);
  }
  return res;
}

function evaluatePolyline(pts: ScreenPoint[], t: number): { pos: ScreenPoint; tangent: ScreenPoint } {
  const clamped = Math.max(0, Math.min(1, t));
  const last = pts.length - 1;
  if (last <= 0) return { pos: pts[0], tangent: { x: 1, y: 0 } };
  const scaled = clamped * last;
  const i0 = Math.max(0, Math.min(last - 1, Math.floor(scaled)));
  const i1 = i0 + 1;
  const frac = scaled - i0;
  return {
    pos: {
      x: pts[i0].x + (pts[i1].x - pts[i0].x) * frac,
      y: pts[i0].y + (pts[i1].y - pts[i0].y) * frac
    },
    tangent: {
      x: pts[i1].x - pts[i0].x,
      y: pts[i1].y - pts[i0].y
    }
  };
}

function getMaterialDeliveryRatio(b: BuildingInstance): number {
  let req = 0;
  let del = 0;
  for (const c of b.blueprint.constructionCosts) {
    req += c.amount;
    del += Math.min(c.amount, b.deliveredConstruction[c.resourceId]);
  }
  return req > 0 ? del / req : 1;
}
