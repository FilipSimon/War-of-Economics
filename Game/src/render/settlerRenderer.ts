import type { ResourceId } from '../sim/types.ts';

export type SettlerProfession = 'carrier' | 'woodcutter' | 'forester' | 'stonecutter' | 'fisherman';

export type SettlerAction =
  | 'idle'
  | 'walk'
  | 'carry'
  | 'chop'
  | 'plant'
  | 'mine'
  | 'fish';

export interface SettlerDrawParams {
  x: number;
  y: number;
  profession: SettlerProfession;
  action: SettlerAction;
  /** Screen-space movement/facing delta X (negative = left, positive = right) */
  dirX: number;
  /** Screen-space movement/facing delta Y (negative = walking UP/away from camera, positive = DOWN/towards camera) */
  dirY: number;
  /** Continuous animation clock in seconds */
  timeSec: number;
  /** Unique integer seed/id for phase offset & subtle outfit color variety */
  variantId: number;
  /** Carried resource when action === 'carry' */
  cargo?: ResourceId | null;
  /** Work progress 0..1 during 'chop' | 'plant' | 'mine' | 'fish' */
  workProgress?: number;
}

interface OutfitPalette {
  tunicLight: string;
  tunicDark: string;
  sleeve: string;
  trousers: string;
  hatMain: string;
  hatBrim: string;
  hatStyle: 'cap' | 'hood' | 'alpine' | 'straw' | 'apron_cap';
  hasApron?: boolean;
  apronColor?: string;
}

const CARRIER_TUNICS: ReadonlyArray<[string, string]> = [
  ['#b54532', '#7e2b1d'], // Terracotta red
  ['#c28d38', '#8c611e'], // Golden ochre
  ['#466e85', '#2c4959'], // Medieval woad blue
  ['#7c5836', '#543a21']  // Russet brown
];

function getOutfit(prof: SettlerProfession, variantId: number): OutfitPalette {
  switch (prof) {
    case 'carrier': {
      const [tunicLight, tunicDark] = CARRIER_TUNICS[Math.abs(variantId) % CARRIER_TUNICS.length];
      return {
        tunicLight,
        tunicDark,
        sleeve: '#dfd3ba',
        trousers: '#584430',
        hatMain: '#7d5c38',
        hatBrim: '#5e4326',
        hatStyle: variantId % 2 === 0 ? 'hood' : 'cap'
      };
    }
    case 'woodcutter':
      return {
        tunicLight: '#9e3b2b',
        tunicDark: '#6b2419',
        sleeve: '#e3d7be',
        trousers: '#4b3b2b',
        hatMain: '#5d4028',
        hatBrim: '#422c1a',
        hatStyle: 'cap'
      };
    case 'forester':
      return {
        tunicLight: '#3d6e35',
        tunicDark: '#264a21',
        sleeve: '#d2c8ae',
        trousers: '#4a3d2a',
        hatMain: '#2f5429',
        hatBrim: '#213d1c',
        hatStyle: 'alpine'
      };
    case 'stonecutter':
      return {
        tunicLight: '#8a867c',
        tunicDark: '#5e5b53',
        sleeve: '#ded5c3',
        trousers: '#47423b',
        hatMain: '#635849',
        hatBrim: '#473f34',
        hatStyle: 'apron_cap',
        hasApron: true,
        apronColor: '#9c7142'
      };
    case 'fisherman':
      return {
        tunicLight: '#3b6d7c',
        tunicDark: '#254854',
        sleeve: '#e8dec6',
        trousers: '#574938',
        hatMain: '#d8b467',
        hatBrim: '#b59043',
        hatStyle: 'straw'
      };
  }
}

/**
 * Draws an articulated, painterly 2.5D medieval settler at ~25px world scale with:
 * - True 4-way isometric orientation (front-left, front-right, back-left, back-right)
 * - Smooth 60 FPS limb walk cycle, torso lean, head bob & idle breathing
 * - Two-handed physical cargo carrying
 * - Profession-specific tools & lively work animations (chopping wood chips, pickaxe sparks, sapling planting, river fishing rod + bobber!)
 */
