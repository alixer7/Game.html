# Driving model

An arcade car with rules that can be learned. It is computed by the game itself (`Core/Physics/VehicleSim.cs`), not by Unity's
physics, at 100 steps per second with five substeps each.

## What the player can use

- **Grip and slides.** Without the brake the car grips and follows the steering, with a turning circle that grows with speed.
  Brake while steering above about 80 km/h and it starts to slide: tighter turns, less speed lost than with brakes alone. It
  keeps sliding for as long as the steering is held.
- **Slipdrive.** Above 330 km/h a shallow slide of 3 to 16 degrees adds up to 75 % thrust. The fastest way through long bends
  is not the tidiest one.
- **Weight.** Load moves to the outer and the front wheels, crests take grip away, dips give more. The road has to be read.
- **Air.** Steering trims the attitude, the brake stops the rotation. A clean landing keeps the speed.
- **Brake beats throttle.** The throttle can stay on all the time (it does by itself on touch screens); braking cuts it.

## Surfaces

| Surface | Character | Turning radius at 200 km/h, full lock |
|---|---|---|
| Asphalt | the reference | 56 m |
| Wet asphalt | like asphalt up to about 200 km/h, then lets go quietly | 56 m, at 300 km/h 142 m instead of 101 m |
| Dirt | slides early and keeps its speed | 60 m |
| Snow | like dirt, forgives less speed | 107 m |
| Ice | hardly steers; walls and slopes do | 320 m |
| Polymer | bouncy and very grippy | 53 m |
| Magnetic steel | holds the car on walls and ceilings | 54 m |
| Grass | slow, for mistakes and short cuts | 98 m |
| Sand | very slow, not above about 170 km/h | |

## Numbers

0 to 100 km/h in 1.5 s, 200 in 4.0 s, 300 in 8.2 s, 400 in 16.2 s. From 300 km/h to a standstill in 100 m. Gravity is 24 m/s²,
so jumps are short and crisp.

## Always the same

The same input gives the same run, on every device: fixed steps, own trigonometry instead of the one of the platform, no
random numbers, no dependence on the frame rate. `lab check` proves it bit for bit. The picture is interpolated between steps.

All constants are in `Core/Physics/VehicleTuning.cs` and `Surfaces.cs`. After changing one, run `lab check`, `lab best` and
`lab medals`, because stored ghosts belong to one set of rules.
