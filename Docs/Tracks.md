# Tracks

Fourteen tracks in two series. *Crest Arena* is one huge stadium at midday, at the golden hour, under floodlights and in
winter; eight of the tracks are built in it. *World Tour* visits six places in the open. Every track has one idea of its own.
The rules behind them and where they come from: [TrackStudy.md](TrackStudy.md). The design notes of every section stand in the
code (`Assets/Overcrest/Core/Tracks/A*.cs` and `T*.cs`).

## What every section has to answer

1. **What does it ask?** Where to brake, how early to turn, how high on the wall, how long to hold a slide, which side of a hole.
   A piece of road without a question is either cut or gets one.
2. **What does it hand on?** Speed is the currency. A good exit is worth more than a good entry, so the fast parts come after
   the corners that decide them.
3. **What does a mistake cost?** Time, not the run. The inside of a bend can be driven on, the outside has a slope, a wall or
   glass. Edges are open only where the line itself is the test, and every track has at least one such place.
4. **Can it be seen coming?** Chevrons, brake boards, posts, one strong colour per track. Boosters are amber, strong ones red,
   gates that cut the engine violet, gates that bring it back white.
5. **Is it the same every time?** Nothing on any track moves. Equal input gives an equal run, to the last bit.

## The tracks in numbers

Measured by `lab grade`. *Best* is the fastest line the search program has found. *Careful* is how much longer a clean run
takes that brakes early and never slides on purpose. *Unsteady* is the median loss of forty runs on the best line with a
trembling hand, *Finish* the share of them that get home without a fall.

The last three columns come from `lab crowd`: 48 simulated people with slow reactions, wrong guesses and unsteady hands, a third
of them beginners. They show the median time and how often a run had to go back to a checkpoint, on average. Every single one of
them reached the finish on every track. For Neon Tide the best time is the one on the high road (the low road takes 39.57 s), all
other numbers are those of the low road.

<!-- numbers: written by a script from the results of lab grade and lab crowd -->
| # | Crest Arena | Level | Length | Height | Crossings | Best | Careful | Unsteady | Finish | Beginners | Average | Good |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Kickoff | 1 | 2190 m | 58 m | 4 | 27.23 s | +33 % | +9 % | 80 % | 36 s, 0 | 33 s, 0 | 31 s, 0.1 |
| 2 | Clay Court | 2 | 2357 m | 58 m | 4 | 34.77 s | +20 % | +9 % | 95 % | 45 s, 0 | 41 s, 0 | 38 s, 0.1 |
| 3 | Patchwork | 2 | 2162 m | 41 m | 4 | 29.38 s | +22 % | +10 % | 98 % | 40 s, 0.1 | 36 s, 0.3 | 33 s, 0.1 |
| 4 | Wallflower | 3 | 2337 m | 51 m | 4 | 26.03 s | +32 % | +10 % | 68 % | 39 s, 0.6 | 33 s, 0.1 | 32 s, 0 |
| 5 | Cold Shoulder | 3 | 2088 m | 75 m | 4 | 29.65 s | +18 % | +7 % | 100 % | 37 s, 0 | 34 s, 0 | 32 s, 0 |
| 6 | Undertow | 3 | 2269 m | 55 m | 4 | 30.15 s | +24 % | +15 % | 90 % | 43 s, 0.1 | 37 s, 0 | 34 s, 0 |
| 7 | Needlework | 4 | 3297 m | 80 m | 8 | 41.35 s | +24 % | +10 % | 93 % | 61 s, 0.1 | 53 s, 0.1 | 48 s, 0 |
| 8 | Zenith | 5 | 4547 m | 105 m | 15 | 53.62 s | +16 % | +12 % | 63 % | 81 s, 0.8 | 67 s, 0.4 | 62 s, 0.7 |

| # | World Tour | Level | Length | Height | Crossings | Best | Careful | Unsteady | Finish | Beginners | Average | Good |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | First Light | 1 | 2299 m | 99 m | 0 | 29.76 s | +25 % | +11 % | 93 % | 42 s, 0.2 | 37 s, 0.1 | 33 s, 0 |
| 2 | Red Ribbon | 2 | 2691 m | 131 m | 1 | 41.20 s | +17 % | +8 % | 98 % | 52 s, 0.1 | 48 s, 0.1 | 45 s, 0 |
| 3 | Neon Tide | 3 | 2963 m | 35 m | 4 | 38.10 s | +19 % | +14 % | 100 % | 51 s, 0 | 48 s, 0.1 | 44 s, 0.1 |
| 4 | Whiteout | 4 | 3602 m | 306 m | 0 | 51.84 s | +11 % | +15 % | 100 % | 68 s, 0 | 63 s, 0.2 | 57 s, 0.2 |
| 5 | Skyhook | 4 | 5454 m | 185 m | 3 | 44.55 s | +10 % | +23 % | 58 % | 62 s, 0.3 | 56 s, 0.1 | 52 s, 0.4 |
| 6 | Crown | 5 | 3682 m | 92 m | 14 | 52.78 s | +21 % | +10 % | 78 % | 81 s, 0.4 | 71 s, 0.6 | 62 s, 0.5 |