export function drawAnimatedSettler(ctx: CanvasRenderingContext2D, p: SettlerDrawParams): void {
  const outfit = getOutfit(p.profession, p.variantId);
  const facingLeft = p.dirX < -0.001;
  const facingAway = p.dirY < -0.10;
  const phaseOffset = (p.variantId * 1.73) % (Math.PI * 2);

  const isMoving = p.action === 'walk' || p.action === 'carry';
  const walkFreq = p.action === 'carry' ? 9.2 : 10.4;
  const cycle = p.timeSec * walkFreq + phaseOffset;

  const stride = isMoving ? Math.sin(cycle) : 0;
  const liftA = isMoving ? Math.max(0, -Math.cos(cycle)) * 2.2 : 0;
  const liftB = isMoving ? Math.max(0, Math.cos(cycle)) * 2.2 : 0;
  const bodyBob = isMoving
    ? Math.abs(Math.cos(cycle)) * 1.35
    : Math.sin(p.timeSec * 2.4 + phaseOffset) * 0.35;

  // Crouch & torso lean for work states
  let crouchY = 0;
  let torsoLean = isMoving ? 0.08 : 0;
  let chopSwing = 0; // -1 (raised overhead) .. +1 (struck target)

  if (p.action === 'plant') {
    crouchY = 3.6 + Math.sin(p.timeSec * 6) * 0.6;
    torsoLean = 0.28;
  } else if (p.action === 'chop' || p.action === 'mine') {
    const wCycle = (p.timeSec * 1.9 + phaseOffset) % 1;
    // Smooth wind-up (0..0.62), snappy strike (0.62..0.78), brief hold/recover (0.78..1.0)
    if (wCycle < 0.62) {
      const t = wCycle / 0.62;
      chopSwing = 0.8 - t * 1.85; // Rises up to -1.05
      torsoLean = -0.12 * t;
    } else if (wCycle < 0.78) {
      const t = (wCycle - 0.62) / 0.16;
      chopSwing = -1.05 + t * 2.05; // Strikes down to +1.0
      torsoLean = 0.24 * t;
    } else {
      const t = (wCycle - 0.78) / 0.22;
      chopSwing = 1.0 - t * 0.2;
      torsoLean = 0.24 * (1 - t);
    }
  } else if (p.action === 'fish') {
    torsoLean = 0.05;
  }

  ctx.save();
  ctx.translate(p.x, p.y);

  // Soft directional ground shadow
  ctx.save();
  ctx.translate(2.8, 1.0);
  ctx.rotate(0.15);
  ctx.scale(1, 0.46);
  const sGrad = ctx.createRadialGradient(0, 0, 1, 0, 0, 7.8);
  sGrad.addColorStop(0, 'rgba(14, 24, 10, 0.38)');
  sGrad.addColorStop(0.65, 'rgba(14, 24, 10, 0.18)');
  sGrad.addColorStop(1, 'rgba(14, 24, 10, 0)');
  ctx.fillStyle = sGrad;
  ctx.beginPath();
  ctx.arc(0, 0, 7.8, 0, Math.PI * 2);
  ctx.fill();
  ctx.restore();

  // Mirror horizontally when facing screen-left (canonical drawing faces screen-right: +X)
  if (facingLeft) {
    ctx.scale(-1, 1);
  }

  // Outline ink shared across parts
  ctx.lineJoin = 'round';
  ctx.lineCap = 'round';

  const hipY = -7.8 - bodyBob + crouchY * 0.55;

  // === 1. BACK LEG & BOOT ===
  drawLeg(ctx, -1.4 - stride * 3.1, hipY, -stride * 3.5, -liftB, outfit.trousers, true);

  // === 2. FRONT LEG & BOOT ===
  drawLeg(ctx, 1.3 + stride * 3.1, hipY, stride * 3.5, -liftA, outfit.trousers, false);

  // === 3. BACK ARM (behind torso) ===
  const shoulderY = hipY - 7.6 + crouchY * 0.3;
  ctx.save();
  ctx.translate(0, hipY);
  ctx.rotate(torsoLean);
  ctx.translate(0, -hipY);

  if (p.action === 'carry') {
    drawArm(ctx, 1.8, shoulderY, 5.2, shoulderY + 2.2, outfit.sleeve, true);
  } else if (p.action === 'chop' || p.action === 'mine') {
    const handX = 3.5 + chopSwing * 4.5;
    const handY = shoulderY - 2.0 + chopSwing * 5.8;
    drawArm(ctx, 1.6, shoulderY, handX, handY, outfit.sleeve, true);
  } else if (p.action === 'fish') {
    drawArm(ctx, 1.6, shoulderY, 6.2, shoulderY + 1.8, outfit.sleeve, true);
  } else if (p.action === 'plant') {
    const dig = Math.sin(p.timeSec * 8) * 1.4;
    drawArm(ctx, 1.6, shoulderY, 5.4, shoulderY + 5.2 + dig, outfit.sleeve, true);
  } else {
    // Natural counter-swing to front leg
    const swing = -stride * 3.6;
    drawArm(ctx, 1.4, shoulderY, 1.6 + swing, shoulderY + 5.6 - Math.abs(swing) * 0.25, outfit.sleeve, true);
  }

  // === 4. TORSO (Tunic, shading, belt, apron/satchel) ===
  drawTorso(ctx, hipY, shoulderY, outfit, facingAway);

  // === 5. HEAD & HEADGEAR (Front face vs Back of head!) ===
  const headY = shoulderY - 3.6;
  drawHeadAndHat(ctx, 0.4, headY, outfit, facingAway);

  // === 6. CARRIED CARGO OR ACTIVE TOOL ===
  if (p.action === 'carry' && p.cargo) {
    // Held snugly in front of chest (+X in canonical local coords)
    drawHeldCargo(ctx, p.cargo, 5.8, shoulderY + 2.4);
  } else if (p.action === 'walk' && p.profession !== 'carrier') {
    // Carry profession tool resting over shoulder / in hand while walking out!
    drawWalkingTool(ctx, p.profession, -1.2, shoulderY + 1.5);
  } else if (p.action === 'chop') {
    drawSwingingAxe(ctx, 3.6, shoulderY + 0.5, chopSwing);
  } else if (p.action === 'mine') {
    drawSwingingPickaxe(ctx, 3.6, shoulderY + 0.5, chopSwing);
  } else if (p.action === 'plant') {
    drawPlantingSaplingEffect(ctx, 7.5, 0.5 - crouchY * 0.3, p.timeSec);
  } else if (p.action === 'fish') {
    drawFishingRodAndBobber(ctx, 5.4, shoulderY + 1.6, p.timeSec, p.variantId);
  }

  // === 7. FRONT ARM (over torso & gripping cargo/tool!) ===
  if (p.action === 'carry') {
    drawArm(ctx, -1.8, shoulderY + 0.4, 4.6, shoulderY + 3.4, outfit.sleeve, false);
  } else if (p.action === 'chop' || p.action === 'mine') {
    const handX = 3.0 + chopSwing * 4.4;
    const handY = shoulderY - 1.2 + chopSwing * 5.8;
    drawArm(ctx, -1.6, shoulderY + 0.4, handX, handY, outfit.sleeve, false);
  } else if (p.action === 'fish') {
    drawArm(ctx, -1.5, shoulderY + 0.4, 5.4, shoulderY + 2.2, outfit.sleeve, false);
  } else if (p.action === 'plant') {
    const dig = Math.cos(p.timeSec * 8) * 1.4;
    drawArm(ctx, -1.5, shoulderY + 0.4, 4.8, shoulderY + 5.6 + dig, outfit.sleeve, false);
  } else {
    const swing = stride * 3.8;
    drawArm(ctx, -1.8, shoulderY + 0.4, -1.2 + swing, shoulderY + 5.8 - Math.abs(swing) * 0.25, outfit.sleeve, false);
  }

  ctx.restore(); // undo torsoLean

  // === 8. IMPACT SPARKS / WOOD CHIPS (in world orientation around strike point) ===
  if ((p.action === 'chop' || p.action === 'mine') && chopSwing > 0.72) {
    drawStrikeParticles(ctx, 10.5, -6.5, p.action === 'chop', p.timeSec);
  }

  ctx.restore();
}

