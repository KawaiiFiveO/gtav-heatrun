Radar Detector {version} Enhanced
=================================

Adds a realistic radar detector for cars in Grand Theft Auto V Enhanced.
Also adds radar cops and speed traps.

Requirements
------------

- GTA V Enhanced, build 1.0.1158.13 or later
- ScriptHookV, with ASI loader
- ScriptHookVDotNet Enhanced 1.1.0.6 or later
- OpenRPF, and an RPF editor for Enhanced such as OpenIV Fix or CodeWalker v30_dev48


Installation
------------

To install, copy the following into the scripts/ folder, next to GTA5_Enhanced.exe:

    scripts/RadarDetector.dll
    scripts/RadarDetector.ini
    scripts/RadarDetector/

When updating, keep your own copies of these if you've edited them:

    scripts/RadarDetector.ini
    scripts/RadarDetector/spots.txt

Then, in your RPF editor, add Textures/radardetector.ytd to:

mods/update/update.rpf/x64/textures/script_txds.rpf/


Usage
-----

    Key        Action
    F6         Mute the alerts sounding now
    Shift+F6   Hide or show the display
    Ctrl+F6    Turn the mod on or off

Settings and keys are in scripts/RadarDetector.ini.
Read FuzzBuster II manual.pdf for an explanation of the display and features.


Important Settings
------------------

The default operating mode is Arcade. Change this to Realistic if you do not want all police cars to
be detected when you are Wanted, instead of them appearing on the minimap. Police still appear on
the minimap in Realistic - you can disable this too.

By default, different types of cars you steal have different chances to spawn with a detector inside.
Your personal vehicle always has a detector. To equip all cars with a detector ("bring it with you
everywhere"), set AlwaysDetector to true.

By default, police spawn in Shifts throughout the day. Increase the number of active units if you
want more speed traps, or change the mode to Adversarial if you want police to spawn frequently
on the road that you are driving on.

By default, the Outrun feature is enabled, which allows you to earn "0.5 stars" when clocked for
speeding. You can lose this star by driving fast enough for a period of time, or upgrade it to a full
star by committing another crime. Disable it if you prefer the "1 star" awarded by the vanilla game,
which can always escalate to 2 stars.

Live speed readouts, which allow you to see your own speed as seen by the cop's radar unit, are
disabled by default. You can enable this, though it reduces difficulty, since you will always know
if you are being targeted by radar.


Uninstallation
--------------

To uninstall, delete the files listed above, and radardetector.ytd from script_txds.rpf.


License
-------

See LICENSE.txt.
