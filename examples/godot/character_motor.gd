# Godot 4.8, GDScript. Status: syntax-checked with gdparse, not run in the editor.
# Integration: attach to a CharacterBody3D with a CapsuleShape3D child named "Collision". Define the input actions
# move_left, move_right, move_forward, move_back, jump, sprint and crouch in the Input Map.
# Movement runs in _physics_process; edge-triggered input is latched in _unhandled_input so no press is lost between ticks.
extends CharacterBody3D

@export var jump_height := 1.2
@export var time_to_apex := 0.4
@export var min_jump_height := 0.4
@export var jump_cut_speed := 2.0
@export var fall_gravity_multiplier := 1.3
@export var coyote_ticks := 6
@export var buffer_ticks := 7
@export var walk_speed := 4.0
@export var sprint_speed := 7.0
@export var crouch_speed := 2.0
@export var ground_acceleration := 50.0
@export var ground_deceleration := 60.0
@export var air_acceleration := 12.0
@export var stand_height := 1.8
@export var crouch_height := 1.0
@export var max_fall_speed := 40.0

var _gravity := 0.0
var _launch_speed := 0.0
var _coyote := 0
var _buffer := 0
var _jump_active := false
var _jump_held := false
var _jump_start_y := 0.0
var _crouched := false
var _was_on_floor := false
@onready var _shape: CapsuleShape3D = $Collision.shape

func _ready() -> void:
	# Fixed-step solution: the apex lands exactly on tick n with height exactly jump_height (v -= g dt; y += v dt).
	var dt := 1.0 / Engine.physics_ticks_per_second
	var n := maxi(2, roundi(time_to_apex / dt))
	_gravity = 2.0 * jump_height / (dt * dt * n * (n - 1))
	_launch_speed = _gravity * n * dt
	floor_snap_length = 0.3          # keeps the body on slopes and stairs going down
	floor_max_angle = deg_to_rad(50.0)
	safe_margin = 0.01

func _unhandled_input(event: InputEvent) -> void:
	if event.is_action_pressed("jump"):
		_buffer = buffer_ticks + 1
		_jump_held = true
	elif event.is_action_released("jump"):
		_jump_held = false

func _physics_process(delta: float) -> void:
	_coyote = maxi(_coyote - 1, 0)
	_buffer = maxi(_buffer - 1, 0)
	_update_crouch()
	var on_floor := is_on_floor()
	if _was_on_floor and not on_floor and not _jump_active:
		_coyote = coyote_ticks
	_was_on_floor = on_floor
	if on_floor:
		_jump_active = false

	var axes := Input.get_vector("move_left", "move_right", "move_forward", "move_back")
	var wish := global_transform.basis * Vector3(axes.x, 0.0, axes.y)
	wish.y = 0.0
	var cap := crouch_speed if _crouched else (sprint_speed if Input.is_action_pressed("sprint") and axes.y < -0.5 else walk_speed)
	var horizontal := Vector3(velocity.x, 0.0, velocity.z)
	if on_floor:
		var speeding := horizontal.length() > cap + 0.01
		var rate := ground_acceleration if (wish.length_squared() > 0.0001 and not speeding) else ground_deceleration
		horizontal = horizontal.move_toward(wish * cap, rate * delta)
	elif wish.length_squared() > 0.0001:
		var direction := wish.normalized()
		var air_cap := cap * minf(wish.length(), 1.0)      # a half-pushed stick asks for half the speed, as on the ground
		var add := air_cap - horizontal.dot(direction)
		if add > 0.0:
			horizontal += direction * minf(air_acceleration * air_cap * delta, add)

	if _buffer > 0 and (on_floor or _coyote > 0):
		velocity.y = _launch_speed
		_jump_active = true
		_jump_start_y = global_position.y
		_buffer = 0
		_coyote = 0
		on_floor = false
	if _jump_active and velocity.y > 0.0 and not _jump_held:      # released: keep just enough speed to reach the minimum height
		var remaining := maxf(0.0, min_jump_height - (global_position.y - _jump_start_y))
		var half := _gravity * delta * 0.5
		velocity.y = minf(velocity.y, maxf(jump_cut_speed, half + sqrt(half * half + 2.0 * _gravity * remaining)))
	if not on_floor:
		var g := _gravity * (fall_gravity_multiplier if velocity.y < 0.0 else 1.0)
		velocity.y = maxf(velocity.y - g * delta, -max_fall_speed)

	velocity.x = horizontal.x
	velocity.z = horizontal.z
	move_and_slide()      # velocity stays in metres per second: move_and_slide applies the physics step itself

func _update_crouch() -> void:
	if Input.is_action_pressed("crouch"):
		_crouched = true
	elif _crouched and _can_stand():
		_crouched = false
	var h := crouch_height if _crouched else stand_height
	_shape.height = h
	$Collision.position.y = h * 0.5

# Ceiling check: test_move reports whether growing the body upward would hit something.
func _can_stand() -> bool:
	var grow := stand_height - _shape.height
	if grow <= 0.0:
		return true
	return not test_move(global_transform, Vector3.UP * grow)
