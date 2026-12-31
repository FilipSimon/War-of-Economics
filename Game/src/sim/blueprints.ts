import type { BuildingBlueprint } from './types.ts';

export const BLUEPRINTS: Record<string, BuildingBlueprint> = {
  headquarters: {
    id: 'headquarters',
    displayName: 'Hrad',
    role: 'headquarters',
    footprintW: 3,
    footprintH: 3,
    maxSlopeDelta: 1.3,
    constructionCosts: [],
    constructionSeconds: 0,
    workIntervalSeconds: 0,
    territoryRadius: 18,
    hasChimney: true,
    spritePath: '/sprites/buildings/headquarters.png',
    buildableByPlayer: false
  },
  woodcutter: {
    id: 'woodcutter',
    displayName: 'Dřevorubec',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 0.95,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.5,
    workIntervalSeconds: 3.5,
    gatherKind: 'timber',
    gatherRadius: 10,
    outputResourceId: 'timber',
    outputAmount: 1,
    hasChimney: true,
    spritePath: '/sprites/buildings/woodcutter.png',
    buildableByPlayer: true
  },
  forester: {
    id: 'forester',
    displayName: 'Lesník',
    role: 'planter',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 0.95,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.0,
    workIntervalSeconds: 3.8,
    gatherRadius: 7,
    hasChimney: true,
    spritePath: '/sprites/buildings/forester.png',
    buildableByPlayer: true
  },
  sawmill: {
    id: 'sawmill',
    displayName: 'Pila',
    role: 'processor',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 0.95,
    constructionCosts: [
      { resourceId: 'planks', amount: 3 },
      { resourceId: 'stone', amount: 2 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 4.2,
    inputResourceId: 'timber',
    inputAmount: 1,
    outputResourceId: 'planks',
    outputAmount: 2,
    hasChimney: true,
    spritePath: '/sprites/buildings/sawmill.png',
    buildableByPlayer: true
  },
  stonecutter: {
    id: 'stonecutter',
    displayName: 'Kameník',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 1.05,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.5,
    workIntervalSeconds: 3.8,
    gatherKind: 'stone',
    gatherRadius: 11,
    outputResourceId: 'stone',
    outputAmount: 1,
    hasChimney: true,
    spritePath: '/sprites/buildings/stonecutter.png',
    buildableByPlayer: true
  },
  fisherman: {
    id: 'fisherman',
    displayName: 'Rybář',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 1.0,
    constructionCosts: [{ resourceId: 'planks', amount: 2 }],
    constructionSeconds: 4.0,
    workIntervalSeconds: 4.2,
    gatherKind: 'water_fish',
    gatherRadius: 14,
    outputResourceId: 'fish',
    outputAmount: 1,
    hasChimney: false,
    spritePath: '/sprites/buildings/fisherman.png',
    buildableByPlayer: true
  },
  guardhouse: {
    id: 'guardhouse',
    displayName: 'Strážnice',
    role: 'military',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 1.1,
    constructionCosts: [
      { resourceId: 'planks', amount: 2 },
      { resourceId: 'stone', amount: 3 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 0,
    territoryRadius: 13,
    garrisonMax: 3,
    hasChimney: false,
    spritePath: '/sprites/buildings/guardhouse.png',
    buildableByPlayer: true
  }
};

export function getEntranceFlagCoord(origin: { x: number; y: number }, bp: BuildingBlueprint): { x: number; y: number } {
  return {
    x: origin.x + Math.floor(bp.footprintW / 2),
    y: origin.y + bp.footprintH
  };
}
