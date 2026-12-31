import type { GameEngine } from '../sim/gameEngine.ts';
import { gridToIso, type CameraState } from './isoProjection.ts';
import type { BakedTerrain } from './terrainBaker.ts';

export class MinimapRenderer {
  private readonly canvas: HTMLCanvasElement;
  private readonly ctx: CanvasRenderingContext2D;
  private readonly engine: GameEngine;
  private readonly terrain: BakedTerrain;

  constructor(canvas: HTMLCanvasElement, engine: GameEngine, terrain: BakedTerrain) {
    this.canvas = canvas;
    this.ctx = canvas.getContext('2d')!;
    this.engine = engine;
    this.terrain = terrain;
  }

  render(cam: CameraState, viewW: number, viewH: number): void {
    const ctx = this.ctx;
    const cw = this.canvas.width;
    const ch = this.canvas.height;

    ctx.clearRect(0, 0, cw, ch);
    ctx.drawImage(this.terrain.canvas, 0, 0, cw, ch);

    const sx = cw / this.terrain.width;
    const sy = ch / this.terrain.height;

    const toMini = (isoX: number, isoY: number) => ({
      x: (isoX - this.terrain.originIsoX) * sx,
      y: (isoY - this.terrain.originIsoY) * sy
    });

    // Roads on minimap
    ctx.strokeStyle = 'rgba(232, 198, 128, 0.85)';
    ctx.lineWidth = 1.4;
    for (const seg of this.engine.roads.allSegments) {
      if (seg.pathCells.length < 2) continue;
      ctx.beginPath();
      seg.pathCells.forEach((c, idx) => {
        const iso = gridToIso(c.x + 0.5, c.y + 0.5, this.engine.world.sampleElevation(c.x + 0.5, c.y + 0.5));
        const p = toMini(iso.x, iso.y);
        if (idx === 0) ctx.moveTo(p.x, p.y);
        else ctx.lineTo(p.x, p.y);
      });
      ctx.stroke();
    }

    // Buildings on minimap
    for (const b of this.engine.economy.buildings) {
      const cx = b.origin.x + b.blueprint.footprintW * 0.5;
      const cy = b.origin.y + b.blueprint.footprintH * 0.5;
      const iso = gridToIso(cx, cy, this.engine.world.sampleElevation(cx, cy));
      const p = toMini(iso.x, iso.y);
      ctx.fillStyle = b.blueprint.role === 'headquarters' ? '#ffd166' : '#e05a36';
      ctx.fillRect(p.x - 2.5, p.y - 2.5, 5, 5);
    }

    // Current camera viewport box
    const halfW = (viewW * 0.5) / cam.zoom;
    const halfH = (viewH * 0.5) / cam.zoom;
    const tl = toMini(cam.x - halfW, cam.y - halfH);
    const br = toMini(cam.x + halfW, cam.y + halfH);

    ctx.strokeStyle = 'rgba(255, 245, 196, 0.92)';
    ctx.lineWidth = 1.5;
    ctx.strokeRect(tl.x, tl.y, br.x - tl.x, br.y - tl.y);
  }

  minimapPointToIso(clientX: number, clientY: number): { x: number; y: number } {
    const rect = this.canvas.getBoundingClientRect();
    const u = Math.max(0, Math.min(1, (clientX - rect.left) / rect.width));
    const v = Math.max(0, Math.min(1, (clientY - rect.top) / rect.height));
    return {
      x: this.terrain.originIsoX + u * this.terrain.width,
      y: this.terrain.originIsoY + v * this.terrain.height
    };
  }
}
