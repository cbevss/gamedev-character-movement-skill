// three.js r187 with @dimforge/rapier3d-compat 0.12.0, TypeScript (erasable syntax, runs under Node type stripping).
// Status: tested headless by tests/rapier.test.ts (no rendering). three.js has no physics; Rapier's KinematicCharacterController supplies
// collide-and-slide, slope limits, autostep and ground snap. This file adds what it does not: fixed-step accumulation, designed jump,
// coyote time, input buffering and variable jump height, all counted in ticks.
// Integration: await RAPIER.init(), build a World with fixed colliders, create RapierCharacter, call stepper.advance(frameSeconds, ...)
// from requestAnimationFrame, and copy position (interpolated by alpha) to the mesh.
import type RAPIER from '@dimforge/rapier3d-compat';

export interface MoveInput { moveX: number; moveZ: number; jumpPressed: boolean; jumpHeld: boolean }

export interface Options {
  hz: number; radius: number; halfHeight: number; walkSpeed: number; accel: number; decel: number; airAccel: number;
  jumpHeight: number; timeToApex: number; minJumpHeight: number; jumpCutSpeed: number; coyoteTicks: number; bufferTicks: number;
  maxStepHeight: number; maxSlopeDegrees: number; snapDistance: number; maxFallSpeed: number;
}

export const defaultOptions: Options = {
  hz: 60, radius: 0.3, halfHeight: 0.6, walkSpeed: 4, accel: 50, decel: 60, airAccel: 12, jumpHeight: 1.2, timeToApex: 0.4,
  minJumpHeight: 0.4, jumpCutSpeed: 2, coyoteTicks: 6, bufferTicks: 7, maxStepHeight: 0.4, maxSlopeDegrees: 50, snapDistance: 0.3, maxFallSpeed: 40,
};

/** Runs a fixed number of ticks per second from variable frame times. Clamps catch-up so a stall cannot cause a spiral. */
export class FixedStepper {
  private accumulator = 0;
  readonly hz: number;
  readonly maxStepsPerFrame: number;
  constructor(hz: number, maxStepsPerFrame = 5) {
    this.hz = hz;
    this.maxStepsPerFrame = maxStepsPerFrame;
    if (!(hz > 0) || maxStepsPerFrame < 1) throw new RangeError('hz must be positive and maxStepsPerFrame at least 1');
  }
  /** Returns the interpolation alpha for rendering. */
  advance(frameSeconds: number, tick: () => void): number {
    if (!Number.isFinite(frameSeconds) || frameSeconds < 0) frameSeconds = 0;
    const dt = 1 / this.hz;
    this.accumulator += frameSeconds;
    let steps = 0;
    while (this.accumulator >= dt && steps < this.maxStepsPerFrame) { tick(); this.accumulator -= dt; steps++; }
    if (steps === this.maxStepsPerFrame) this.accumulator = 0;   // drop the backlog instead of chasing it
    return this.accumulator / dt;
  }
}

export class RapierCharacter {
  readonly body: RAPIER.RigidBody;
  readonly collider: RAPIER.Collider;
  private readonly controller: RAPIER.KinematicCharacterController;
  private readonly o: Options;
  private readonly gravity: number;
  private readonly launchSpeed: number;
  vx = 0; vy = 0; vz = 0;
  grounded = false;
  private coyote = 0; private buffer = 0; private jumping = false; private jumpStartY = 0;

  readonly world: RAPIER.World;

