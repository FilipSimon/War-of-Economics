import {
  PENDING_SPRITE_FALLBACKS,
  READY_BUILDING_SPRITE_IDS
} from '../sim/buildingCatalog.ts';
import {
  READY_ANIMAL_SPRITE_IDS,
  READY_RESOURCE_SPRITE_IDS,
  READY_TOOL_SPRITE_IDS,
  READY_WORLD_OBJECT_SPRITE_IDS
} from '../sim/objectCatalog.ts';

export interface SpriteAtlas {
  buildings: Record<string, HTMLImageElement>;
  resources: Record<string, HTMLImageElement>;
  tools: Record<string, HTMLImageElement>;
  animals: Record<string, HTMLImageElement>;
  worldObjects: Record<string, HTMLImageElement>;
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

async function loadGroup(
  folder: string,
  ids: readonly string[]
): Promise<Record<string, HTMLImageElement>> {
  const entries = await Promise.all(
    ids.map(async (id) => [id, await loadImage(`/sprites/${folder}/${id}.png`)] as const)
  );
  const out: Record<string, HTMLImageElement> = {};
  for (const [id, img] of entries) {
    out[id] = img;
  }
  return out;
}

export async function loadSpriteAtlas(): Promise<SpriteAtlas> {
  const [buildings, resources, tools, animals, worldObjects] = await Promise.all([
    loadGroup('buildings', READY_BUILDING_SPRITE_IDS),
    loadGroup('resources', READY_RESOURCE_SPRITE_IDS),
    loadGroup('tools', READY_TOOL_SPRITE_IDS),
    loadGroup('animals', READY_ANIMAL_SPRITE_IDS),
    loadGroup('world', READY_WORLD_OBJECT_SPRITE_IDS)
  ]);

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
    resources,
    tools,
    animals,
    worldObjects,
    treeOak: [oak0, oak1, oak2],
    treeSpruce: [spruce0, spruce1],
    bushWild,
    rockQuarry,
    carrier
  };
}

