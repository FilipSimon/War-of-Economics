import './ui/styles.css';
import { gridToIso, screenToGrid, type CameraState } from './render/isoProjection.ts';
import { MinimapRenderer } from './render/minimapRenderer.ts';
import { loadSpriteAtlas } from './render/spriteAtlas.ts';
import { bakePainterlyTerrain, loadTerrainTextures } from './render/terrainBaker.ts';
import { WorldRenderer, type ActiveTool, type RenderInteractionState } from './render/worldRenderer.ts';
import { GameEngine } from './sim/gameEngine.ts';
import { GameHud } from './ui/hud.ts';

const BUILDING_TOOLS = new Set<ActiveTool>([
  'woodcutter',
  'forester',
  'sawmill',
  'stonecutter',
  'fisherman',
  'guardhouse'
]);

async function bootstrap() {
  const canvas = document.getElementById('game-canvas') as HTMLCanvasElement;
  const ctx = canvas.getContext('2d')!;
  const minimapCanvas = document.getElementById('minimap-canvas') as HTMLCanvasElement;

  const engine = new GameEngine(1348, true);
  const [atlas, textures] = await Promise.all([loadSpriteAtlas(), loadTerrainTextures()]);
  const terrain = bakePainterlyTerrain(engine.world, textures);
  const renderer = new WorldRenderer(engine, terrain, atlas);
  const minimap = new MinimapRenderer(minimapCanvas, engine, terrain);

  const hq = engine.economy.hqBuilding!;
  const hqCenterIso = gridToIso(
    hq.origin.x + 1.5,
    hq.origin.y + 1.5,
    engine.world.sampleElevation(hq.origin.x + 1.5, hq.origin.y + 1.5)
  );

  // Scenic overview zoom showing river, rolling sunlit meadows, village, dense spruce/oak woods & foothills!
  const camera: CameraState = {
    x: hqCenterIso.x - 10,
    y: hqCenterIso.y + 10,
    zoom: 0.86
  };

  const uiState: RenderInteractionState = {
    activeTool: 'select',
    hoveredCell: null,
    selectedFlagId: null,
    selectedBuildingId: null,
    roadPreviewPath: null,
    showGrid: false,
    showLabels: true
  };

  const bannerLabels: Partial<Record<ActiveTool, string>> = {
    flag: 'Režim vlajky 🚩 — klikni do svého území pro položení křižovatkové vlajky',
    woodcutter: 'Stavba: Dřevorubec (2 Prkna) — kácí okolní zralé stromy',
    forester: 'Stavba: Lesník (2 Prkna) — vysazuje mladé stromky pro trvalou těžbu dřeva',
    sawmill: 'Stavba: Pila (3 Prkna, 2 Kámen) — řeže dopravené klády na prkna',
    stonecutter: 'Stavba: Kameník (2 Prkna) — umísti poblíž skalního ložiska',
    fisherman: 'Stavba: Rybář (2 Prkna) — umísti blízko břehu řeky nebo jezera',
    guardhouse: 'Stavba: Strážnice (2 Prkna, 3 Kámen) — po dostavění posune hraniční kameny tvého území',
    upgrade_road: 'Kamenná dlažba (2 Kámen) — klikni na polní cestu pro zrychlení nosičů'
  };

  const updateBanner = () => {
    if (uiState.selectedFlagId !== null) {
      hud.setModeBanner('Tažení cesty z vlajky ⚑ — klikni na jinou vlajku nebo volnou louku (Pravý klik / Esc zruší)');
    } else {
      hud.setModeBanner(bannerLabels[uiState.activeTool] ?? null);
    }
  };

  const selectTool = (tool: ActiveTool) => {
    uiState.activeTool = tool;
    uiState.selectedFlagId = null;
    uiState.roadPreviewPath = null;
    if (tool !== 'select') {
      uiState.selectedBuildingId = null;
      hud.hideInspector();
    }
    hud.setActiveTool(tool);
    updateBanner();
  };

  const hud = new GameHud(engine, {
    onSelectTool: selectTool,
    onToggleGrid: () => {
      uiState.showGrid = !uiState.showGrid;
      hud.setGridVisible(uiState.showGrid);
    },
    onToggleLabels: () => {
      uiState.showLabels = !uiState.showLabels;
      hud.setLabelsVisible(uiState.showLabels);
    },
    onSetSpeed: (speed) => {
      engine.speedMultiplier = speed;
      hud.setSpeed(speed);
    },
    onStartRoadFromFlag: (flagId) => {
      uiState.activeTool = 'select';
      hud.setActiveTool('select');
      uiState.selectedFlagId = flagId;
      updateBanner();
    },
    onCloseInspector: () => {
      uiState.selectedBuildingId = null;
      uiState.selectedFlagId = null;
      uiState.roadPreviewPath = null;
      hud.hideInspector();
      updateBanner();
    }
  });

  let viewW = window.innerWidth;
  let viewH = window.innerHeight;
  let dpr = Math.min(2, window.devicePixelRatio || 1);
  const resize = () => {
    dpr = Math.min(2, window.devicePixelRatio || 1);
    viewW = window.innerWidth;
    viewH = window.innerHeight;
    canvas.width = Math.floor(viewW * dpr);
    canvas.height = Math.floor(viewH * dpr);
  };
  resize();
  window.addEventListener('resize', resize);

  const keys = new Set<string>();
  let isPanning = false;
  let panStartX = 0;
  let panStartY = 0;
  let camStartX = 0;
  let camStartY = 0;

  window.addEventListener('keydown', (e) => {
    const k = e.key.toLowerCase();
    keys.add(k);
    if (k === 'escape') {
      selectTool('select');
      hud.hideInspector();
    } else if (k === 'tab') {
      e.preventDefault();
      uiState.showLabels = !uiState.showLabels;
      hud.setLabelsVisible(uiState.showLabels);
    } else if (k === '1') selectTool('flag');
    else if (k === '2') selectTool('woodcutter');
    else if (k === '3') selectTool('forester');
    else if (k === '4') selectTool('sawmill');
    else if (k === '5') selectTool('stonecutter');
    else if (k === '6') selectTool('fisherman');
    else if (k === '7') selectTool('guardhouse');
    else if (k === '8') selectTool('upgrade_road');
    else if (k === 'g') {
      uiState.showGrid = !uiState.showGrid;
      hud.setGridVisible(uiState.showGrid);
    } else if (k === ' ') {
      e.preventDefault();
      engine.speedMultiplier = engine.speedMultiplier === 0 ? 1 : 0;
      hud.setSpeed(engine.speedMultiplier);
    }
  });

  window.addEventListener('keyup', (e) => keys.delete(e.key.toLowerCase()));
  canvas.addEventListener('contextmenu', (e) => e.preventDefault());

  canvas.addEventListener('mousedown', (e) => {
    if (e.button === 2 || e.button === 1) {
      isPanning = true;
      panStartX = e.clientX;
      panStartY = e.clientY;
      camStartX = camera.x;
      camStartY = camera.y;
      return;
    }

    if (e.button !== 0) return;
    const cell = screenToGrid(e.clientX, e.clientY, camera, viewW, viewH, engine.world);
    if (!cell) return;

    if (BUILDING_TOOLS.has(uiState.activeTool)) {
      const placed = engine.economy.tryPlaceBuilding(uiState.activeTool, cell, false);
      if (placed) {
        uiState.selectedBuildingId = placed.id;
        hud.showBuildingInspector(placed);
      }
      return;
    }

    if (uiState.activeTool === 'flag') {
      const flag = engine.roads.placeOrGetFlag(cell, -1);
      if (flag) {
        uiState.selectedFlagId = flag.id;
        hud.showFlagInspector(flag);
        updateBanner();
      }
      return;
    }

    if (uiState.activeTool === 'upgrade_road') {
      const seg = engine.roads.findSegmentAtCell(cell);
      if (seg && !seg.isCobble && engine.economy.stockpile.stone >= 2) {
        engine.economy.stockpile.stone -= 2;
        engine.roads.upgradeRoadToCobble(seg.id);
      }
      return;
    }

    const clickedFlag = findFlagOrBuildingEntrance(engine, cell.x, cell.y);
    if (uiState.selectedFlagId !== null) {
      const target = clickedFlag ? clickedFlag.coord : cell;
      if (clickedFlag && clickedFlag.id === uiState.selectedFlagId) {
        uiState.selectedFlagId = null;
        uiState.roadPreviewPath = null;
        updateBanner();
        return;
      }
      const created = engine.roads.tryBuildAutoRoad(uiState.selectedFlagId, target);
      if (created) {
        const endFlag = engine.roads.getFlagAt(target);
        uiState.selectedFlagId = endFlag ? endFlag.id : null;
        uiState.roadPreviewPath = null;
        updateBanner();
      } else if (clickedFlag) {
        uiState.selectedFlagId = clickedFlag.id;
        hud.showFlagInspector(clickedFlag);
        updateBanner();
      }
      return;
    }

    if (clickedFlag) {
      uiState.selectedFlagId = clickedFlag.id;
      uiState.selectedBuildingId = null;
      hud.showFlagInspector(clickedFlag);
      updateBanner();
      return;
    }

    const clickedBuilding = engine.economy.getBuildingAtCell(cell.x, cell.y);
    if (clickedBuilding) {
      uiState.selectedBuildingId = clickedBuilding.id;
      uiState.selectedFlagId = null;
      hud.showBuildingInspector(clickedBuilding);
      updateBanner();
      return;
    }

    uiState.selectedBuildingId = null;
    hud.hideInspector();
  });

  window.addEventListener('mousemove', (e) => {
    if (isPanning) {
      camera.x = camStartX - (e.clientX - panStartX) / camera.zoom;
      camera.y = camStartY - (e.clientY - panStartY) / camera.zoom;
      return;
    }

    const cell = screenToGrid(e.clientX, e.clientY, camera, viewW, viewH, engine.world);
    uiState.hoveredCell = cell;

    if (uiState.selectedFlagId !== null && cell) {
      const nearFlag = findFlagOrBuildingEntrance(engine, cell.x, cell.y);
      const target = nearFlag ? nearFlag.coord : cell;
      uiState.roadPreviewPath = engine.roads.previewRoadPath(uiState.selectedFlagId, target);
    } else {
      uiState.roadPreviewPath = null;
    }
  });

  window.addEventListener('mouseup', (e) => {
    if (isPanning && (e.button === 2 || e.button === 1)) {
      const moved = Math.hypot(e.clientX - panStartX, e.clientY - panStartY);
      isPanning = false;
      if (moved < 5) {
        selectTool('select');
      }
    }
  });

  canvas.addEventListener(
    'wheel',
    (e) => {
      e.preventDefault();
      const zoomFactor = e.deltaY < 0 ? 1.12 : 0.89;
      const prevZoom = camera.zoom;
      const nextZoom = Math.max(0.44, Math.min(2.2, prevZoom * zoomFactor));

      const mx = e.clientX - viewW * 0.5;
      const my = e.clientY - viewH * 0.5;
      camera.x += mx / prevZoom - mx / nextZoom;
      camera.y += my / prevZoom - my / nextZoom;
      camera.zoom = nextZoom;
    },
    { passive: false }
  );

  let miniDragging = false;
  const moveCamToMini = (e: MouseEvent) => {
    const iso = minimap.minimapPointToIso(e.clientX, e.clientY);
    camera.x = iso.x;
    camera.y = iso.y;
  };
  minimapCanvas.addEventListener('mousedown', (e) => {
    miniDragging = true;
    moveCamToMini(e);
  });
  window.addEventListener('mousemove', (e) => {
    if (miniDragging) moveCamToMini(e);
  });
  window.addEventListener('mouseup', () => {
    miniDragging = false;
  });

  let lastTs = performance.now();
  let hudTimer = 0;

  const frame = (now: number) => {
    const dt = Math.min(0.1, (now - lastTs) / 1000);
    lastTs = now;

    const panSpeed = 540 / camera.zoom;
    if (keys.has('w') || keys.has('arrowup')) camera.y -= panSpeed * dt;
    if (keys.has('s') || keys.has('arrowdown')) camera.y += panSpeed * dt;
    if (keys.has('a') || keys.has('arrowleft')) camera.x -= panSpeed * dt;
    if (keys.has('d') || keys.has('arrowright')) camera.x += panSpeed * dt;

    engine.update(dt);

    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    renderer.render(ctx, viewW, viewH, camera, uiState, now / 1000, dt);
    minimap.render(camera, viewW, viewH);

    hudTimer += dt;
    if (hudTimer >= 0.2) {
      hudTimer = 0;
      hud.updateStats();
      if (uiState.selectedBuildingId !== null) {
        const b = engine.economy.getBuilding(uiState.selectedBuildingId);
        if (b) hud.showBuildingInspector(b);
      }
    }

    requestAnimationFrame(frame);
  };

  hud.updateStats();
  requestAnimationFrame(frame);
}

function findFlagNearCell(engine: GameEngine, x: number, y: number) {
  const exact = engine.roads.getFlagAt({ x, y });
  if (exact) return exact;
  for (const flag of engine.roads.allFlags) {
    if (Math.abs(flag.coord.x - x) <= 1 && Math.abs(flag.coord.y - y) <= 1) {
      return flag;
    }
  }
  return null;
}

function findFlagOrBuildingEntrance(engine: GameEngine, x: number, y: number) {
  const nearFlag = findFlagNearCell(engine, x, y);
  if (nearFlag) return nearFlag;
  // Clicking/hovering directly on any building while dragging a road snaps automatically to its front Flag!
  const b = engine.economy.getBuildingAtCell(x, y);
  if (b) {
    return engine.roads.getFlag(b.entranceFlagId);
  }
  return null;
}

bootstrap().catch((err) => {
  console.error('Bootstrap failed:', err);
});

