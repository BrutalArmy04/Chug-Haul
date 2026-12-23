# Chug & Haul

A low-poly 3D train tycoon. Buy railway lines between cities and industries, put trains on them, and earn coins by hauling the right cargo to the cities that want it.

> **Early prototype.** Chug & Haul is a university team project in active development. What you can play today is a small test map: four cities, three industries, two city factories and five lines. Passengers, mail, train upgrades, saving and a full map are still to come.

## How to run

### Windows build (no Unity needed)

1. Download [`Build_Executabil/ChugHaul_Windows.zip`](Build_Executabil/ChugHaul_Windows.zip) from this repository.
2. Extract **all** of it into one folder. `Chug & Haul.exe` needs the other files and folders that sit next to it, so don't run it from inside the zip.
3. Run **`Chug & Haul.exe`**. The game opens full screen.

The build is for 64-bit Windows. It is not signed, so Windows SmartScreen may ask for confirmation the first time: choose **More info**, then **Run anyway**.

### From Unity

1. Install **Unity 6000.6.4f1** through Unity Hub. Other versions are not supported.
2. Install [Git LFS](https://git-lfs.com/), then clone the repository:
   ```
   git lfs install
   git clone https://github.com/BrutalArmy04/Chug-Haul.git
   ```
3. Add the cloned folder in Unity Hub and open it. The first import takes a few minutes.
4. In the Project window, open **`Assets/Scenes/Main`** and press **Play**.

## How to play

You start with **75 coins** on a map of Romania with four cities (Bucharest, Brasov, Sibiu and Cluj) and three industries: a Farm that makes Grain, a Forest that makes Logs and a Mine that makes Ore.

- **Buy a line.** Click a faded track. The prompt shows the line's stops, price, monthly maintenance and terrain. Climbs and river crossings make a line cost more to buy and to run.
- **Buy a train.** Once the line is yours, the same prompt sells you its train for 40 coins. Each line has one train.
- **Load wagons and send the train.** Click a waiting train to give it orders: pick a stop on its line and up to 4 wagons from what its current stop has in stock. The panel shows the train's mass and what each wagon would earn, then **Go** sends it.
- **Sell to cities.** Each city wants certain cargo. Click a city to see what it wants and how much room it has left: the more room, the better the price. Cities use up what they bought over time, so demand comes back. A wagon a city doesn't want, or has no room for, goes into that city's depot if there is space, and is lost otherwise.
- **Industries and factories.** Industries make one unit every 10 seconds into their depot, which holds 8; when it is full they stop until a train picks something up. Brasov has a factory that turns Grain into Food, and Cluj one that turns Logs into Lumber, using what the city has bought. Factory goods go into the city's depot, ready for another train.
- **Transfers.** Cargo left in a depot waits there for any train that stops by, so goods can change lines. For example, Ore from the Mine goes to Sibiu, then on to Bucharest, which wants it.
- **Momentum.** Trains speed up and brake according to their mass, so every wagon you add makes a train slower to start and to stop. Climbs slow trains down, heavy ones most.
- **Repeat and Auto.** A train remembers the last order it was given at each stop. When it waits at that stop again, **Repeat** sends it to the same place with the same wagons, as many of them as are in stock. Tick **Auto**, in the train's orders or in its line's prompt, and the train repeats its saved orders by itself whenever it waits at a stop it has an order for.
- **Move a train to another line.** An empty train waiting at a stop shared with another line you own can switch to it, if that line has no train yet: use **Move to line N** in its orders. Moving clears its saved orders and turns Auto off.
- **Maintenance and debt.** Every in-game month (60 seconds) you pay 5 coins per train plus each line's maintenance, even if that takes you below 0. A train may also be bought on credit, but while you are below 0 you can't buy anything. After 3 months in a row below 0 and losing money, the train that earned least is taken away and you get back half its price; the line stays yours.

## Controls

| Action | Input |
|---|---|
| Pan the camera | `W` `A` `S` `D` or arrow keys, or drag with the right or middle mouse button |
| Zoom | Mouse scroll wheel |
| Highlight a city, industry, line or train | Hover with the mouse |
| Buy a line or its train, toggle Auto | Left-click the line's track |
| See what a city or industry makes and wants | Left-click it |
| Give a waiting train orders | Left-click the train |
| Close the orders or the line prompt | `Esc` or its close button |
| Close any panel | Left-click empty ground |
| Quit | **Quit** at the top right, then **Quit** in the dialog (the game is paused while it is open; `Esc` or **Cancel** goes back) |

Your coin balance is shown at the top left, with a popup each time you spend or earn. After every delivery, the station shows what the trip earned and what happened to each wagon.

## Coming next

- Passengers and mail
- A larger map with more cities and industries
- New trains and upgrades bought with coins, unlocked as you progress
- Saving and loading, music and sound effects

## Built with

Unity 6 (6000.6.4f1) with the Universal Render Pipeline, written in C#.

## Credits

3D models by [Kenney](https://kenney.nl) (CC0) and [Quaternius](https://poly.pizza/u/Quaternius) (CC0). Map of Romania by Andrein on [Wikimedia Commons](https://commons.wikimedia.org/wiki/File:Blank_map_of_Romania.svg) (public domain).

Sound effects and music from [Freesound](https://freesound.org) and [OpenGameArt](https://opengameart.org). The following are used under Creative Commons Attribution licences:

- *Canadian and US train horn synthesized* by chungus43A (CC BY 4.0)
- *steam train horn 02* by eliasheuninck (CC BY 4.0)
- *TRNSteam_Portland Holiday Express Train Passby* by tim.kahn (CC BY 4.0)
- *Bossa Nova Remix* by migfus20, congusbongus and FrancisLeeMusic (CC BY 3.0 / 4.0)

The full list of assets, sources and licences is in [`Assets/Art/ArtSource/CREDITS.md`](Assets/Art/ArtSource/CREDITS.md).

## For reviewers

- **Core / View split.** `Assets/Scripts/Core` is plain C# with no Unity references (its assembly sets `noEngineReferences`): the map, economy, cargo, trains and their motion. `Assets/Scripts/View` holds the MonoBehaviours that show Core's state and pass the player's choices back to it. `GameBootstrap` wires both together in the `Main` scene, and `SimulationDriver` is the only thing that advances Core's time.
- **Numbers.** The map (nodes, lines, costs, altitudes) is in `Assets/Scripts/Core/TestMap.cs`. Every economy number (prices, capacities, timings, maintenance) is in `Assets/Scripts/Core/EconomyConfig.cs`.
- **Tests.** The EditMode tests are in `Assets/Tests/EditMode`. In Unity, open **Window > General > Test Runner**, choose **EditMode** and **Run All**. From the command line, with the project closed in Unity:
  ```
  "C:\Program Files\Unity\Hub\Editor\6000.6.4f1\Editor\Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults TestResults.xml
  ```
- **Developer keys.** In the Unity editor and in development builds only: `M` adds 500 coins and `X` switches between normal and 5x speed.
- **Windows build.** The build in `Build_Executabil/` is updated once per sprint, from `main`.
- **Sprint reports** are in `Rapoarte_Sprint/`.
- No accounts or credentials are needed.