function drawLeg(
  ctx: CanvasRenderingContext2D,
  hipX: number,
  hipY: number,
  footOffsetX: number,
  footLiftY: number,
  trouserColor: string,
  isBack: boolean
): void {
  const footX = hipX * 0.5 + footOffsetX;
  const footY = -1.0 + footLiftY;
  const kneeX = (hipX + footX) * 0.5 + 0.7;
  const kneeY = (hipY + footY) * 0.5;

  ctx.strokeStyle = isBack ? darkenHex(trouserColor, 0.78) : trouserColor;
  ctx.lineWidth = 2.7;
  ctx.beginPath();
  ctx.moveTo(hipX * 0.5, hipY);
  ctx.quadraticCurveTo(kneeX, kneeY, footX, footY);
  ctx.stroke();

  // Medieval leather boot
  ctx.fillStyle = isBack ? '#291c12' : '#3b2819';
  ctx.strokeStyle = 'rgba(24, 16, 10, 0.65)';
  ctx.lineWidth = 0.7;
  ctx.beginPath();
  ctx.ellipse(footX + 0.9, footY + 0.3, 2.3, 1.35, 0, 0, Math.PI * 2);
  ctx.fill();
  ctx.stroke();
}

function drawArm(
  ctx: CanvasRenderingContext2D,
  sx: number,
  sy: number,
  hx: number,
  hy: number,
  sleeveColor: string,
  isBack: boolean
): void {
  const elbowX = (sx + hx) * 0.5 - 0.6;
  const elbowY = (sy + hy) * 0.5 + 0.8;

  ctx.strokeStyle = 'rgba(34, 22, 14, 0.55)';
  ctx.lineWidth = 3.1;
  ctx.beginPath();
  ctx.moveTo(sx, sy);
  ctx.quadraticCurveTo(elbowX, elbowY, hx, hy);
  ctx.stroke();

  ctx.strokeStyle = isBack ? darkenHex(sleeveColor, 0.82) : sleeveColor;
  ctx.lineWidth = 2.1;
  ctx.beginPath();
  ctx.moveTo(sx, sy);
  ctx.quadraticCurveTo(elbowX, elbowY, hx, hy);
  ctx.stroke();

  // Warm hand
  ctx.fillStyle = isBack ? '#c49a76' : '#e0b48d';
  ctx.beginPath();
  ctx.arc(hx, hy, 1.25, 0, Math.PI * 2);
  ctx.fill();
}

