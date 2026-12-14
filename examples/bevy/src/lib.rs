// Bevy 0.20.1, Rust. Status: tested (cargo test, default features off, bevy_app/bevy_ecs/bevy_time/bevy_math only); not run in a window.
// Bevy core has no character controller. This is the movement state and the fixed-step system; ground queries come from your physics plugin through GroundProbe.
// Integration: add CharacterPlugin to the App. Spawn entities with Character, Transform and MoveWish. Render with transform
// interpolation (or smooth in a frame-rate system) because FixedUpdate runs at its own rate (64 Hz by default).
use bevy::prelude::*;

#[derive(Component)]
pub struct Character {
    pub velocity: Vec3,
    pub grounded: bool,
    pub coyote_ticks: u32,
    pub buffer_ticks: u32,
    pub walk_speed: f32,
    pub accel: f32,
    pub decel: f32,
    pub gravity: f32,
    pub launch_speed: f32,
}

impl Character {
    /// Gravity and launch speed for the fixed step of `hz`, so the apex is exactly `height` after `time_to_apex` (v -= g dt; y += v dt).
    pub fn new(height: f32, time_to_apex: f32, hz: f64) -> Self {
        let dt = (1.0 / hz) as f32;
        let n = (time_to_apex / dt).round().max(2.0);
        let gravity = 2.0 * height / (dt * dt * n * (n - 1.0));
        Self { velocity: Vec3::ZERO, grounded: false, coyote_ticks: 0, buffer_ticks: 0, walk_speed: 4.0, accel: 50.0, decel: 60.0, gravity, launch_speed: gravity * n * dt }
    }
}

#[derive(Component, Default)]
pub struct MoveWish {
    pub direction: Vec3,        // world space, length at most 1
    pub jump_pressed: bool,     // set by an input system; cleared by the movement system when consumed
}

/// Height of the ground below a point, or None. Implemented with your physics plugin's ray or shape cast.
#[derive(Resource, Default)]
pub struct GroundProbe {
    pub height_at: Option<fn(Vec3) -> Option<f32>>,
}

/// Moves `current` towards `target` by at most `max_delta`, never overshooting.
fn move_toward(current: Vec3, target: Vec3, max_delta: f32) -> Vec3 {
    let delta = target - current;
    let length = delta.length();
    if length <= max_delta || length < 1e-9 { target } else { current + delta * (max_delta / length) }
}

const COYOTE_TICKS: u32 = 6;
const BUFFER_TICKS: u32 = 7;

fn step(time: Res<Time<Fixed>>, probe: Res<GroundProbe>, mut query: Query<(&mut Character, &mut MoveWish, &mut Transform)>) {
    let dt = time.delta_secs();
    for (mut c, mut wish, mut transform) in &mut query {
        c.coyote_ticks = c.coyote_ticks.saturating_sub(1);
        c.buffer_ticks = c.buffer_ticks.saturating_sub(1);
        if wish.jump_pressed { c.buffer_ticks = BUFFER_TICKS + 1; wish.jump_pressed = false; }

        let target = wish.direction.clamp_length_max(1.0) * c.walk_speed;
        let rate = if wish.direction.length_squared() > 1e-4 { c.accel } else { c.decel };
        let horizontal = move_toward(Vec3::new(c.velocity.x, 0.0, c.velocity.z), target, rate * dt);
        c.velocity.x = horizontal.x;
        c.velocity.z = horizontal.z;

        if c.buffer_ticks > 0 && (c.grounded || c.coyote_ticks > 0) {
            c.velocity.y = c.launch_speed;
            c.buffer_ticks = 0;
            c.coyote_ticks = 0;
            c.grounded = false;
        }
        if !c.grounded { c.velocity.y -= c.gravity * dt; }

        let next = transform.translation + c.velocity * dt;
        let ground = probe.height_at.and_then(|f| f(next));
        let was_grounded = c.grounded;
        match ground {
            Some(h) if next.y <= h && c.velocity.y <= 0.0 => { transform.translation = Vec3::new(next.x, h, next.z); c.velocity.y = 0.0; c.grounded = true; }
            _ => { transform.translation = next; c.grounded = false; }
        }
        if was_grounded && !c.grounded && c.velocity.y <= 0.0 { c.coyote_ticks = COYOTE_TICKS; }
    }
}