## Crest Arena

### 1 Kickoff: lean on the slopes
Midday, blue. The painted slopes beside the road are part of the road. Whoever leans on them keeps the speed that others brake
away; every bend has one, and each asks a little more than the one before.
- *Drop and bend.* Down from the start tower. The first bend is flat out for those who use the slope outside.
- *Clay.* Asphalt to brake on, clay to turn on. Then a washboard: straight across the waves, or round them on a smooth strip
  beside the slope.
- *The long wall*, as high as a house. At this speed it holds the car all the way round.
- *Platform with a hole.* Left is shorter, right has the better way out.
- *The exam* (signature): the fastest bend of the track. Clay lies on the short way, only the slope can hold a fast car. What is
  left of the speed decides how long the last leap is.

### 2 Clay Court: read the ground
Golden hour, orange. Clay gives a third less grip than asphalt, and here it is never level.
- *Canyon.* Three bends between slopes. The slope on one side sets the car up for the one on the other.
- *Moguls* (signature). Over the tops costs speed; between them there is a dead straight line that is free.
- *Strips.* A lawn with two bands of asphalt at the insides of an S: aim from the end of the first at the start of the second.
- *Leap, pit, rollers.* A pit without a slope, with pillars on the line of a held slide; rollers that cost least at 200 km/h,
  and a smooth ledge beside them, three metres wide.

### 3 Patchwork: mind the gaps
Midday, violet. Decks with pieces missing. The straight way is never there, and the short side is always the narrow one.
- *Tilted lawns* with the floor missing on the lower side: aim uphill, and early, because grass forgives nothing late.
- *Polymer hairpin.* It grips but does not slide: brake for this one, or run wide onto the slope.
- *Hole slalom* (signature). Holes that overlap by five metres.
- *Lawn in the braking zone*, and at the end two bridges over the missing floor: one where a good exit leads and five metres
  wide, the other twice that.

### 4 Wallflower: the floor is optional
Floodlight, pink. First the walls help, then they are the wider half of the road, and in the great bend they are all that is left.
- *Half a floor*, then a trough with holes: left wall or right wall, and the next hole wants the other one.
- *A clay bend that keeps tightening*, without any wall.
- *Magnet road*, upside down beneath the start.
- *The floor ends, the wall does not* (signature). Then: choose a wall. The right one is nearer, the left one is where the next
  bend begins.

### 5 Cold Shoulder: let the walls steer
Winter, cyan. On ice the walls do the steering, and the tyres stay cold for two seconds afterwards.
- *Ice at the inside of the first bend:* round it, or across it without touching the wheel.
- *Snow.* Slow to turn, slow to stop. The bank outside carries whoever dares to use it.
- *The bob run* (signature), once around the start tower. Enter high and the wall does the rest.
- *Off the ice:* the next bend begins earlier than it looks. Then short on snow or long on asphalt.

### 6 Undertow: straight through or not at all
Midday, coral. A fast car that goes straight skims across water, a slow one sinks in. Wet tyres belong to the next bend; dirt
dries them three times as fast.
- *A pool across the way into the first bend,* the dry strip outside.
- *Steps and islands.* Three steps down, and behind each one the dry island lies somewhere else.
- *Engine off* (signature). What the water takes here does not come back, and whoever gets too slow sinks in deeper.
- *Round the pipe:* the floor is under water, the wall is dry.
- *Ponds* where the apex and the exit should be, then dirt between two pools.

### 7 Needlework: one line through everything
Floodlight, emerald. Precision at rising speed. Twice the obstacles hide a dead straight line.
- *Thread.* Gates where one bend is best left for the next.
- *Twill.* The road twists like cloth, with a pillar in the middle of every third fold.
- *Hem.* Three channels behind a crest, announced by the posts between them: rough and short, narrow and clean, wide and soft.
- *Buttonhole.* A clay hairpin whose apex is a gate. *Cross stitch:* jump and land between blocks.
- *Needle field* (signature). Seven rows, each moved sideways a little. One line goes through all of them at two degrees.
- *Seam.* Teeth from edge to edge, but for a smooth strip hardly wider than the car.