function drawTorso(
  ctx: CanvasRenderingContext2D,
  hipY: number,
  shoulderY: number,
  outfit: OutfitPalette,
  facingAway: boolean
): void {
  const topY = shoulderY - 0.8;
  const botY = hipY + 1.4;

  // Tunic silhouette with flared medieval skirt hem
  ctx.save();
  ctx.beginPath();
  ctx.moveTo(-3.3, topY);
  ctx.lineTo(3.3, topY);
  ctx.lineTo(4.1, botY);
  ctx.lineTo(-4.0, botY);
  ctx.closePath();

  // Two-tone painterly sunlit left / shaded right gradient
  const grad = ctx.createLinearGradient(-3.8, topY, 4.0, botY);
  grad.addColorStop(0, outfit.tunicLight);
  grad.addColorStop(0.58, outfit.tunicLight);
  grad.addColorStop(1, outfit.tunicDark);
  ctx.fillStyle = grad;
  ctx.fill();

  ctx.strokeStyle = 'rgba(32, 20, 12, 0.58)';
  ctx.lineWidth = 0.85;
  ctx.stroke();

  // Front V-neck linen collar OR back shoulder seam
  if (!facingAway) {
    ctx.strokeStyle = '#e8dec6';
    ctx.lineWidth = 1.0;
    ctx.beginPath();
    ctx.moveTo(-1.1, topY + 0.3);
    ctx.lineTo(0.6, topY + 2.5);
    ctx.lineTo(1.7, topY + 0.3);
    ctx.stroke();
  }

  // Stonecutter leather apron (front only) or Forester diagonal leather strap
  if (outfit.hasApron && !facingAway) {
    ctx.fillStyle = outfit.apronColor ?? '#9c7142';
    ctx.fillRect(-2.1, topY + 1.8, 5.0, botY - topY - 2.0);
  } else if (outfit.hatStyle === 'alpine') {
    ctx.strokeStyle = '#4f351d';
    ctx.lineWidth = 1.3;
    ctx.beginPath();
    ctx.moveTo(-2.6, topY + 0.4);
    ctx.lineTo(3.0, botY - 1.4);
    ctx.stroke();
  }

  // Dark leather belt + brass buckle (buckle only in front!)
  const beltY = (topY + botY) * 0.54;
  ctx.fillStyle = '#332012';
  ctx.fillRect(-3.6, beltY, 7.3, 1.5);
  if (!facingAway) {
    ctx.fillStyle = '#e8c15a';
    ctx.fillRect(0.2, beltY + 0.1, 1.5, 1.3);
  }
  ctx.restore();
}

