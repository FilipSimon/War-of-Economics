import {
  PENDING_SPRITE_FALLBACKS,
  READY_BUILDING_SPRITE_IDS
} from '../sim/buildingCatalog.ts';

export interface SpriteAtlas {
  buildings: Record<string, HTMLImageElement>;
  treeOak: HTMLImageElement[];
  treeSpruce: HTMLImageElement[];
  bushWild: HTMLImageElement;
  rockQuarry: HTMLImageElement;
  carrier: HTMLImageElement;
}

function loadImage(src: string): Promise<HTMLImageElement> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => resolve(img);
    img.onerror = (err) => reject(new Error(`Failed to load sprite: ${src} (${String(err)})`));
    img.src = src;
  });
}

export async function loadSpriteAtlas(): Promise<SpriteAtlas> {
  const buildingEntries = await Promise.all(
    READY_BUILDING_SPRITE_IDS.map(async (id) => {
      const img = await loadImage(`/sprites/buildings/${id}.png`);
      return [id, img] as const;
    })
  );

  const buildings: Record<string, HTMLImageElement> = {};
  for (const [id, img] of buildingEntries) {
    buildings[id] = img;
  }
  for (const [pendingId, fallbackId] of Object.entries(PENDING_SPRITE_FALLBACKS)) {
    if (!buildings[pendingId] && buildings[fallbackId]) {
      buildings[pendingId] = buildings[fallbackId];
    }
  }

  const [
    oak0,
    oak1,
    oak2,
    spruce0,
    spruce1,
    bushWild,
    rockQuarry,
    carrier
  ] = await Promise.all([
    loadImage('/sprites/environment/tree_oak.png'),
    loadImage('/sprites/environment/tree_oak_deep.png'),
    loadImage('/sprites/environment/tree_oak_warm.png'),
    loadImage('/sprites/environment/tree_spruce.png'),
    loadImage('/sprites/environment/tree_spruce_dark.png'),
    loadImage('/sprites/environment/bush_wild.png'),
    loadImage('/sprites/environment/rock_quarry.png'),
    loadImage('/sprites/units/carrier.png')
  ]);

  return {
    buildings,
    treeOak: [oak0, oak1, oak2],
    treeSpruce: [spruce0, spruce1],
    bushWild,
    rockQuarry,
    carrier
  };
}

