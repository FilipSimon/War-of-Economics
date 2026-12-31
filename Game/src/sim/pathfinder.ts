import type { GridCoord } from './types.ts';

const DIRS: ReadonlyArray<{ dx: number; dy: number; cost: number }> = [
  { dx: 1, dy: 0, cost: 1 },
  { dx: -1, dy: 0, cost: 1 },
  { dx: 0, dy: 1, cost: 1 },
  { dx: 0, dy: -1, cost: 1 },
  { dx: 1, dy: 1, cost: 1.414 },
  { dx: 1, dy: -1, cost: 1.414 },
  { dx: -1, dy: 1, cost: 1.414 },
  { dx: -1, dy: -1, cost: 1.414 }
];

export function findGridPath(
  start: GridCoord,
  goal: GridCoord,
  width: number,
  height: number,
  isPassable: (x: number, y: number) => boolean,
  stepCost: (x: number, y: number) => number
): GridCoord[] | null {
  const size = width * height;
  const gScore = new Float32Array(size).fill(Infinity);
  const fScore = new Float32Array(size).fill(Infinity);
  const cameFrom = new Int32Array(size).fill(-1);
  const closed = new Uint8Array(size);

  const idx = (x: number, y: number) => y * width + x;
  const startIdx = idx(start.x, start.y);
  const goalIdx = idx(goal.x, goal.y);

  const heuristic = (x: number, y: number) => {
    const dx = Math.abs(x - goal.x);
    const dy = Math.abs(y - goal.y);
    return Math.max(dx, dy) + (1.414 - 1) * Math.min(dx, dy);
  };

  gScore[startIdx] = 0;
  fScore[startIdx] = heuristic(start.x, start.y);

  // Simple binary min-heap on open indices
  const heap: number[] = [startIdx];
  const inOpen = new Uint8Array(size);
  inOpen[startIdx] = 1;

  const push = (node: number) => {
    heap.push(node);
    let i = heap.length - 1;
    while (i > 0) {
      const p = (i - 1) >> 1;
      if (fScore[heap[p]] <= fScore[heap[i]]) break;
      const tmp = heap[p];
      heap[p] = heap[i];
      heap[i] = tmp;
      i = p;
    }
  };

  const pop = (): number => {
    const top = heap[0];
    const last = heap.pop()!;
    if (heap.length > 0) {
      heap[0] = last;
      let i = 0;
      const n = heap.length;
      while (true) {
        let best = i;
        const l = i * 2 + 1;
        const r = i * 2 + 2;
        if (l < n && fScore[heap[l]] < fScore[heap[best]]) best = l;
        if (r < n && fScore[heap[r]] < fScore[heap[best]]) best = r;
        if (best === i) break;
        const tmp = heap[i];
        heap[i] = heap[best];
        heap[best] = tmp;
        i = best;
      }
    }
    return top;
  };

  while (heap.length > 0) {
    const current = pop();
    if (closed[current]) continue;
    closed[current] = 1;

    if (current === goalIdx) {
      const path: GridCoord[] = [];
      let cur = current;
      while (cur !== -1) {
        path.push({ x: cur % width, y: Math.floor(cur / width) });
        cur = cameFrom[cur];
      }
      path.reverse();
      return path;
    }

    const cx = current % width;
    const cy = Math.floor(current / width);

    for (const d of DIRS) {
      const nx = cx + d.dx;
      const ny = cy + d.dy;
      if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
      const nIdx = idx(nx, ny);
      if (closed[nIdx]) continue;
      if (!isPassable(nx, ny)) continue;

      // Prevent diagonal corner cutting
      if (d.dx !== 0 && d.dy !== 0) {
        if (!isPassable(cx + d.dx, cy) || !isPassable(cx, cy + d.dy)) continue;
      }

      const tentative = gScore[current] + d.cost * stepCost(nx, ny);
      if (tentative < gScore[nIdx]) {
        cameFrom[nIdx] = current;
        gScore[nIdx] = tentative;
        fScore[nIdx] = tentative + heuristic(nx, ny);
        inOpen[nIdx] = 1;
        push(nIdx);
      }
    }
  }

  return null;
}
