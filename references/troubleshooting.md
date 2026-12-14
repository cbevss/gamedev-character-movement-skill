# Troubleshooting

Each entry is symptom, how to confirm, cause, fix. Confirm before fixing; most movement bugs have more than one candidate cause.

## Contents

- [Feel](#feel)
- [Collision](#collision)
- [Slopes and stairs](#slopes-and-stairs)
- [Timing and determinism](#timing-and-determinism)
- [Network](#network)
- [Engine-specific](#engine-specific)

## Feel

| Symptom | Confirm | Cause | Fix |
|---|---|---|---|
| Jump feels short | Log the apex height and tick | Continuous formula with a discrete integrator, or a release cut that ignores the minimum height | Solve for the discrete tick count; derive the cut speed from the height still to gain |
| Jump feels floaty | Compare rise and fall times | Same gravity on the way down | Fall multiplier of about 1.3, applied only when descending |
| Late jumps on ledges | Print grounded on the tick after leaving | No coyote window, or the window is set when jumping | Set coyote only on walking off; clear on jump |
| Dropped jump presses | Log presses and ticks | Press read in the fixed step on a frame with no tick | Latch in the frame loop; count the buffer in ticks |
| Phantom jumps | Count jumps per press | Buffer window too long or not cleared | Shorten; clear on use |
| Slow start, slow stop | Plot speed against ticks | Rates too low, or the decel applied twice when above the cap | One approach function; one rate chosen by state |
| Sprint feels sticky | Check the cap change | The cap drops instantly while speed stays above it | Use the decel rate for speed above the cap |

## Collision

| Symptom | Confirm | Cause | Fix |
|---|---|---|---|
| Vibrates against a wall | Log the distance to the wall each tick | Resting inside the skin, or push-out larger than the move | Skin back-off divided by the hit cosine; cap the depenetration |
| Passes through a thin floor | Raise the speed; does it pass? | Move longer than the collider, no sweep | Sweep, sub-step, or cap the per-tick distance |
| Sticks in corners | Log normals per iteration | Two planes handled as one | Slide along the crease; stop on the third plane |
| Gets stuck inside geometry | Overlap query at the position | A moving collider, or a teleport into geometry | Depenetrate in capped passes; reject teleports into geometry |
| Pushed up on walls | Check the hit normal's Y | Wall normal with a slight upward tilt treated as ground | Compare against the slope cosine, not zero |

## Slopes and stairs

| Symptom | Confirm | Cause | Fix |
|---|---|---|---|
| Hops down slopes | Log grounded per tick | Snap distance too small for the speed | Scale snap by speed times the tangent of the slope |
| Creeps on slopes | Zero input; log velocity | No stop-on-slope rule | Zero the slide on walkable slopes with no input |
| Cannot climb a stair | Log step-up attempts | Edge normal read as a wall, or the lift rejected | Ray for the face normal; validate the tread |
| Perches on step edges | Body hovers at an odd height on a corner | Round foot resting on the edge after the drop | Validate the tread height and lift as in the implementation notes |
| Climbs things it should not | Test with a step 5 cm over the limit | Step height too generous or no tread validation | Reject treads over the height; reject non-walkable treads |

## Timing and determinism

| Symptom | Confirm | Cause | Fix |
|---|---|---|---|
| Speed varies with frame rate | Run at 30 and 144 fps | Movement in the frame loop | Move to the fixed step |
| Two runs differ | Hash after N ticks | Wall clock, unseeded random, hash-ordered iteration, uninitialised data | Remove; use ticks; sort; zero-initialise |
| Differs only across machines | Same binary, different CPU | Floating-point differences | See compatibility; server authority; tolerance on the client |
| Differs after a tick-rate change | Compare jump heights | Constants in per-tick units | Store durations; derive per-tick values in `Prepare` |

## Network

| Symptom | Confirm | Cause | Fix |
|---|---|---|---|
| Rubber-banding when moving | Log the correction size each snapshot | Client and server step differ | One shared function; quantise before predicting; compare hashes |
| Corrections after every jump | Log by input | Jump press not in the packet, or buffered differently | Send the press as a button bit; derive buffer on both sides |
| Speed hack accepted | Send many moves per second | No rate cap or delta clamp | Rate cap; clamp the diagonal; drop unknown bits |
| Corrections at platform edges | Log platform position per side | Platform not part of the replayed state | Include the platform's tick-indexed position in the replay |

## Engine-specific

| Engine | Symptom | Cause | Fix |
|---|---|---|---|
| Unity | `isGrounded` flips every other frame | No downward push when grounded | Apply a small downward velocity while grounded |
| Unity | Camera jitters | Follow target moved in `FixedUpdate` without interpolation | Rigidbody interpolation, or follow an interpolated transform |
| Godot | Body is slow | `velocity` multiplied by delta | Remove the multiplication |
| Godot | Jump cancelled on slopes | Snap applied after launch | Snap is skipped when moving along `up_direction`; check `floor_snap_length` and launch order |
| Unreal | Corrections on a custom ability | Input not in the saved move or compressed flags | Add the bit and replicate it as in the example |
| Rapier | Grounded flickers | Zero downward movement requested | Apply gravity every tick; use the blocked-below test |
| Bevy | Visible stepping | Rendering from fixed-tick positions | Interpolate the rendered transform |