pub struct CharacterPlugin;

impl Plugin for CharacterPlugin {
    fn build(&self, app: &mut App) {
        app.init_resource::<GroundProbe>()
            .insert_resource(Time::<Fixed>::from_hz(60.0))
            .add_systems(FixedUpdate, step);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::time::Duration;

    fn flat(_: Vec3) -> Option<f32> { Some(0.0) }

    fn world() -> (App, Entity) {
        let mut app = App::new();
        app.add_plugins(CharacterPlugin);
        app.world_mut().resource_mut::<GroundProbe>().height_at = Some(flat);
        let id = app.world_mut().spawn((Character::new(1.2, 0.4, 60.0), MoveWish::default(), Transform::from_xyz(0.0, 0.0, 0.0))).id();
        (app, id)
    }

    fn tick(app: &mut App) {
        app.world_mut().resource_mut::<Time<Fixed>>().advance_by(Duration::from_secs_f64(1.0 / 60.0));
        app.world_mut().run_schedule(FixedUpdate);
    }

    #[test]
    fn jump_apex_matches_design_height() {
        let (mut app, id) = world();
        tick(&mut app);
        assert!(app.world().get::<Character>(id).unwrap().grounded);
        app.world_mut().get_mut::<MoveWish>(id).unwrap().jump_pressed = true;
        let mut apex = 0.0_f32;
        for _ in 0..80 { tick(&mut app); apex = apex.max(app.world().get::<Transform>(id).unwrap().translation.y); }
        assert!((apex - 1.2).abs() < 0.03, "apex {apex}");
        assert!(app.world().get::<Character>(id).unwrap().grounded);
    }

    #[test]
    fn coyote_jump_works_after_walking_off_and_not_later() {
        let (mut app, id) = world();
        tick(&mut app);
        app.world_mut().get_mut::<Character>(id).unwrap().coyote_ticks = 0;
        // Raise the character so it is airborne, with coyote time as if it just left a ledge.
        app.world_mut().get_mut::<Transform>(id).unwrap().translation.y = 0.5;
        app.world_mut().get_mut::<Character>(id).unwrap().grounded = false;
        app.world_mut().get_mut::<Character>(id).unwrap().coyote_ticks = COYOTE_TICKS;
        app.world_mut().get_mut::<MoveWish>(id).unwrap().jump_pressed = true;
        tick(&mut app);
        assert!(app.world().get::<Character>(id).unwrap().velocity.y > 3.0);
        let (mut app, id) = world();
        app.world_mut().get_mut::<Transform>(id).unwrap().translation.y = 0.5;
        app.world_mut().get_mut::<MoveWish>(id).unwrap().jump_pressed = true;
        tick(&mut app);
        assert!(app.world().get::<Character>(id).unwrap().velocity.y < 0.0, "no coyote time, so no jump");
    }

    #[test]
    fn horizontal_speed_never_exceeds_the_cap_and_stops() {
        let (mut app, id) = world();
        tick(&mut app);
        app.world_mut().get_mut::<MoveWish>(id).unwrap().direction = Vec3::new(2.0, 0.0, 0.0);
        for _ in 0..60 { tick(&mut app); }
        let v = app.world().get::<Character>(id).unwrap().velocity.x;
        assert!((v - 4.0).abs() < 1e-4, "v {v}");
        app.world_mut().get_mut::<MoveWish>(id).unwrap().direction = Vec3::ZERO;
        for _ in 0..30 { tick(&mut app); }
        assert!(app.world().get::<Character>(id).unwrap().velocity.x.abs() < 1e-4);
    }
}
