import { BLUEPRINTS, getEntranceFlagCoord } from '../sim/blueprints.ts';
import type { GameEngine } from '../sim/gameEngine.ts';
import type {
  BuildingInstance,
  FlagNode,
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
import type { SpriteAtlas } from './spriteAtlas.ts';
import type { BakedTerrain } from './terrainBaker.ts';

export type ActiveTool = 'select' | 'flag' | 'woodcutter' | 'sawmill' | 'stonecutter' | 'upgrade_road';

export interface RenderInteractionState {
  activeTool: ActiveTool;
  hoveredCell: GridCoord | null;
  selectedFlagId: number | null;
  selectedBuildingId: number | null;
  roadPreviewPath: GridCoord[] | null;
  showGrid: boolean;
}

interface DrawableItem {
  depth: number;
  draw: (ctx: CanvasRenderingContext2D) => void;
}

export class WorldRenderer {
  private readonly engine: GameEngine;
  private readonly terrain: BakedTerrain;
  private readonly atlas: SpriteAtlas;

  // Cached smooth Chaikin curves per RoadSegment ID
  private readonly roadCurveCache = new Map<number, ScreenPoint[]>();
  // Precomputed decorative bushes so they stay deterministic & zero-GC
  private readonly decorativeBushes: Array<{ gx: number; gy: number; elev: number; scale: number; flip: boolean }> = [];
  // Precomputed water shimmer anchor cells
  private readonly waterShimmerCells: Array<{ isoX: number; isoY: number; phase: number }> = [];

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
          if ((x + y * 3) % 4 === 0 && cell.elevation < WATER_LEVEL - 0.14) {
            const p = gridToIso(x + 0.5, y + 0.5, WATER_LEVEL);
            this.waterShimmerCells.push({ isoX: p.x, isoY: p.y, phase: (cell.decorSeed % 100) * 0.063 });
          }
          continue;
        }

        if (cell.terrain === 'mountain' || cell.resourceNode !== 'none' || cell.buildingId >= 0) continue;
        const distHq = Math.hypot(x - (hq.x + 1.5), y - (hq.y + 1.5));
        if (distHq < 8.5) continue;

        const mod = cell.terrain === 'forest_floor' ? 11 : 37;
        if (cell.decorSeed % mod === 0) {
          const jx = ((cell.decorSeed % 17) / 17 - 0.5) * 0.6;
          const jy = (((cell.decorSeed >> 4) % 17) / 17 - 0.5) * 0.6;
          const gx = x + 0.5 + jx;
          const gy = y + 0.5 + jy;
          const elev = world.sampleElevation(gx, gy);
          if (elev > WATER_LEVEL + 0.25) {
            this.decorativeBushes.push({
              gx,
              gy,
              elev,
              scale: 0.72 + ((cell.decorSeed % 10) / 10) * 0.48,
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
    timeSec: number
  ): void {
    ctx.save();
    ctx.fillStyle = '#2d3b23';
    ctx.fillRect(0, 0, viewW, viewH);

    // Apply isometric world camera transform
    ctx.translate(viewW * 0.5, viewH * 0.5);
    ctx.scale(cam.zoom, cam.zoom);
    ctx.translate(-cam.x, -cam.y);

    // 1. Baked high-res sunlit painterly terrain
    ctx.drawImage(
      this.terrain.canvas,
      this.terrain.originIsoX,
      this.terrain.originIsoY,
      this.terrain.width,
      this.terrain.height
    );

    // Visible world isometric bounds for crisp culling
    const pad = 260 / cam.zoom;
    const visMinX = cam.x - (viewW * 0.5) / cam.zoom - pad;
    const visMaxX = cam.x + (viewW * 0.5) / cam.zoom + pad;
    const visMinY = cam.y - (viewH * 0.5) / cam.zoom - pad;
    const visMaxY = cam.y + (viewH * 0.5) / cam.zoom + pad;

    // 2. Animated sunlit azure water glints & current lines
    this.drawAnimatedWater(ctx, visMinX, visMaxX, visMinY, visMaxY, timeSec);

    // 3. Optional subtle square grid overlay (toggled with [G] or automatically in build mode)
    const buildingMode = ui.activeTool === 'woodcutter' || ui.activeTool === 'sawmill' || ui.activeTool === 'stonecutter';
    if (ui.showGrid || buildingMode) {
      this.drawGridOverlay(ctx, visMinX, visMaxX, visMinY, visMaxY, buildingMode ? 0.14 : 0.20);
    }

    // 4. Silky-smooth curved Chaikin medieval roads (dirt & cobble)
    this.drawAllRoads(ctx, ui.activeTool === 'upgrade_road', ui.hoveredCell);

    // 5. Golden dotted road-building preview spline
    if (ui.selectedFlagId !== null && ui.roadPreviewPath && ui.roadPreviewPath.length >= 2) {
      this.drawRoadPreview(ctx, ui.roadPreviewPath, timeSec);
    }

    // 6. Cell hover highlight (subtle, crisp)
    if (ui.hoveredCell && !buildingMode) {
      this.drawHoveredCellHighlight(ctx, ui.hoveredCell, ui.activeTool);
    }

    // 7. Collect & depth-sort all 2.5D entities (trees, quarry boulders, bushes, buildings, flags, carriers)
    const drawables: DrawableItem[] = [];
    this.collectEnvironmentDrawables(drawables, visMinX, visMaxX, visMinY, visMaxY);
    this.collectBuildingDrawables(drawables, ui.selectedBuildingId, timeSec);
    this.collectFlagDrawables(drawables, ui.selectedFlagId, timeSec);
    this.collectCarrierDrawables(drawables, timeSec);

    drawables.sort((a, b) => a.depth - b.depth);
    for (let i = 0; i < drawables.length; i++) {
      drawables[i].draw(ctx);
    }

    // 8. Building placement ghost + footprint tiles + entrance flag marker
    if (buildingMode && ui.hoveredCell) {
      this.drawBuildingGhost(ctx, ui.activeTool, ui.hoveredCell);
    }

    // 9. Crisp floating medieval status badges above buildings (always readable!)
    this.drawBuildingBadges(ctx, cam.zoom);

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
      const wave = Math.sin(t * 1.9 + s.phase);
      const drift = ((t * 10 + s.phase * 18) % 24) - 12;
      const alpha = 0.16 + (wave * 0.5 + 0.5) * 0.22;
      ctx.strokeStyle = `rgba(218, 244, 255, ${alpha.toFixed(2)})`;
      ctx.lineWidth = 1.6;
      ctx.beginPath();
      ctx.moveTo(s.isoX - 9 + drift * 0.35, s.isoY - 3 + drift * 0.18);
      ctx.lineTo(s.isoX + 9 + drift * 0.35, s.isoY + 3 + drift * 0.18);
      ctx.stroke();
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
    ctx.lineWidth = 0.85;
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

    // Step 1: Simplify staircase A* grid path with Douglas-Peucker
    const simplified = simplifyDouglasPeucker(raw, 14);

    // Add gentle natural organic bow on long straight 2-point roads so they feel hand-trodden!
    if (simplified.length === 2) {
      const a = simplified[0];
      const b = simplified[1];
      const dist = Math.hypot(b.x - a.x, b.y - a.y);
      if (dist > 65) {
        const dx = (b.x - a.x) / dist;
        const dy = (b.y - a.y) / dist;
        const side = (cells[0].x + cells[cells.length - 1].y) % 2 === 0 ? 1 : -1;
        const bend = Math.min(18, dist * 0.085) * side;
        simplified.splice(1, 0, {
          x: (a.x + b.x) * 0.5 - dy * bend,
          y: (a.y + b.y) * 0.5 + dx * bend
        });
      }
    }

    // Step 2: Multi-pass Chaikin corner-cutting -> silky natural curves, ZERO 90° bends!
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
        for (let i = 1; i < pts.length; i++) {
          ctx.lineTo(pts[i].x, pts[i].y);
        }
      };

      if (seg.isCobble) {
        // Soft grassy-earth shoulder
        ctx.strokeStyle = 'rgba(72, 68, 54, 0.42)';
        ctx.lineWidth = 15;
        trace(); ctx.stroke();

        // Warm medieval grey-beige cobblestone bed
        ctx.strokeStyle = '#9d988c';
        ctx.lineWidth = 10.5;
        trace(); ctx.stroke();

        // Subtle stone paver dashes
        ctx.strokeStyle = 'rgba(222, 217, 202, 0.52)';
        ctx.lineWidth = 6.5;
        ctx.setLineDash([4, 5]);
        trace(); ctx.stroke();
        ctx.setLineDash([]);
      } else {
        // Soft feathered meadow-soil blend rim
        ctx.strokeStyle = 'rgba(116, 94, 54, 0.34)';
        ctx.lineWidth = 15.5;
        trace(); ctx.stroke();

        // Main packed warm ochre dirt path
        ctx.strokeStyle = '#b9935a';
        ctx.lineWidth = 10.5;
        trace(); ctx.stroke();

        // Sunlit warm trodden center highlight
        ctx.strokeStyle = 'rgba(218, 190, 134, 0.58)';
        ctx.lineWidth = 4.2;
        trace(); ctx.stroke();
      }

      if (hoveredSeg && hoveredSeg.id === seg.id && !seg.isCobble) {
        ctx.strokeStyle = 'rgba(120, 224, 255, 0.65)';
        ctx.lineWidth = 14;
        trace(); ctx.stroke();
      }
    }

    ctx.restore();
  }

  private drawRoadPreview(ctx: CanvasRenderingContext2D, path: GridCoord[], timeSec: number): void {
    const pts = this.buildSmoothIsoCurve(path, 3);
    if (pts.length < 2) return;

    ctx.save();
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    ctx.strokeStyle = 'rgba(255, 224, 96, 0.88)';
    ctx.lineWidth = 5;
    ctx.setLineDash([9, 9]);
    ctx.lineDashOffset = -timeSec * 36;
    ctx.beginPath();
    ctx.moveTo(pts[0].x, pts[0].y);
    for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i].x, pts[i].y);
    ctx.stroke();
    ctx.setLineDash([]);

    // Destination flag ring
    const end = pts[pts.length - 1];
    ctx.fillStyle = 'rgba(255, 218, 82, 0.30)';
    ctx.strokeStyle = '#ffe066';
    ctx.lineWidth = 2.2;
    ctx.beginPath();
    ctx.ellipse(end.x, end.y, 13, 6.5, 0, 0, Math.PI * 2);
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
      ? validFlag ? 'rgba(255, 224, 96, 0.32)' : 'rgba(230, 74, 62, 0.32)'
      : 'rgba(255, 255, 255, 0.14)';
    ctx.strokeStyle = isFlag
      ? validFlag ? 'rgba(255, 224, 96, 0.85)' : 'rgba(235, 82, 72, 0.85)'
      : 'rgba(255, 255, 255, 0.38)';
    ctx.lineWidth = 1.5;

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

  private collectEnvironmentDrawables(
    out: DrawableItem[],
    minX: number,
    maxX: number,
    minY: number,
    maxY: number
  ): void {
    const world = this.engine.world;

    // 1. Trees (Spruce & Oak) and Mineable Quarry Boulders
    for (let y = 0; y < world.height; y++) {
      for (let x = 0; x < world.width; x++) {
        const cell = world.getCell(x, y);
        if (cell.resourceNode === 'none') continue;

        const jx = (((cell.decorSeed % 19) / 19) - 0.5) * 0.44;
        const jy = ((((cell.decorSeed >> 5) % 19) / 19) - 0.5) * 0.44;
        const gx = x + 0.5 + jx;
        const gy = y + 0.5 + jy;
        const elev = world.sampleElevation(gx, gy);
        const pos = gridToIso(gx, gy, elev);

        if (pos.x < minX || pos.x > maxX || pos.y < minY || pos.y > maxY) continue;

        const flip = (cell.decorSeed & 1) === 1;
        const sizeVar = 0.86 + ((cell.decorSeed % 11) / 11) * 0.34;
        const depth = gx + gy;

        if (cell.resourceNode === 'timber_spruce') {
          const img = this.atlas.treeSpruce[cell.decorSeed % this.atlas.treeSpruce.length];
          const drawW = 54 * sizeVar;
          const drawH = drawW * (img.height / img.width);
          out.push({
            depth,
            draw: (ctx) => {
              drawContactShadow(ctx, pos.x + 5, pos.y + 1, drawW * 0.36, drawW * 0.17, 0.34);
              drawAnchoredSprite(ctx, img, pos.x, pos.y + 3, drawW, drawH, flip);
            }
          });
        } else if (cell.resourceNode === 'timber_oak') {
          const img = this.atlas.treeOak[cell.decorSeed % this.atlas.treeOak.length];
          const drawW = 62 * sizeVar;
          const drawH = drawW * (img.height / img.width);
          out.push({
            depth,
            draw: (ctx) => {
              drawContactShadow(ctx, pos.x + 6, pos.y + 1, drawW * 0.38, drawW * 0.18, 0.34);
              drawAnchoredSprite(ctx, img, pos.x, pos.y + 4, drawW, drawH, flip);
            }
          });
        } else if (cell.resourceNode === 'stone') {
          const img = this.atlas.rockQuarry;
          const drawW = 56 * (0.85 + ((cell.decorSeed % 7) / 7) * 0.35);
          const drawH = drawW * (img.height / img.width);
          out.push({
            depth,
            draw: (ctx) => {
              drawContactShadow(ctx, pos.x + 4, pos.y + 1, drawW * 0.44, drawW * 0.21, 0.32);
              drawAnchoredSprite(ctx, img, pos.x, pos.y + 5, drawW, drawH, flip);
            }
          });
        }
      }
    }

    // 2. Wild meadow & forest-edge bushes
    for (const b of this.decorativeBushes) {
      const pos = gridToIso(b.gx, b.gy, b.elev);
      if (pos.x < minX || pos.x > maxX || pos.y < minY || pos.y > maxY) continue;
      const img = this.atlas.bushWild;
      const drawW = 28 * b.scale;
      const drawH = drawW * (img.height / img.width);
      out.push({
        depth: b.gx + b.gy - 0.1,
        draw: (ctx) => {
          drawContactShadow(ctx, pos.x + 2, pos.y + 1, drawW * 0.40, drawW * 0.18, 0.28);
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

      // Exact isometric footprint projection width so buildings sit majestically on their grid footprint!
      const drawW = (bp.footprintW + bp.footprintH) * (TILE_W * 0.53);
      const drawH = drawW * (img.height / img.width);
      const anchorY = centerIso.y + (bp.footprintW + bp.footprintH) * (TILE_H * 0.17);
      const depth = cx + cy + 0.35;
      const isSelected = selectedBuildingId === b.id;

      out.push({
        depth,
        draw: (ctx) => {
          // Ground contact shadow hugging the stone foundation
          drawContactShadow(
            ctx,
            centerIso.x + 8,
            centerIso.y + 4,
            drawW * 0.45,
            drawW * 0.22,
            0.38
          );

          // Selection ring if player clicked this building
          if (isSelected) {
            ctx.save();
            ctx.strokeStyle = 'rgba(255, 224, 102, 0.92)';
            ctx.lineWidth = 2.4;
            ctx.beginPath();
            ctx.ellipse(centerIso.x, centerIso.y + 2, drawW * 0.48, drawW * 0.23, 0, 0, Math.PI * 2);
            ctx.stroke();
            ctx.restore();
          }

          if (b.state === 'under_construction') {
            // Compute visual build reveal (20% foundation -> 100% completed)
            const matRatio = getMaterialDeliveryRatio(b);
            const reveal = Math.min(0.98, 0.22 + matRatio * 0.26 + b.constructionProgress * 0.52);

            // Translucent parchment blueprint upper half
            ctx.save();
            ctx.globalAlpha = 0.34;
            drawAnchoredSprite(ctx, img, centerIso.x, anchorY, drawW, drawH, false);
            ctx.restore();

            // Solid built lower portion clipped smoothly
            ctx.save();
            const topY = anchorY - drawH * reveal;
            ctx.beginPath();
            ctx.rect(centerIso.x - drawW * 0.6, topY, drawW * 1.2, drawH * reveal + 10);
            ctx.clip();
            drawAnchoredSprite(ctx, img, centerIso.x, anchorY, drawW, drawH, false);
            ctx.restore();

            // Subtle timber scaffold posts
            ctx.save();
            ctx.strokeStyle = '#6c4928';
            ctx.lineWidth = 2.2;
            const pulse = Math.sin(timeSec * 4) * 0.5 + 0.5;
            ctx.globalAlpha = 0.72 + pulse * 0.18;
            ctx.strokeRect(centerIso.x - drawW * 0.34, topY, drawW * 0.68, drawH * reveal * 0.65);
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
          // Ground shadow + stone base plinth
          drawContactShadow(ctx, pos.x + 2, pos.y + 1, 9, 4.5, 0.32);

          if (isSelected) {
            const pulse = 1 + Math.sin(timeSec * 6) * 0.14;
            ctx.save();
            ctx.strokeStyle = '#ffe066';
            ctx.fillStyle = 'rgba(255, 224, 102, 0.25)';
            ctx.lineWidth = 2.2;
            ctx.beginPath();
            ctx.ellipse(pos.x, pos.y, 14 * pulse, 7 * pulse, 0, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            ctx.restore();
          }

          // Waiting goods stacked neatly in a ring around the flag pole!
          for (let i = 0; i < flag.waitingGoods.length; i++) {
            const angle = (i / Math.max(1, flag.waitingGoods.length)) * Math.PI * 2 + 0.4;
            const ox = Math.cos(angle) * 11;
            const oy = Math.sin(angle) * 5.2;
            drawCargoIcon(ctx, flag.waitingGoods[i].resourceId, pos.x + ox, pos.y + oy, 1.0);
          }

          // Heraldic medieval flag pole + fluttering swallowtail pennant
          ctx.save();
          // Stone base
          ctx.fillStyle = '#c8c0ad';
          ctx.strokeStyle = '#5c5548';
          ctx.lineWidth = 1;
          ctx.beginPath();
          ctx.ellipse(pos.x, pos.y, 4.5, 2.3, 0, 0, Math.PI * 2);
          ctx.fill();
          ctx.stroke();

          // Wooden pole
          ctx.strokeStyle = '#4e331c';
          ctx.lineWidth = 2.2;
          ctx.beginPath();
          ctx.moveTo(pos.x, pos.y);
          ctx.lineTo(pos.x, pos.y - 23);
          ctx.stroke();

          // Gold finial
          ctx.fillStyle = '#f2c94c';
          ctx.beginPath();
          ctx.arc(pos.x, pos.y - 24, 2.1, 0, Math.PI * 2);
          ctx.fill();

          // Fluttering pennant
          const flutter = Math.sin(timeSec * 5.2 + flag.id * 1.7) * 1.8;
          ctx.fillStyle = isSelected ? '#f5b82e' : '#c62b2b';
          ctx.strokeStyle = '#5e1414';
          ctx.lineWidth = 0.8;
          ctx.beginPath();
          ctx.moveTo(pos.x + 1, pos.y - 22.5);
          ctx.lineTo(pos.x + 15, pos.y - 20 + flutter);
          ctx.lineTo(pos.x + 11.5, pos.y - 16.5 + flutter * 0.7);
          ctx.lineTo(pos.x + 15, pos.y - 13 + flutter);
          ctx.lineTo(pos.x + 1, pos.y - 13.5);
          ctx.closePath();
          ctx.fill();
          ctx.stroke();

          // Tiny gold heraldic emblem dot
          ctx.fillStyle = '#ffe27a';
          ctx.beginPath();
          ctx.arc(pos.x + 6.5, pos.y - 17.5 + flutter * 0.35, 1.8, 0, Math.PI * 2);
          ctx.fill();
          ctx.restore();
        }
      });
    }
  }

  private collectCarrierDrawables(out: DrawableItem[], timeSec: number): void {
    const img = this.atlas.carrier;

    for (const seg of this.engine.roads.allSegments) {
      const pts = this.getRoadCurve(seg);
      if (pts.length < 2) continue;

      const c = seg.carrier;
      const { pos, tangent } = evaluatePolyline(pts, c.progress);
      const isWalking = c.state !== 'idle_center';
      const bob = isWalking ? Math.abs(Math.sin(timeSec * 11 + c.id)) * 2.5 : 0;

      // Determine screen facing direction
      const moveSign = c.targetProgress >= c.progress ? 1 : -1;
      const velX = tangent.x * moveSign;
      const flip = isWalking ? velX < -0.01 : !c.facingRight;

      // Approximate depth from interpolated grid cell along segment path
      const pathFloat = c.progress * (seg.pathCells.length - 1);
      const i0 = Math.max(0, Math.min(seg.pathCells.length - 1, Math.floor(pathFloat)));
      const i1 = Math.min(seg.pathCells.length - 1, i0 + 1);
      const frac = pathFloat - i0;
      const gx = seg.pathCells[i0].x * (1 - frac) + seg.pathCells[i1].x * frac + 0.5;
      const gy = seg.pathCells[i0].y * (1 - frac) + seg.pathCells[i1].y * frac + 0.5;

      const drawH = 26;
      const drawW = drawH * (img.width / img.height);

      out.push({
        depth: gx + gy + 0.16,
        draw: (ctx) => {
          drawContactShadow(ctx, pos.x + 1.5, pos.y + 1, 7.5, 3.5, 0.34);
          drawAnchoredSprite(ctx, img, pos.x, pos.y - bob + 2, drawW, drawH, flip);

          if (c.carriedGood) {
            const carryOffsetX = flip ? -5.5 : 5.5;
            drawCargoIcon(ctx, c.carriedGood.resourceId, pos.x + carryOffsetX, pos.y - 12 - bob, 1.05);
          }
        }
      });
    }
  }

  private drawBuildingGhost(ctx: CanvasRenderingContext2D, blueprintId: string, origin: GridCoord): void {
    const bp = BLUEPRINTS[blueprintId];
    if (!bp) return;
    const world = this.engine.world;
    const valid = this.engine.economy.validatePlacement(blueprintId, origin) === 'valid';

    // Draw footprint tiles in emerald green or crimson red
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

        ctx.fillStyle = valid ? 'rgba(72, 214, 96, 0.36)' : 'rgba(232, 68, 58, 0.38)';
        ctx.strokeStyle = valid ? 'rgba(130, 248, 148, 0.9)' : 'rgba(255, 112, 102, 0.9)';
        ctx.lineWidth = 1.6;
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

    // Highlight automatic entrance flag cell in gold!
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
      ctx.ellipse(fPos.x, fPos.y, 10, 5, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
    }

    // Draw translucent building preview sprite
    const img = this.atlas.buildings[bp.id];
    if (img) {
      const cx = origin.x + bp.footprintW * 0.5;
      const cy = origin.y + bp.footprintH * 0.5;
      const elev = world.sampleElevation(cx, cy);
      const centerIso = gridToIso(cx, cy, elev);
      const drawW = (bp.footprintW + bp.footprintH) * (TILE_W * 0.53);
      const drawH = drawW * (img.height / img.width);
      const anchorY = centerIso.y + (bp.footprintW + bp.footprintH) * (TILE_H * 0.17);

      ctx.globalAlpha = valid ? 0.72 : 0.45;
      drawAnchoredSprite(ctx, img, centerIso.x, anchorY, drawW, drawH, false);
    }
    ctx.restore();
  }

  private drawBuildingBadges(ctx: CanvasRenderingContext2D, zoom: number): void {
    const world = this.engine.world;
    // Keep badges crisp & readable across zoom levels
    const badgeScale = Math.max(0.75, Math.min(1.18, 1 / Math.sqrt(zoom)));

    ctx.save();
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';

    for (const b of this.engine.economy.buildings) {
      const bp = b.blueprint;
      const cx = b.origin.x + bp.footprintW * 0.5;
      const cy = b.origin.y + bp.footprintH * 0.5;
      const elev = world.sampleElevation(cx, cy);
      const centerIso = gridToIso(cx, cy, elev);

      const spriteW = (bp.footprintW + bp.footprintH) * (TILE_W * 0.53);
      const img = this.atlas.buildings[bp.id];
      const spriteH = img ? spriteW * (img.height / img.width) : 80;
      const badgeX = centerIso.x;
      const badgeY = centerIso.y - spriteH * 0.72;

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
      } else {
        subText = `${b.productivityPct} %`;
        subColor = b.productivityPct >= 75 ? '#8ef068' : b.productivityPct >= 30 ? '#ffd166' : '#ff8c66';
      }

      ctx.save();
      ctx.translate(badgeX, badgeY);
      ctx.scale(badgeScale, badgeScale);

      ctx.font = '600 11.5px Inter, -apple-system, sans-serif';
      const titleW = ctx.measureText(title).width;
      const subW = subText ? ctx.measureText(subText).width : 0;
      const boxW = Math.max(titleW, subW) + 16;
      const boxH = subText ? 30 : 20;

      // Dark translucent charcoal pill (matches classic crisp RTS badges!)
      ctx.fillStyle = 'rgba(18, 22, 16, 0.80)';
      ctx.strokeStyle = 'rgba(218, 198, 142, 0.34)';
      ctx.lineWidth = 1;
      roundRect(ctx, -boxW * 0.5, -boxH * 0.5, boxW, boxH, 5);
      ctx.fill();
      ctx.stroke();

      ctx.fillStyle = '#f5f1e2';
      ctx.fillText(title, 0, subText ? -6 : 0.5);

      if (subText) {
        ctx.font = '700 11px Inter, -apple-system, sans-serif';
        ctx.fillStyle = subColor;
        ctx.fillText(subText, 0, 7.5);
      }

      ctx.restore();
    }

    ctx.restore();
  }
}

function drawContactShadow(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  rx: number,
  ry: number,
  maxAlpha: number
): void {
  ctx.save();
  ctx.translate(x, y);
  ctx.scale(1, ry / Math.max(1, rx));
  const grad = ctx.createRadialGradient(0, 0, rx * 0.1, 0, 0, rx);
  grad.addColorStop(0, `rgba(18, 28, 10, ${maxAlpha})`);
  grad.addColorStop(0.65, `rgba(18, 28, 10, ${maxAlpha * 0.45})`);
  grad.addColorStop(1, 'rgba(18, 28, 10, 0)');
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
    // Rich brown cut log with pale wood end-grain
    ctx.fillStyle = '#5c3a1e';
    ctx.strokeStyle = '#2e1b0c';
    ctx.lineWidth = 0.8;
    roundRect(ctx, -5, -2.5, 10, 5, 1.5);
    ctx.fill();
    ctx.stroke();
    ctx.fillStyle = '#d4aa72';
    ctx.beginPath();
    ctx.arc(4, 0, 1.9, 0, Math.PI * 2);
    ctx.fill();
  } else if (res === 'planks') {
    // Stacked golden sawn wooden boards
    ctx.fillStyle = '#d9a45b';
    ctx.strokeStyle = '#6b471e';
    ctx.lineWidth = 0.8;
    ctx.fillRect(-5.5, -3.5, 11, 3.2);
    ctx.strokeRect(-5.5, -3.5, 11, 3.2);
    ctx.fillStyle = '#ecc078';
    ctx.fillRect(-4.5, -0.5, 10.5, 3.2);
    ctx.strokeRect(-4.5, -0.5, 10.5, 3.2);
  } else {
    // Hewn granite stone block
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