function drawHeadAndHat(
  ctx: CanvasRenderingContext2D,
  cx: number,
  cy: number,
  outfit: OutfitPalette,
  facingAway: boolean
): void {
  // Head sphere
  ctx.fillStyle = facingAway ? '#61452d' : '#e6ba93';
  ctx.strokeStyle = 'rgba(36, 22, 12, 0.55)';
  ctx.lineWidth = 0.75;
  ctx.beginPath();
  ctx.arc(cx, cy, 3.05, 0, Math.PI * 2);
  ctx.fill();
  ctx.stroke();

  if (!facingAway) {
    // Subtle cheek shade & tiny eye dot facing +X so the villager feels alive!
    ctx.fillStyle = 'rgba(168, 112, 76, 0.35)';
    ctx.beginPath();
    ctx.arc(cx + 0.7, cy + 0.8, 1.8, 0, Math.PI);
    ctx.fill();

    ctx.fillStyle = '#2e2016';
    ctx.beginPath();
    ctx.arc(cx + 1.55, cy - 0.25, 0.52, 0, Math.PI * 2);
    ctx.fill();
  }

  // Profession Headgear
  ctx.save();
  if (outfit.hatStyle === 'straw') {
    // Wide-brimmed golden fisherman straw hat
    ctx.fillStyle = outfit.hatBrim;
    ctx.strokeStyle = 'rgba(54, 38, 16, 0.6)';
    ctx.lineWidth = 0.7;
    ctx.beginPath();
    ctx.ellipse(cx, cy - 1.9, 5.4, 1.7, -0.06, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();

    ctx.fillStyle = outfit.hatMain;
    ctx.beginPath();
    ctx.arc(cx, cy - 2.3, 2.7, Math.PI, 0);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
  } else if (outfit.hatStyle === 'alpine') {
    // Forester green felt hat with tiny red/white feather!
    ctx.fillStyle = outfit.hatBrim;
    ctx.beginPath();
    ctx.ellipse(cx, cy - 1.8, 4.4, 1.4, -0.08, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = outfit.hatMain;
    ctx.beginPath();
    ctx.moveTo(cx - 2.7, cy - 1.9);
    ctx.quadraticCurveTo(cx - 0.3, cy - 6.0, cx + 2.6, cy - 1.9);
    ctx.closePath();
    ctx.fill();
    // Tiny cream feather
    ctx.strokeStyle = '#f2ead4';
    ctx.lineWidth = 1.1;
    ctx.beginPath();
    ctx.moveTo(cx - 1.4, cy - 3.2);
    ctx.quadraticCurveTo(cx - 3.4, cy - 5.8, cx - 2.6, cy - 6.8);
    ctx.stroke();
  } else if (outfit.hatStyle === 'hood') {
    // Medieval peasant cowl / hood wrapping back of head & neck
    ctx.fillStyle = outfit.hatMain;
    ctx.strokeStyle = 'rgba(36, 22, 12, 0.55)';
    ctx.lineWidth = 0.7;
    ctx.beginPath();
    if (facingAway) {
      ctx.arc(cx, cy - 0.3, 3.35, 0, Math.PI * 2);
    } else {
      ctx.arc(cx - 0.4, cy - 0.5, 3.3, Math.PI * 0.58, Math.PI * 1.95);
      ctx.lineTo(cx - 1.5, cy + 2.6);
    }
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
  } else {
    // Soft wool peasant cap
    ctx.fillStyle = outfit.hatMain;
    ctx.strokeStyle = 'rgba(36, 22, 12, 0.55)';
    ctx.lineWidth = 0.7;
    ctx.beginPath();
    ctx.ellipse(cx - 0.2, cy - 2.1, 3.5, 2.0, -0.1, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
  }
  ctx.restore();
}

function drawHeldCargo(ctx: CanvasRenderingContext2D, res: ResourceId, x: number, y: number): void {
  ctx.save();
  ctx.translate(x, y);
  if (res === 'timber') {
    ctx.fillStyle = '#5c3a1e';
    ctx.strokeStyle = '#2b190a';
    ctx.lineWidth = 0.8;
    ctx.beginPath();
    ctx.roundRect(-5.2, -2.6, 10.4, 5.2, 1.8);
    ctx.fill();
    ctx.stroke();
    ctx.fillStyle = '#deb47c';
    ctx.beginPath();
    ctx.arc(4.0, 0, 1.9, 0, Math.PI * 2);
    ctx.fill();
  } else if (res === 'planks') {
    ctx.fillStyle = '#d9a45b';
    ctx.strokeStyle = '#6b471e';
    ctx.lineWidth = 0.75;
    ctx.fillRect(-5.4, -3.2, 10.8, 2.9);
    ctx.strokeRect(-5.4, -3.2, 10.8, 2.9);
    ctx.fillStyle = '#efc47d';
    ctx.fillRect(-4.6, -0.4, 10.4, 2.9);
    ctx.strokeRect(-4.6, -0.4, 10.4, 2.9);
  } else if (res === 'fish') {
    ctx.fillStyle = '#87c3d6';
    ctx.strokeStyle = '#284a57';
    ctx.lineWidth = 0.8;
    ctx.beginPath();
    ctx.ellipse(-0.5, 0, 4.6, 2.2, -0.15, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.beginPath();
    ctx.moveTo(3.6, -0.3);
    ctx.lineTo(6.0, -2.3);
    ctx.lineTo(5.8, 2.0);
    ctx.closePath();
    ctx.fill();
  } else {
    ctx.fillStyle = '#bab8ae';
    ctx.strokeStyle = '#4d4c46';
    ctx.lineWidth = 0.85;
    ctx.beginPath();
    ctx.moveTo(-4.2, 2.4);
    ctx.lineTo(-3.8, -2.8);
    ctx.lineTo(1.4, -3.6);
    ctx.lineTo(4.6, -0.8);
    ctx.lineTo(3.8, 2.8);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
  }
  ctx.restore();
}

function drawWalkingTool(ctx: CanvasRenderingContext2D, prof: SettlerProfession, x: number, y: number): void {
  ctx.save();
  ctx.translate(x, y);
  if (prof === 'woodcutter') {
    // Axe resting diagonally over shoulder
    ctx.strokeStyle = '#6e4927';
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    ctx.moveTo(2.5, 3.0);
    ctx.lineTo(-5.5, -5.5);
    ctx.stroke();
    ctx.fillStyle = '#c6ccd2';
    ctx.strokeStyle = '#4a5056';
    ctx.lineWidth = 0.8;
    ctx.beginPath();
    ctx.moveTo(-4.8, -4.8);
    ctx.lineTo(-7.6, -3.0);
    ctx.lineTo(-6.2, -1.2);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();
  } else if (prof === 'stonecutter') {
    // Pickaxe over shoulder
    ctx.strokeStyle = '#6e4927';
    ctx.lineWidth = 1.6;
    ctx.beginPath();
    ctx.moveTo(2.5, 3.0);
    ctx.lineTo(-5.2, -5.2);
    ctx.stroke();
    ctx.strokeStyle = '#aeb5bc';
    ctx.lineWidth = 1.8;
    ctx.beginPath();
    ctx.moveTo(-7.4, -2.8);
    ctx.quadraticCurveTo(-5.2, -5.4, -2.6, -7.2);
    ctx.stroke();
  } else if (prof === 'fisherman') {
    // Long slender wooden fishing pole over shoulder
    ctx.strokeStyle = '#8c6234';
    ctx.lineWidth = 1.3;
    ctx.beginPath();
    ctx.moveTo(3.0, 3.2);
    ctx.lineTo(-10.5, -10.0);
    ctx.stroke();
  } else if (prof === 'forester') {
    // Small green sapling held in hand
    ctx.fillStyle = '#4e9a36';
    ctx.beginPath();
    ctx.moveTo(5.5, -3.5);
    ctx.lineTo(3.2, 1.5);
    ctx.lineTo(7.8, 1.5);
    ctx.closePath();
    ctx.fill();
  }
  ctx.restore();
}

function drawSwingingAxe(ctx: CanvasRenderingContext2D, pivotX: number, pivotY: number, chopSwing: number): void {
  ctx.save();
  ctx.translate(pivotX, pivotY);
  ctx.rotate(chopSwing * 1.15 - 0.35);
  // Wooden handle
  ctx.strokeStyle = '#6e4927';
  ctx.lineWidth = 1.7;
  ctx.beginPath();
  ctx.moveTo(0, 0);
  ctx.lineTo(9.5, -4.5);
  ctx.stroke();
  // Gleaming steel axe blade
  ctx.fillStyle = '#d2d8de';
  ctx.strokeStyle = '#484e54';
  ctx.lineWidth = 0.8;
  ctx.beginPath();
  ctx.moveTo(7.8, -3.8);
  ctx.lineTo(10.6, -5.0);
  ctx.lineTo(11.4, -1.0);
  ctx.lineTo(8.2, -1.6);
  ctx.closePath();
  ctx.fill();
  ctx.stroke();
  ctx.restore();
}

function drawSwingingPickaxe(ctx: CanvasRenderingContext2D, pivotX: number, pivotY: number, chopSwing: number): void {
  ctx.save();
  ctx.translate(pivotX, pivotY);
  ctx.rotate(chopSwing * 1.2 - 0.4);
  ctx.strokeStyle = '#6e4927';
  ctx.lineWidth = 1.7;
  ctx.beginPath();
  ctx.moveTo(0, 0);
  ctx.lineTo(9.2, -4.5);
  ctx.stroke();
  // Curved iron pick head
  ctx.strokeStyle = '#c2c8ce';
  ctx.lineWidth = 2.0;
  ctx.beginPath();
  ctx.moveTo(7.2, -7.8);
  ctx.quadraticCurveTo(9.4, -4.5, 10.6, -0.6);
  ctx.stroke();
  ctx.restore();
}

function drawPlantingSaplingEffect(ctx: CanvasRenderingContext2D, x: number, y: number, timeSec: number): void {
  const grow = 0.65 + (Math.sin(timeSec * 3) * 0.5 + 0.5) * 0.35;
  ctx.save();
  ctx.translate(x, y);
  // Fresh dug earth mound
  ctx.fillStyle = '#6e5032';
  ctx.beginPath();
  ctx.ellipse(0, 0, 4.2, 1.9, 0, 0, Math.PI * 2);
  ctx.fill();
  // Tiny vibrant green pine sprout
  ctx.scale(grow, grow);
  ctx.fillStyle = '#5ab83c';
  ctx.beginPath();
  ctx.moveTo(0, -7.5);
  ctx.lineTo(-3.2, -1.0);
  ctx.lineTo(3.2, -1.0);
  ctx.closePath();
  ctx.fill();
  ctx.restore();
}

function drawFishingRodAndBobber(
  ctx: CanvasRenderingContext2D,
  handX: number,
  handY: number,
  timeSec: number,
  variantId: number
): void {
  ctx.save();
  const bend = Math.sin(timeSec * 2.2 + variantId) * 0.8;
  const tipX = handX + 16.5;
  const tipY = handY - 10.5 + bend;

  // Curved bamboo rod
  ctx.strokeStyle = '#8f6535';
  ctx.lineWidth = 1.4;
  ctx.beginPath();
  ctx.moveTo(handX - 1.5, handY + 1.0);
  ctx.quadraticCurveTo(handX + 7.5, handY - 7.5, tipX, tipY);
  ctx.stroke();

  // Translucent fishing line down to river surface
  const bobX = tipX + 4.5;
  const bobY = 4.5 + Math.sin(timeSec * 3.4 + variantId) * 0.9;
  ctx.strokeStyle = 'rgba(235, 245, 255, 0.55)';
  ctx.lineWidth = 0.65;
  ctx.beginPath();
  ctx.moveTo(tipX, tipY);
  ctx.lineTo(bobX, bobY);
  ctx.stroke();

  // Water ripple ring around bobber
  const rippleR = 2.5 + ((timeSec * 4.5) % 5.5);
  const rippleA = Math.max(0, 1 - rippleR / 8) * 0.45;
  ctx.strokeStyle = `rgba(220, 248, 255, ${rippleA.toFixed(2)})`;
  ctx.lineWidth = 0.8;
  ctx.beginPath();
  ctx.ellipse(bobX, bobY + 0.5, rippleR, rippleR * 0.48, 0, 0, Math.PI * 2);
  ctx.stroke();

  // Red & white fishing float bobber
  ctx.fillStyle = '#e03b2f';
  ctx.beginPath();
  ctx.arc(bobX, bobY, 1.45, 0, Math.PI * 2);
  ctx.fill();
  ctx.fillStyle = '#ffffff';
  ctx.beginPath();
  ctx.arc(bobX, bobY - 0.6, 0.8, 0, Math.PI * 2);
  ctx.fill();
  ctx.restore();
}

function drawStrikeParticles(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  isWood: boolean,
  timeSec: number
): void {
  ctx.save();
  ctx.fillStyle = isWood ? '#e2b874' : '#dcdad2';
  for (let i = 0; i < 4; i++) {
    const ang = -0.4 - i * 0.55 + Math.sin(timeSec * 20 + i) * 0.2;
    const dist = 2.5 + ((timeSec * 28 + i * 2.1) % 6.5);
    const px = x + Math.cos(ang) * dist;
    const py = y + Math.sin(ang) * dist;
    ctx.beginPath();
    ctx.arc(px, py, isWood ? 1.15 : 1.0, 0, Math.PI * 2);
    ctx.fill();
  }
  ctx.restore();
}

function darkenHex(hex: string, factor: number): string {
  const clean = hex.replace('#', '');
  const num = parseInt(clean, 16);
  const r = Math.max(0, Math.min(255, Math.round(((num >> 16) & 255) * factor)));
  const g = Math.max(0, Math.min(255, Math.round(((num >> 8) & 255) * factor)));
  const b = Math.max(0, Math.min(255, Math.round((num & 255) * factor)));
  return `rgb(${r},${g},${b})`;
}
