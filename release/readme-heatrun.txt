HeatRun {version}
================================

An experimental fork of Rival Cars/Radar Detector that adds a new game mode, HeatRun,
that can be started by pressing F8.


Installation
------------

HeatRun replaces the standard Radar Detector and Rival Cars script files. Follow the instructions
in their readme.txt files to install them.

Additionally, in your RPF editor, add heatrun.ytd and heatmap.ytd to:

mods/update/update.rpf/x64/textures/script_txds.rpf/

These files are required for the custom HUD to function.

Optional: Download and place voices.zip (don't extract it) in the scripts/RivalCars/ directory for
alternate police voiceovers. If not present, standard GTA V police voices will be used. Also install
voices-addon.zip in the folder if you are using add-on cars and want make/model-specific callouts.

Optional: Compatible with DriftPhysicsV for nitro, speedometer, manual transmission, ReShade, etc.


Gameplay
--------

Get in any car of your choice, and start a Run by pressing F8. You will automatically receive the
Radar Detector if the car does not already have one.

During a Run, rack up points by winning races and wrecking cops! At the Gas Stations on the map,
cash in your points to add them to your total score. Gas Stations also repair your car. As the
Heat level increases, the police get stronger, but you also earn more points.

Finish a Run in the car you started it in: only that car is repaired and can cash in your points.
If you get out, it's marked on the screen, map, and compass.

Rivals spawn continuously on the freeways, while cops drive much faster and more aggressively.
They also take increased damage, so slam them into the walls, and keep driving nonstop!

Drifts, jumps, and near misses with traffic also earn points.

Sometimes, a single rival comes for a Duel, a 1v1 race with no finish line: get 200 m ahead to win.
Whoever is ahead chooses the road at forks: drive on its side of the road to pick it.

Some races are Free Races: they work the same at forks, and end when distance runs out.

At night, turn your headlights off for a Blind Attack: police take 5 seconds to notice you.
Speed past one before that to earn points. Brake lights reveal you to police behind you.

In a race, follow a rival closely to fill their Pressure gauge. Once it's full, they're rattled:
they may spin out in a curve or while dodging traffic, fall back, or be knocked loose with a bump.

The GPS at the top right lists your next turns, by shortest time: to the goal in a race, to your
waypoint if you set one, to a Gas Station when your car is damaged or your stake is high, or to the
nearest race. Shift+F8 to switch destinations, or turn it off. Configure under [Gps] in HeatRun.ini.

Ctrl+F8 to switch between the three game modes:

YOLO (default) - Getting Busted or Wasted ends your run. You have 5 repairs max.
Endless - Getting Busted or Wasted respawns you at the nearest gas station.
Dogfight - Duel Rivals continuously until you lose. Each win repairs 10%; there are no points or gas stations.


Warning
-------

As HeatRun is an experimental mod, it will likely contain bugs, and active support is not provided.
Police AI is only modified during a Run, so the vanilla Wanted system should continue to function
normally outside of this game mode, but this is not guaranteed.
