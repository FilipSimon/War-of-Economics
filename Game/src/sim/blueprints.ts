import type { BuildingBlueprint } from './types.ts';

export const BLUEPRINTS: Record<string, BuildingBlueprint> = {
  headquarters: {
    id: 'headquarters',
    displayName: 'Hrad',
    role: 'headquarters',
    footprintW: 3,
    footprintH: 3,
    maxSlopeDelta: 1.2,
    constructionCosts: [],
    constructionSeconds: 0,
    workIntervalSeconds: 0,
    spritePath: '/sprites/buildings/headquarters.png',
    buildableByPlayer: false
  },
  woodcutter: {
    id: 'woodcutter',
    displayName: 'Dřevorubec',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 0.9,
    constructionCosts: [{ resourceId: 'planks', amount: 3 }],
    constructionSeconds: 4.5,
    workIntervalSeconds: 5.0,
    gatherKind: 'timber',
    gatherRadius: 11,
    outputResourceId: 'timber',
    outputAmount: 1,
    spritePath: '/sprites/buildings/woodcutter.png',
    buildableByPlayer: true
  },
  sawmill: {
    id: 'sawmill',
    displayName: 'Pila',
    role: 'processor',
    footprintW: 2,
    footprintH: 3,
    maxSlopeDelta: 0.9,
    constructionCosts: [
      { resourceId: 'planks', amount: 4 },
      { resourceId: 'stone', amount: 2 }
    ],
    constructionSeconds: 5.5,
    workIntervalSeconds: 4.5,
    inputResourceId: 'timber',
    inputAmount: 1,
    outputResourceId: 'planks',
    outputAmount: 2,
    spritePath: '/sprites/buildings/sawmill.png',
    buildableByPlayer: true
  },
  stonecutter: {
    id: 'stonecutter',
    displayName: 'Kameník',
    role: 'gatherer',
    footprintW: 2,
    footprintH: 2,
    maxSlopeDelta: 1.0,
    constructionCosts: [{ resourceId: 'planks', amount: 3 }],
    constructionSeconds: 5.0,
    workIntervalSeconds: 5.5,
    gatherKind: 'stone',
    gatherRadius: 11,
    outputResourceId: 'stone',
    outputAmount: 1,
    spritePath: '/sprites/buildings/stonecutter.png',
    buildableByPlayer: true
  }
};

export function getEntranceFlagCoord(origin: { x: number; y: number }, bp: BuildingBlueprint): { x: number; y: number } {
  return {
    x: origin.x + Math.floor(bp.footprintW / 2),
    y: origin.y + bp.footprintH
  };
}
