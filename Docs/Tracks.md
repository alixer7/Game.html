# Tracks

Six tracks, one idea each. Quality before quantity: every section has to ask the driver something, or it goes.

## Rules every track follows

1. **Speed is the currency.** A section is judged by the speed it hands to the next one. A good exit is always worth more
   than a good entry, and long flat-out parts come after the corners that decide them.
2. **Every section has a question.** Where to brake, how early to turn, how high on the banking, how long to hold a slide.
   The design notes in the code name it (`Assets/Overcrest/Core/Tracks/T*.cs`).
3. **Easy to finish, hard to finish fast.** The inside of a bend is ground that can be driven on, the outside is a rail.
   A mistake costs time, not the run. Edges are open only where the line itself is the test.
4. **More than one way.** Forks are built so that both ways are close in time; which one is quicker depends on how well each
   is driven.
5. **Jumps are calculated.** Take-off angle, speed window and landing curve are computed together. The landing falls away
   along the flight path, so the car comes down softly over the whole range of speeds the jump can be reached with.
6. **You can see it coming.** Chevrons, brake boards, kerb colours and gates announce what is ahead. Boosts are amber,
   strong boosts red, engine-off zones violet.
7. **A checkpoint every five to ten seconds**, and from each one the rest of the track can be driven from a rolling restart.

## The tracks

| # | Name | Place | Surfaces | What it teaches | Reference |
|---|---|---|---|---|---|
| 1 | First Light | Azure Coast | asphalt, dirt | racing line, late apex, when a short cut pays | 0:32.955 |
| 2 | Red Ribbon | Red Mesa | dirt, asphalt, water | sliding before the bend, linking slides, rollers | 0:39.728 |
| 3 | Neon Tide | Night Harbor | wet asphalt, magnetic steel, polymer | speed limits of grip, banked walls, a real fork | 0:36.835 |
| 4 | Whiteout | Glacier Pass | snow, ice, asphalt | patience, letting walls and slopes steer | 0:48.301 |
| 5 | Skyhook | Cloudline | asphalt, magnetic steel | flat out: the held slide that adds thrust, double loop, driving upside down | 0:42.656 |
| 6 | Crown | Dusk City | all of them | everything above, plus moving blocks, hammers, rotors and an engine-off zone | 0:52.060 |

The reference is the best run of the search program (see [Testing.md](Testing.md)). It is also the hidden fifth medal.

## Medals

*Crest* is about 2 % slower than the reference, *Gold* 6 % slower than Crest, *Silver* 19 %, *Bronze* 45 %. Each medal has a
ghost that drives exactly to its time, so there is always somebody just ahead to follow.

## Building a track

Tracks are written with a small vocabulary of road pieces: `Straight`, `Turn`, `Compound`, `Slope`, `Hill`, `Loop`, `Barrel`,
`Jump`, `Gap`, `Branch`, `Fork`, `Merge` and so on (`Core/Track/Road.cs`). Geometry, walls, kerbs, supports, signs, scenery and
collision come from the same description, so what you see is what you hit.

After a change: `lab report <track>` checks clearances and curvature, `lab crowd <track>` sends 36 imperfect drivers around it,
`lab best` looks for a new reference, `lab medals` records new ghosts.
