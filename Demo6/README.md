# Ghost Hunter

A mixed reality game for Meta Quest that runs in the browser. Rifts tear open on your real walls, floor and furniture, and ghosts come through them. Listen for where they are and shoot them before they reach you. One touch ends the game.

Rifts open and close as you play, and the game gets harder over time. Your high score is saved on the headset.

| Enemy | Looks like | Hits to kill | Speed | Points | Appears after |
|---|---|---|---|---|---|
| Ghost | Round, with two eyes | 2 | Medium | 100 | The start |
| Wisp | A weaving teardrop with one eye | 1 | Fast | 150 | 25 s |
| Phantom | Large, with a toothed mouth and jagged hem | 5 | Slow | 300 | 50 s |

## Purpose

The primary thing I wanted to showcase with this demo was how directional audio can be used to aim a user's attention even within a mixed reality space. Mixed reality creates the unique opportunity to not only modify the user's reality with visuals, but also with sound. Combining these ideas into a game seemed interesting to me, so made it a core part of the game loop for this demo.

## Playing

1. Finish room setup on your headset, including your walls and furniture.
2. Open the game's page in the Quest Browser and select **Play**.
3. Allow access to spatial data if the browser asks.

The game must be served over HTTPS, which GitHub Pages provides. It has no build step, since the files in this folder are served as they are. Without a headset, the page only shows a message asking you to open it on a Quest.

## Controls

| Input | Action |
|---|---|
| Aim the controller | Moves the laser |
| Trigger | Shoots, or selects a menu button |
| Grip | Brings the menu back in front of you, on the start and game over screens |
| Meta button | Opens the system menu, which is how to quit mid-game |

Hand tracking also works: aim with your hand and pinch to shoot.

## How it works

The game is built with [three.js](https://threejs.org/) and the WebXR Device API. Each frame, the headset provides its position, and the game updates the world and draws it.

### The mixed reality parts

- **Passthrough:** The game starts an `immersive-ar` session and draws on a transparent background, so the headset's camera view shows through everything that isn't drawn.
- **Understanding the room:** The `plane-detection` feature provides the surfaces from room setup, with an outline and a label such as `wall` or `table` for each. Rifts are placed randomly on them.
- **Staying in place:** Each rift gets a spatial anchor from the `anchors` feature. The headset keeps anchors lined up with the room as its tracking improves, and ghosts are positioned relative to their rift's anchor.
- **Occlusion:** Each room surface is also drawn invisibly, writing only to the depth buffer. The camera view stays visible, but anything virtual behind that surface is hidden. A stencil mask keeps a rift's tunnel visible only through its own opening.
- **Real-time depth (Quest 3 only):** The `depth-sensing` feature reports how far away everything in view is, updated live. This depth is written to the depth buffer, so hands, people and furniture can hide ghosts too.
- **Fitting in:** Ghosts cast soft shadows onto the floor or furniture below them, rifts glow onto their surfaces, and sizes are in real meters.
- **Directional audio:** Each ghost has its own sound, placed in 3D with the Web Audio API and updated as your head moves.

### Quest 2 and Quest 3

The same code runs on both. The game requests each feature as optional, so it uses whatever the headset grants.

| | Quest 2 | Quest 3 and 3S |
|---|---|---|
| Passthrough | Grayscale | Color |
| Rifts, anchors, room surfaces | Yes | Yes |
| Room surfaces hide ghosts | Yes | Yes |
| Hands and people hide ghosts | No | Yes |

### The code

| File | What it does |
|---|---|
| `js/main.js` | Starts the session, runs the frame loop, and decides when rifts and ghosts appear |
| `js/room.js` | Reads the room's surfaces, hides things behind them, and finds spots for rifts |
| `js/rift.js` | Draws a rift and anchors it to the room |
| `js/ghost.js` | The ghost types: their shapes, movement and health |
| `js/depth.js` | Quest 3 real-time depth occlusion |
| `js/input.js` | Controllers, hands and lasers |
| `js/audio.js` | Directional ghost sounds and sound effects |
| `js/ui.js` | The menu and on-screen text inside the headset |
| `js/config.js` | Game balance, such as difficulty and ghost stats |
| `js/three.js` | Sets the three.js version used by every file |

### Link

https://scarletparadoxg.github.io/

### Video

https://www.youtube.com/watch?v=RQ_8mfn7ObQ
