import { test } from 'node:test';
import assert from 'node:assert/strict';
import RAPIER from '@dimforge/rapier3d-compat';
import { FixedStepper, RapierCharacter } from '../examples/threejs/rapierCharacter.ts';
import type { MoveInput } from '../examples/threejs/rapierCharacter.ts';

await RAPIER.init();
const idle: MoveInput = { moveX: 0, moveZ: 0, jumpPressed: false, jumpHeld: false };

function level(): RAPIER.World {
  const world = new RAPIER.World({ x: 0, y: 0, z: 0 });
  world.createCollider(RAPIER.ColliderDesc.cuboid(50, 0.5, 50).setTranslation(0, -0.5, 0));
  return world;
}
function run(c: RapierCharacter, input: MoveInput | ((i: number) => MoveInput), ticks: number): void {
  for (let i = 0; i < ticks; i++) { c.tick(typeof input === 'function' ? input(i) : input); c.world.step(); }
}

test('falls onto the floor and reports grounded at a small offset', () => {
  const w = level(); const c = new RapierCharacter(RAPIER, w, { x: 0, y: 2, z: 0 });
  run(c, idle, 120);
  assert.ok(c.grounded);
  assert.ok(Math.abs(c.position.y - 0.9) < 0.05, `y ${c.position.y}`);   // capsule centre: half height 0.6 + radius 0.3
});

test('held jump reaches about the designed height; a tap is a short hop', () => {
  const w = level(); const c = new RapierCharacter(RAPIER, w, { x: 0, y: 0.95, z: 0 });
  run(c, idle, 60);
  const ground = c.position.y; let apex = ground;
  run(c, (i) => ({ ...idle, jumpPressed: i === 0, jumpHeld: true }), 1);
  for (let i = 0; i < 60; i++) { run(c, { ...idle, jumpHeld: true }, 1); apex = Math.max(apex, c.position.y); }
  assert.ok(Math.abs(apex - ground - 1.2) < 0.06, `held ${apex - ground}`);
  run(c, idle, 90);
  const g2 = c.position.y; let apex2 = g2;
  run(c, { ...idle, jumpPressed: true }, 1);
  for (let i = 0; i < 60; i++) { run(c, idle, 1); apex2 = Math.max(apex2, c.position.y); }
  assert.ok(Math.abs(apex2 - g2 - 0.4) < 0.03, `tap ${apex2 - g2}`);
});

test('input buffer fires on landing and coyote time allows a late jump off a ledge', () => {
  const w = level(); const c = new RapierCharacter(RAPIER, w, { x: 0, y: 1.3, z: 0 });
  let jumpedAfterLanding = false; let landed = false;
  for (let i = 0; i < 90; i++) {
    c.tick({ ...idle, jumpPressed: i === 6, jumpHeld: i === 6 }); w.step();
    if (c.grounded) landed = true;
    if (landed && c.vy > 1) jumpedAfterLanding = true;
  }
  assert.ok(jumpedAfterLanding, 'buffered press was lost');

  const w2 = new RAPIER.World({ x: 0, y: 0, z: 0 });
  w2.createCollider(RAPIER.ColliderDesc.cuboid(5, 0.5, 50).setTranslation(-5, -0.5, 0));
  const d = new RapierCharacter(RAPIER, w2, { x: -2, y: 0.95, z: 0 });
  run(d, idle, 60);
  let left = -1;
  for (let i = 0; i < 200 && left < 0; i++) { run(d, { ...idle, moveX: 1 }, 1); if (!d.grounded) left = i; }
  assert.ok(left >= 0, 'never left the ledge');
  run(d, { ...idle, moveX: 1 }, 2);
  run(d, { ...idle, moveX: 1, jumpPressed: true, jumpHeld: true }, 1);
  assert.ok(d.vy > 2, `coyote jump failed, vy ${d.vy}`);
});

test('autostep climbs 0.25 m stairs but not a 0.8 m wall', () => {
  const w = level();
  for (let k = 0; k < 6; k++) w.createCollider(RAPIER.ColliderDesc.cuboid(2, 0.125 * (k + 1), 0.2).setTranslation(0, 0.125 * (k + 1), 2 + 0.4 * k));
  w.createCollider(RAPIER.ColliderDesc.cuboid(2, 0.4, 0.5).setTranslation(10, 0.4, 3));
  const c = new RapierCharacter(RAPIER, w, { x: 0, y: 0.95, z: 0 });
  run(c, idle, 60);
  let top = 0;
  for (let i = 0; i < 150; i++) { run(c, { ...idle, moveZ: 1 }, 1); top = Math.max(top, c.position.y); }
  assert.ok(top > 0.9 + 1.2, `highest y ${top}`);
  const e = new RapierCharacter(RAPIER, w, { x: 10, y: 0.95, z: 0 });
  run(e, idle, 60);
  run(e, { ...idle, moveZ: 1 }, 120);
  assert.ok(e.position.z < 2.4 && e.position.y < 1.0, `wall z ${e.position.z} y ${e.position.y}`);
});

test('non-finite input does not poison the state', () => {
  const w = level(); const c = new RapierCharacter(RAPIER, w, { x: 0, y: 0.95, z: 0 });
  run(c, { moveX: Number.NaN, moveZ: Number.POSITIVE_INFINITY, jumpPressed: false, jumpHeld: false }, 30);
  assert.ok(Number.isFinite(c.position.x) && Number.isFinite(c.position.y) && Number.isFinite(c.position.z));
});

test('fixed stepper runs the right number of ticks and clamps a stall', () => {
  const s = new FixedStepper(60, 5); let n = 0;
  s.advance(1 / 30, () => n++);
  assert.equal(n, 2);
  n = 0; s.advance(2, () => n++);
  assert.equal(n, 5);
  n = 0; s.advance(Number.NaN, () => n++); s.advance(-1, () => n++);
  assert.equal(n, 0);
  assert.throws(() => new FixedStepper(0));
});
