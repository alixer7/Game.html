# Tracks

Twenty-four tracks in three series.

- **Open Grounds** (ten tracks): large stadiums, each designed as one place with its own architecture. The ground is the track: hills, bowls,
  roofs, squares, lakes. These are the tracks built after the study of the Summer 2026 campaign.
- **Crest Arena** (eight tracks): one huge stadium at midday, at the golden hour, under floodlights and in winter, with a park in it that is
  shaped for every track.
- **World Tour** (six tracks): a coast, a canyon, a port, a mountain, summits above the clouds, a city.

Every track has one idea of its own. The rules behind them: [Summer2026.md](Summer2026.md) (S1 to S14) and, older, [TrackStudy.md](TrackStudy.md). What
building them taught: [Update2.md](Update2.md). The notes on every section stand in the code (`Assets/Overcrest/Core/Tracks/G*.cs`, `A*.cs`, `T*.cs`).

## What every section has to answer

1. **What does it ask?** Where to brake, how early to turn, how high on the bank, how long to hold a slide, which side of a rock.
   A piece of way without a question is either cut or gets one.
2. **What does it hand on?** Speed is the currency. A good exit is worth more than a good entry, so the fast parts come after
   the corners that decide them.
3. **What does a mistake cost?** Time, not the run. Beside the way lies ground that can be driven on, only slower. Walls stand where they are a tool,
   fences hardly anywhere. Edges are open where the line itself is the test.
4. **Can it be seen coming?** The land and the buildings show the way: the slope of a bank, a gate, a row of lanterns, a landmark. One strong colour per
   track. Boosters are amber, strong ones red, gates that cut the engine violet, gates that bring it back white.
5. **Is it the same every time?** Nothing on any track moves. Equal input gives an equal run, to the last bit.

## The tracks in numbers

*Height* is the difference between the lowest and the highest point, *On land* the share of the way that lies on ground or on a bank of earth, *Open
width* how much drivable ground lies across the way, the median of the whole track (`lab measure rules`). *Best* is the fastest line the
search program has found, with its average speed. *Careful* is how much longer a clean run takes that brakes early and never slides on purpose. *Finish*
is the share of forty runs on the best line that get home without a fall when the hands tremble (`lab grade`).

The last three columns come from `lab crowd`: 48 simulated people with slow reactions, wrong guesses and unsteady hands, a third
of them beginners. They show the median time and how often a run had to go back to a checkpoint, on average. Every single one of them reached the
finish on every track.

<!-- numbers: written by a script from the results of lab grade, lab measure and lab crowd -->
| # | Open Grounds | Level | Length | Height | On land | Open width | Best | Average | Careful | Finish | Beginners | Average | Good |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Meadow Line | 1 | 2.0 km | 23 m | 100 % | 260 m | 25.63 s | 271 km/h | +16 % | 75 % | 34 s, 0 | 31 s, 0 | 29 s, 0 |
| 2 | Quarry Court | 1 | 1.9 km | 20 m | 99 % | 140 m | 26.67 s | 224 km/h | +8 % | 78 % | 35 s, 0 | 32 s, 0 | 30 s, 0.1 |
| 3 | Water Garden | 2 | 2.0 km | 22 m | 99 % | 204 m | 29.43 s | 232 km/h | +21 % | 53 % | 43 s, 0 | 39 s, 0 | 35 s, 0.1 |
| 4 | Promenade | 3 | 2.0 km | 25 m | 99 % | 128 m | 28.72 s | 238 km/h | +11 % | 93 % | 38 s, 0.2 | 35 s, 0 | 32 s, 0.3 |
| 5 | White Hollow | 3 | 2.0 km | 48 m | 90 % | 256 m | 31.63 s | 209 km/h | +9 % | 65 % | 38 s, 0.1 | 36 s, 0.1 | 38 s, 0.7 |
| 6 | Cascade | 4 | 2.6 km | 64 m | 85 % | 188 m | 33.49 s | 253 km/h | +12 % | 100 % | 46 s, 0 | 42 s, 0 | 37 s, 0 |
| 7 | Long Shadow | 4 | 3.7 km | 63 m | 100 % | 228 m | 35.88 s | 347 km/h | +10 % | 90 % | 48 s, 0 | 44 s, 0.1 | 40 s, 0 |
| 8 | Stepping Stones | 4 | 2.6 km | 49 m | 92 % | 164 m | 37.53 s | 232 km/h | +8 % | 23 % | 43 s, 0.1 | 40 s, 0.1 | 39 s, 0.2 |
| 9 | Grand Tour | 5 | 4.0 km | 75 m | 99 % | 172 m | 52.43 s | 256 km/h | +9 % | 53 % | 66 s, 0.1 | 60 s, 0.1 | 56 s, 0.3 |
| 10 | Crest Royal | 5 | 3.9 km | 68 m | 81 % | 148 m | 55.07 s | 238 km/h | +18 % | 53 % | 69 s, 0.1 | 65 s, 0 | 62 s, 0.1 |

