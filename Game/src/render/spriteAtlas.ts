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
  const [
    headquarters,
    woodcutter,
    forester,
    sawmill,
    stonecutter,
    fisherman,
    guardhouse,
    oak0,
    oak1,
    oak2,
    spruce0,
    spruce1,
    bushWild,
    rockQuarry,
    carrier
  ] = await Promise.all([
    loadImage('/sprites/buildings/headquarters.png'),
    loadImage('/sprites/buildings/woodcutter.png'),
    loadImage('/sprites/buildings/forester.png'),
    loadImage('/sprites/buildings/sawmill.png'),
    loadImage('/sprites/buildings/stonecutter.png'),
    loadImage('/sprites/buildings/fisherman.png'),
    loadImage('/sprites/buildings/guardhouse.png'),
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
    buildings: {
      headquarters,
      woodcutter,
      forester,
      sawmill,
      stonecutter,
      fisherman,
      guardhouse
    },
    treeOak: [oak0, oak1, oak2],
    treeSpruce: [spruce0, spruce1],
    bushWild,
    rockQuarry,
    carrier
  };
}