  constructor(R: typeof RAPIER, world: RAPIER.World, start: { x: number; y: number; z: number }, options: Partial<Options> = {}) {
    this.world = world;
    this.o = { ...defaultOptions, ...options };
    const o = this.o;
    const dt = 1 / o.hz;
    const n = Math.max(2, Math.round(o.timeToApex / dt));
    this.gravity = (2 * o.jumpHeight) / (dt * dt * n * (n - 1));   // apex on tick n at exactly jumpHeight for v -= g dt; y += v dt
    this.launchSpeed = this.gravity * n * dt;
    world.timestep = dt;
    this.body = world.createRigidBody(R.RigidBodyDesc.kinematicPositionBased().setTranslation(start.x, start.y, start.z));
    this.collider = world.createCollider(R.ColliderDesc.capsule(o.halfHeight, o.radius), this.body);
    this.controller = world.createCharacterController(0.02);
    this.controller.setUp({ x: 0, y: 1, z: 0 });
    this.controller.setSlideEnabled(true);
    this.controller.enableAutostep(o.maxStepHeight, 0.1, false);
    this.controller.setMaxSlopeClimbAngle((o.maxSlopeDegrees * Math.PI) / 180);
    this.controller.setMinSlopeSlideAngle((o.maxSlopeDegrees * Math.PI) / 180);
    this.controller.enableSnapToGround(o.snapDistance);
  }

  get position(): { x: number; y: number; z: number } { return this.body.translation(); }

  /** One fixed tick. Call world.step() after it. */
  tick(input: MoveInput): void {
    const o = this.o, dt = 1 / o.hz;
    const wishX = Number.isFinite(input.moveX) ? Math.max(-1, Math.min(1, input.moveX)) : 0;
    const wishZ = Number.isFinite(input.moveZ) ? Math.max(-1, Math.min(1, input.moveZ)) : 0;
    this.coyote = Math.max(0, this.coyote - 1);
    this.buffer = Math.max(0, this.buffer - 1);
    if (input.jumpPressed) this.buffer = o.bufferTicks + 1;

    const len = Math.hypot(wishX, wishZ), scale = len > 1 ? 1 / len : 1;
    const tx = wishX * scale * o.walkSpeed, tz = wishZ * scale * o.walkSpeed;
    const rate = (this.grounded ? (len > 1e-3 ? o.accel : o.decel) : o.airAccel) * dt;
    const dx = tx - this.vx, dz = tz - this.vz, dl = Math.hypot(dx, dz);
    if (dl <= rate || dl < 1e-9) { this.vx = tx; this.vz = tz; } else { this.vx += (dx / dl) * rate; this.vz += (dz / dl) * rate; }

    if (this.buffer > 0 && (this.grounded || this.coyote > 0)) {
      this.vy = this.launchSpeed; this.jumping = true; this.jumpStartY = this.position.y;
      this.buffer = 0; this.coyote = 0; this.grounded = false;
    }
    if (this.jumping && this.vy > 0 && !input.jumpHeld) {      // released: keep just enough speed to reach the minimum height
      const remaining = Math.max(0, o.minJumpHeight - (this.position.y - this.jumpStartY)), half = this.gravity * dt / 2;
      this.vy = Math.min(this.vy, Math.max(o.jumpCutSpeed, half + Math.sqrt(half * half + 2 * this.gravity * remaining)));
    }
    // Gravity is applied every tick, grounded or not. A body that asks for zero downward movement gives the controller nothing to
    // collide with, so its grounded flag flickers.
    this.vy = Math.max(this.vy - this.gravity * (this.vy < 0 ? 1.3 : 1) * dt, -o.maxFallSpeed);

    const wasGrounded = this.grounded;
    this.controller.computeColliderMovement(this.collider, { x: this.vx * dt, y: this.vy * dt, z: this.vz * dt });
    const m = this.controller.computedMovement();
    const p = this.body.translation();
    this.body.setNextKinematicTranslation({ x: p.x + m.x, y: p.y + m.y, z: p.z + m.z });
    // Grounded when the controller says so, or when downward motion was cut short by something below (computedGrounded can lag a tick).
    const blockedBelow = this.vy < 0 && m.y > this.vy * dt + 1e-4;
    this.grounded = (this.controller.computedGrounded() || blockedBelow) && this.vy <= 0;
    if (this.grounded) { this.vy = 0; this.jumping = false; }
    else if (m.y < this.vy * dt - 1e-6 && this.vy > 0) this.vy = 0;                    // head bump
    if (wasGrounded && !this.grounded && !this.jumping) this.coyote = o.coyoteTicks;
  }
}