| # | Crest Arena | Level | Length | Height | On land | Open width | Best | Average | Careful | Finish | Beginners | Average | Good |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Kickoff | 1 | 2.4 km | 49 m | 64 % | 132 m | 29.42 s | 309 km/h | +24 % | 98 % | 44 s, 0 | 42 s, 0 | 33 s, 0 |
| 2 | Clay Court | 2 | 2.5 km | 35 m | 93 % | 204 m | 34.38 s | 262 km/h | +14 % | 73 % | 47 s, 0 | 44 s, 0 | 38 s, 0.2 |
| 3 | Patchwork | 2 | 2.3 km | 48 m | 95 % | 260 m | 31.46 s | 254 km/h | +12 % | 45 % | 44 s, 0.1 | 39 s, 0 | 34 s, 0.4 |
| 4 | Wallflower | 3 | 2.3 km | 21 m | 89 % | 136 m | 29.28 s | 286 km/h | +24 % | 70 % | 41 s, 0.4 | 39 s, 0.6 | 35 s, 0.5 |
| 5 | Cold Shoulder | 3 | 2.4 km | 87 m | 95 % | 188 m | 31.11 s | 271 km/h | +15 % | 48 % | 42 s, 0.1 | 38 s, 0 | 33 s, 0.1 |
| 6 | Undertow | 3 | 2.3 km | 61 m | 100 % | 204 m | 30.12 s | 268 km/h | +19 % | 83 % | 48 s, 0.1 | 50 s, 0 | 32 s, 0 |
| 7 | Needlework | 4 | 3.7 km | 50 m | 100 % | 204 m | 47.18 s | 269 km/h | +12 % | 80 % | 70 s, 0.2 | 62 s, 0.1 | 54 s, 0.1 |
| 8 | Zenith | 5 | 4.5 km | 115 m | 70 % | 188 m | 51.70 s | 311 km/h | +40 % | 25 % | 83 s, 0.4 | 76 s, 0.3 | 58 s, 0.8 |

| # | World Tour | Level | Length | Height | On land | Open width | Best | Average | Careful | Finish | Beginners | Average | Good |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | First Light | 1 | 2.7 km | 105 m | 100 % | 212 m | 33.24 s | 278 km/h | +17 % | 88 % | 52 s, 0 | 46 s, 0 | 39 s, 0.1 |
| 2 | Red Ribbon | 2 | 3.5 km | 159 m | 98 % | 144 m | 41.38 s | 312 km/h | +19 % | 63 % | 59 s, 0.1 | 55 s, 0.1 | 46 s, 0.3 |
| 3 | Neon Tide | 3 | 3.5 km | 41 m | 76 % | 144 m | 42.29 s | 288 km/h | +13 % | 45 % | 58 s, 0 | 55 s, 0 | 51 s, 0.7 |
| 4 | Whiteout | 4 | 4.4 km | 362 m | 93 % | 120 m | 49.72 s | 307 km/h | +14 % | 30 % | 69 s, 0.6 | 64 s, 0.5 | 60 s, 0.5 |
| 5 | Skyhook | 4 | 4.6 km | 56 m | 94 % | 96 m | 44.64 s | 359 km/h | +20 % | 70 % | 70 s, 0.5 | 62 s, 0.1 | 54 s, 0.1 |
| 6 | Crown | 5 | 4.8 km | 69 m | 91 % | 144 m | 61.77 s | 269 km/h | +15 % | 75 % | 103 s, 0.3 | 84 s, 0.1 | 75 s, 0.4 |
<!-- end of numbers -->

