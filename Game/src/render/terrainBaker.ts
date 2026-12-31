import type { WorldGrid } from '../sim/worldGrid.ts';
import {
  computeTerrainBounds,
  renderTerrainPixels,
  type RawTextureBuffer,
  type TerrainTextureSet
} from './terrainPixelShader.ts';

export interface BakedTerrain {
  canvas: HTMLCanvasElement;
  originIsoX: number;
  originIsoY: number;
  width: number;
  height: number;
  scale: number;
}

function loadImage(src: string): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => resolve(img);
    img.onerror = (e) => reject(new Error(`Failed to load terrain texture ${src}: ${String(e)}`));
    img.src = src;
  });
}

function imageToPowerOfTwoBuffer(img: HTMLImageElement, size = 256): RawTextureBuffer {
  const c = document.createElement('canvas');
  c.width = size;
  c.height = size;
  const ctx = c.getContext('2d')!;
  ctx.drawImage(img, 0, 0, size, size);
  const imgData = ctx.getImageData(0, 0, size, size);
  return {
    width: size,
    height: size,
    data: imgData.data
  };
}

export async function loadTerrainTextures(): Promise<TerrainTextureSet> {
  const [meadowImg, rockImg, dirtImg] = await Promise.all([
    loadImage('/textures/tex_meadow.jpg'),
    loadImage('/textures/tex_rock_ground.jpg'),
    loadImage('/textures/tex_dirt_road.jpg')
  ]);

  return {
    meadow: imageToPowerOfTwoBuffer(meadowImg, 256),
    rock: imageToPowerOfTwoBuffer(rockImg, 256),
    dirt: imageToPowerOfTwoBuffer(dirtImg, 256)
  };
}

export function bakePainterlyTerrain(world: WorldGrid, textures: TerrainTextureSet): BakedTerrain {
  // 0.92x resolution bakes in ~750ms while staying crisp & seamless across zoom levels!
  const bounds = computeTerrainBounds(world, 0.92);

  const canvas = document.createElement('canvas');
  canvas.width = bounds.pixelWidth;
  canvas.height = bounds.pixelHeight;
  const ctx = canvas.getContext('2d')!;

  const imageData = ctx.createImageData(bounds.pixelWidth, bounds.pixelHeight);
  renderTerrainPixels(imageData.data, bounds, world, textures);
  ctx.putImageData(imageData, 0, 0);

  return {
    canvas,
    originIsoX: bounds.originIsoX,
    originIsoY: bounds.originIsoY,
    width: bounds.isoWidth,
    height: bounds.isoHeight,
    scale: bounds.scale
  };
}
