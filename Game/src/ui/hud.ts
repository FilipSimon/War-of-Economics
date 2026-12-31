import type { ActiveTool } from '../render/worldRenderer.ts';
import type { GameEngine } from '../sim/gameEngine.ts';
import type { BuildingInstance, FlagNode } from '../sim/types.ts';

export interface HudCallbacks {
  onSelectTool: (tool: ActiveTool) => void;
  onToggleGrid: () => void;
  onSetSpeed: (speed: number) => void;
  onStartRoadFromFlag: (flagId: number) => void;
  onCloseInspector: () => void;
}

export class GameHud {
  private readonly engine: GameEngine;
  private readonly cb: HudCallbacks;

  private readonly elTimber = document.getElementById('res-timber')!;
  private readonly elPlanks = document.getElementById('res-planks')!;
  private readonly elStone = document.getElementById('res-stone')!;
  private readonly elFlags = document.getElementById('stat-flags')!;
  private readonly elCarriers = document.getElementById('stat-carriers')!;
  private readonly elDelivered = document.getElementById('stat-delivered')!;
  private readonly elModeBanner = document.getElementById('mode-banner')!;
  private readonly elInspector = document.getElementById('inspector-panel')!;
  private readonly elInspTitle = document.getElementById('insp-title')!;
  private readonly elInspBody = document.getElementById('insp-body')!;
  private readonly elInspActions = document.getElementById('insp-actions')!;
  private readonly elGridBtn = document.getElementById('btn-grid-toggle')!;

  private readonly toolButtons: NodeListOf<HTMLButtonElement>;
  private readonly speedButtons: NodeListOf<HTMLButtonElement>;

  constructor(engine: GameEngine, cb: HudCallbacks) {
    this.engine = engine;
    this.cb = cb;

    this.toolButtons = document.querySelectorAll<HTMLButtonElement>('.tool-btn[data-tool]');
    this.speedButtons = document.querySelectorAll<HTMLButtonElement>('.speed-btn[data-speed]');

    this.toolButtons.forEach((btn) => {
      btn.addEventListener('click', () => {
        const tool = btn.dataset.tool as ActiveTool;
        this.cb.onSelectTool(tool);
      });
    });

    this.speedButtons.forEach((btn) => {
      btn.addEventListener('click', () => {
        const speed = Number(btn.dataset.speed);
        this.cb.onSetSpeed(speed);
      });
    });

    this.elGridBtn.addEventListener('click', () => this.cb.onToggleGrid());
    document.getElementById('insp-close')!.addEventListener('click', () => this.cb.onCloseInspector());
  }

  updateStats(): void {
    const e = this.engine;
    this.elTimber.textContent = String(e.economy.stockpile.timber);
    this.elPlanks.textContent = String(e.economy.stockpile.planks);
    this.elStone.textContent = String(e.economy.stockpile.stone);
    this.elFlags.textContent = String(e.roads.allFlags.length);
    this.elCarriers.textContent = String(e.roads.allSegments.length);
    this.elDelivered.textContent = String(e.roads.totalGoodsDelivered);
  }

  setActiveTool(tool: ActiveTool): void {
    this.toolButtons.forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.tool === tool);
    });
  }

  setGridVisible(visible: boolean): void {
    this.elGridBtn.classList.toggle('active', visible);
    const cost = this.elGridBtn.querySelector('.tool-cost');
    if (cost) cost.textContent = visible ? 'Zapnuto' : 'Vypnuto';
  }

  setSpeed(speed: number): void {
    this.speedButtons.forEach((btn) => {
      btn.classList.toggle('active', Number(btn.dataset.speed) === speed);
    });
  }

  setModeBanner(text: string | null): void {
    if (!text) {
      this.elModeBanner.classList.add('hidden');
      return;
    }
    this.elModeBanner.textContent = text;
    this.elModeBanner.classList.remove('hidden');
  }

  showBuildingInspector(b: BuildingInstance): void {
    this.elInspector.classList.remove('hidden');
    this.elInspTitle.textContent = b.blueprint.displayName;

    const statusMap: Record<string, string> = {
      active: 'Aktivní',
      under_construction: `Ve výstavbě (${Math.round(b.constructionProgress * 100)} %)`,
      waiting_resources: 'Čeká na suroviny / plná vlajka',
      no_road: 'Není napojeno k Hradu!'
    };

    const rows: Array<[string, string]> = [
      ['Stav', statusMap[b.state] ?? b.state],
      ['Napojení k Hradu', b.connectedToHq ? 'Ano ✓' : 'Ne ✕']
    ];

    if (b.blueprint.role !== 'headquarters') {
      rows.push(['Produktivita', `${b.productivityPct} %`]);
      rows.push(['Vyrobeno celkem', `${b.producedCount} ks`]);
    }
    if (b.blueprint.inputResourceId) {
      rows.push(['Sklad suroviny', `${b.inputBuffer[b.blueprint.inputResourceId]} ks`]);
    }

    this.elInspBody.innerHTML = rows
      .map(([k, v]) => `<div class="insp-row"><span>${k}</span><strong>${v}</strong></div>`)
      .join('');

    this.elInspActions.innerHTML = '';
    const roadBtn = document.createElement('button');
    roadBtn.className = 'insp-action-btn';
    roadBtn.textContent = '⚑ Táhnout cestu z vlajky budovy';
    roadBtn.onclick = () => this.cb.onStartRoadFromFlag(b.entranceFlagId);
    this.elInspActions.appendChild(roadBtn);
  }

  showFlagInspector(flag: FlagNode): void {
    this.elInspector.classList.remove('hidden');
    this.elInspTitle.textContent = `Vlajka #${flag.id}`;
    this.elInspBody.innerHTML = `
      <div class="insp-row"><span>Napojené cesty</span><strong>${flag.connectedSegmentIds.length}</strong></div>
      <div class="insp-row"><span>Čekající zboží</span><strong>${flag.waitingGoods.length} / 8</strong></div>
    `;

    this.elInspActions.innerHTML = '';
    const roadBtn = document.createElement('button');
    roadBtn.className = 'insp-action-btn';
    roadBtn.textContent = '⚑ Postavit cestu od této vlajky';
    roadBtn.onclick = () => this.cb.onStartRoadFromFlag(flag.id);
    this.elInspActions.appendChild(roadBtn);
  }

  hideInspector(): void {
    this.elInspector.classList.add('hidden');
  }
}