### 8 Zenith: up is a direction too
Golden hour, gold. The finale. Three loops, each asking for more: the first only wants to be driven straight, the second has
lost half of its roof, and in the great one (signature) the car has to change sides at the highest point, upside down.
In between everything the other tracks have taught comes back: a clay hairpin that decides about an ice bridge without borders,
stairs through a grass bend, a velodrome with pillars, a magnet ceiling, a flooded wall ride and the hardest braking of all.
Speed that is lost anywhere is missing in the next loop.

## World Tour

### 1 First Light: turn where the car is heavy
Azure Coast. In a dip the car is pressed down and bites, on a crest it is light and runs wide, in the air it does not turn at
all. Swell (signature), old vineyard terraces, a great wall round the cove, a shelf over the sea that closes, a jump down to the
beach, surf and boats, and a promenade that is reached with wet tyres.

### 2 Red Ribbon: slide first, steer later
Red Mesa. Rally through a canyon: two switchbacks that link into one long slide, whoops to brake for or to jump, a leap over the
canyon, asphalt outside against clay inside, an arched bridge, a great wall, and then the dry river (signature): its bed is deep
sand, only the walls are fast, and the art is to swing from one to the other.

### 3 Neon Tide: high road or low road
Night Harbor at spring tide. Wet asphalt, a crane wall of magnetic steel, then the split (signature): the low road is flooded, the
high road runs over the container stacks and has three gaps. Behind it pontoons that carry the car from crest to crest at the
right speed, a loop, a roll, a spiral, a gantry with missing plates, and a leap onto a ship.

### 4 Whiteout: let the wall do the steering
Glacier Pass. Snow slides like dirt but forgives less speed, ice hardly steers at all. Three linked slides along a cornice, a mogul
field, a crevasse, a frozen lake where one steers on the snow and waits on the ice, a gallery with frozen insides, the bob run
(signature) and a ski jump.

### 5 Skyhook: never lift
Cloudline. The bends are a little too tight for tyres that grip; a shallow slide held all the way round pays for itself with
thrust (signature). Humps along a gentle S, a road that stands on its edge with pegs in it, a gorge behind a bend, hanging
gardens, and a ribbon thirteen metres wide without a border. Nothing stops the car, everything costs speed that takes a kilometre
to come back.

### 6 Crown: silence is speed
Dusk City, the final exam. Three roofs with three surfaces, a building site, a glass front driven on the wall, a fountain to go
round or straight through, a climb round the tower whose road has teeth. At its top the engine dies (signature): down to the
finish there is only the height and the speed that the car brought along. A bridge early on shows what that means.

## Medals

The reference is the best run of the search program; it is the hidden fifth medal, *Apex*, shown to whoever has the *Crest*.
The Crest time leaves some room below it, 8.1 % on the easiest tracks and 4.5 % on the hardest. (In Trackmania the author times
lie 8 to 18 % above the records.) *Gold* is 6 % slower than Crest, *Silver* 19 %, *Bronze* 45 %. Each medal has a ghost that
drives exactly to its time, so there is always somebody just ahead to follow.

## Making a track

Tracks are written with a vocabulary of road pieces (`Core/Track/Road.cs`, `Road.Slopes.cs`, `Obstacles.cs`): `Straight`, `Turn`,
`Compound`, `Slope`, `Hill`, `Bank`, `Loop`, `Rise`, `Barrel`, `Jump`, `Gap`; cross-sections with `Edges`, `Fold`, `Lanes`, `Dish`; ahead of the
cursor `Rollers`, `Moguls`, `Hump`, `Twist`, `Ridge`, `Teeth`, `Hole`, `Patch`, `Pool`; and `Pillar`, `Fin`, `Wedge`, `Narrow`, `Cube`. The arena
tracks share a kit of edges (`A0_Kit.cs`): a low slope, a berm and a wall. Geometry, supports, signs, scenery and collision come
from the same description, so what you see is what you hit.

1. Write it, then `lab report <track>` until headroom, clearance and curvature are clean.
2. `lab grade <track> 14` searches a line, drives it carefully and with an unsteady hand, and checks the rules.
   `lab grade <track> falls <metres>` shows what happened to those who fell there.
3. Look at it: `lab shot <track> -1 out.png 960x432 s:<metres> …`.
4. In the end `lab best 240 4 <track>` for the reference, then `lab medals <track>` for new ghosts.
