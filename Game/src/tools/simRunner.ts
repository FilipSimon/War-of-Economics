import { GameEngine } from '../sim/gameEngine.ts';

declare const process: { argv: string[] };
const seed = Number(process.argv[2] ?? 1348);
const ticks = Number(process.argv[3] ?? 6000);

const t0 = performance.now();
const engine = new GameEngine(seed, true);
for (let i = 0; i < ticks; i++) {
  engine.stepFixed(0.1);
}
const elapsedMs = Math.max(0.1, performance.now() - t0);
const ticksPerSec = Math.round(ticks / (elapsedMs / 1000));

console.log('============================================================');
console.log(` THE WAR OF LOGISTIC (Settlers-2 Sim) — Seed ${seed}`);
console.log('============================================================');
console.log(` Simulated time : ${(ticks * 0.1).toFixed(0)} s (${ticks} ticks)`);
console.log(` Real execution : ${elapsedMs.toFixed(1)} ms (${ticksPerSec.toLocaleString()} ticks/sec)`);
console.log(` Flags / Roads  : ${engine.roads.allFlags.length} flags, ${engine.roads.allSegments.length} road segments`);
console.log(` Logistics      : ${engine.roads.totalGoodsDelivered} delivered, peak flag queue = ${engine.roads.peakFlagQueue}/8`);
console.log(
  ` Stockpile      : Timber=${engine.economy.stockpile.timber}, Planks=${engine.economy.stockpile.planks}, Stone=${engine.economy.stockpile.stone}, Fish=${engine.economy.stockpile.fish}`
);
console.log('------------------------------------------------------------');
for (const b of engine.economy.buildings) {
  console.log(
    `  - ${b.blueprint.displayName.padEnd(12)} @ (${b.origin.x},${b.origin.y}) | ${b.state.padEnd(17)} | Prod=${b.producedCount} (${b.productivityPct}%)`
  );
}
console.log('============================================================');