## Open Grounds

### 1 Meadow Line: one long line over tilted meadows
A meadow of hills in the stadium. There are no rails, the grass is road, too: the best line of every bend leaves the paving and lets the rising
ground turn the car. Two waves roll down the meadow, a long shoulder ends in two steps where the car takes off.

### 2 Quarry Court: down through the levels of an old quarry
Three levels of marble. The road drops off the upper cut onto the middle one, sweeps round the dirt at the foot of the rock and drops again into the
court. What the falls give in speed, a banked bowl at the bottom keeps, and one ramp brings it back up to the finish.

### 3 Water Garden: channels, basins and wet tyres by the sea
A formal garden ordered by water. A channel whose walls can be driven, a half-open pipe round the great basin, a leap over a canal into the hedges,
steps of water down to the quay. The middle is wet, the walls are dry, and wet tyres decide how the next bend goes.

### 4 Promenade: over the roofs of an evening park
Pavilions whose roofs are the road: over the waves of the first, round the banked plastic of the second, between the planters of the third, across the
lawn on the fourth. Down onto the square, between the columns of the hall, along the glass wall and up the spiral of the museum for the last long
flight. Whoever falls off a roof lands on the square and drives on.

### 5 White Hollow: down the ski jump and out on the ice
A winter sports ground. The slide on the frozen lake has to begin in the air. Then a ploughed road with cold tyres, the ice slope below the stands, a
hollow in the snow whose rim holds a car that slides wide, and a long leap over one's own way down to the lodge.

### 6 Cascade: fall with the water, finish behind it
From a terrace 56 metres up a leap onto a steep meadow, through a green bowl and over a stone stair onto a roof that is itself a bowl, with an opening
through which the water falls. Round it, down the great fall, about the lake and back below the roof: the same bowl once more, the other way round, and
out through a curtain of water.

### 7 Long Shadow: round the great sundial, into the last light
Two craters 22 metres deep, on the saddle between them the needle of a sundial. Everything is fast and wide: once round the western crater, between the
legs of the needle in flight, round the eastern one where shallow water makes the short way slippery, and along the shadow to the foot of the needle.

### 8 Stepping Stones: from stone to stone across the lake
Black stones in a green lake, each tilted towards the next one: whoever leaves an edge must already look where the following bend begins. Through an old
crater, over a causeway of which two places have sunk, round the organ of basalt and with one long leap from the cliff to the last stone.

### 9 Grand Tour: from the lake to the ice and back in one minute
A whole country that is a single mountain. Through the great hall, up the red gorge, through the town on the shoulder, straight up the cliff on
magnets, round the peak in snow and ice and down a run to the edge: from there the roof of the hall falls away exactly like the flight.

### 10 Crest Royal: four times to the crown, the last time onto it
The final, at night, in the gardens of a single building with a crown of eight ribs. It is visited four times: along the wall of its court, over its
roof, on magnets round its outside, and at last through its gates and over a loop onto the plate that the ribs carry. That plate is what one
sees from the start.

## Crest Arena

### 1 Kickoff: lean on the slopes
The slopes beside the road are part of the road. Whoever leans on them keeps the speed that others brake away; every bend has one, and each asks a
little more than the one before. A clay bend, a washboard with a smooth strip beside it, the long wall as high as a house, a platform with a hole, and
the exam: clay on the short way, only the slope holds a fast car.

### 2 Clay Court: read the ground
A field of clay from stand to stand. Clay grips a third less than asphalt and is never level. Banks of earth turn the car, moguls want an exact line
between their tops, rollers an exact speed, two bands of asphalt through the grass want both. Beside them lie lawns, and the inside of the pit is a hill
that leans the wrong way: going round a problem costs as much as solving it. Whoever runs wide is still on clay.

### 3 Patchwork: mind the basins
Paved terraces with basins in them, laid across a quilt of lawn, clay and plastic. The straight way is never there: every basin asks which side to
pass, the short side is always the narrow one, and a terrace that tilts pulls the car towards the water. Beside the terraces the ground goes on.

### 4 Wallflower: the floor is optional
A flood channel winds through a park, with water where its floor should be. First its walls help, then they are the wider half of the road, and in the
great bend they are all that is left of it. In between a ribbon of magnet road turns over above the lake.

### 5 Cold Shoulder: let the walls steer
A bob run dug into the snow between two hills. On its ice each bend is won by entering it at the right height. Whoever comes off the ice carries it on
the tyres into the next bend.

### 6 Undertow: straight through or not at all
Water runs down through the park from lake to lake, and its arms reach across the road. A fast car that goes straight skims across, a slow one sinks
in; either way the tyres stay wet for two seconds. Dirt dries them three times as fast. In one place the engine is off: every swerve costs speed.

### 7 Needlework: one line through everything
Precision at rising speed in a landscape of hedges and giant sewing things. Gates say where a line has to pass, rows of pins lead through a rolling
meadow, fins make the driver choose before a crest. In the needle field one line goes through all seven rows. The finish lies in the eye of the needle.

### 8 Zenith: up is a direction too
Three loops, each asking for more: the first only wants to be driven straight, the second has lost half of its roof, and in the great one the car has to
change sides at the highest point, upside down. In between everything the other tracks have taught comes back.

## World Tour

### 1 First Light: turn where the car is heavy
The coast, from the headland down to the surf. In a dip the car is pressed down and bites, on a crest it is light and runs wide, in the air it does not
turn at all. Terraces of an old vineyard, a wall round the bay, the village square, a shelf over the sea that closes, and a spit of sand with water,
boats and one dry line.

### 2 Red Ribbon: slide first, steer later
Rally through a canyon. From a table mountain down two switchbacks, a leap over the canyon and back through it: at the bottom lies a dry river whose bed
is deep sand. Only its banks are fast, and the art is to swing from one to the other.

### 3 Neon Tide: high road or low road
A port at spring tide. It starts under the roof of the terminal and ends on that roof. In between the magnetic wall round the great crane, then the
split: over the boxes with their gaps, or through the drained dock below. The tide left a pool on the inside of the dock's bend: straight through it is short
and wet, round it on the wall is dry and leads onto a booster. Barges, a loop and a car park to climb.

### 4 Whiteout: let the wall do the steering
Down a mountain. Snow gives half the grip of a road, ice almost none. Three linked slides along the cornice, open slopes with islands of rock and fir, a
crevasse, a frozen lake where one steers on the snow and waits on the ice, a bob run through the wood and a ski jump.

### 5 Skyhook: never lift
Flat out above the clouds, round the tops of a ring of mountains. The bends are long enough for a shallow slide that is held all the way round and pays
for itself with thrust. A dam with open sluices, a shoulder that leans outwards, high pastures with a short cut through the gaps in the walls, a ridge
thirteen metres wide.

### 6 Crown: silence is speed
The city. Three roofs, a building pit, a glass front forty metres high driven on its face, a station, the fountain, the avenue. On the highest roof the
engine dies: over three roofs and through a dry canal down to the finish there is only the height and the speed that the car brought along. The
banks of the canal turn the car for nothing, its flat floor and the water in it do not.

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
