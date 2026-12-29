Rival Cars {version}
====================

Adds rival cars to GTA V Legacy and Enhanced: NPC drivers that race through traffic in supercars/sports cars
and challenge you to races. Integrates with Radar Detector, which allows police to clock and chase rivals too.


Requirements
------------

- GTA V Legacy, build 3725 or later, or GTA V Enhanced, build 1.0.1158.13 or later
- ScriptHookV, with ASI loader
- Legacy: ScriptHookVDotNet 3.7.0 nightly 206 or later; 3.6.0 won't work
- Enhanced: ScriptHookVDotNet Enhanced 1.1.0.6 or later
- Radar Detector (optional)


Installation
------------

To install, copy the following into the scripts/ folder, next to GTA5.exe or GTA5_Enhanced.exe:

    scripts/RivalCars.dll
    scripts/RivalCars.ini
    scripts/HeatRun.ini
    scripts/RivalCars/

When updating, keep your own copies of these if you've edited them:

    scripts/RivalCars.ini
    scripts/HeatRun.ini
    scripts/RivalCars/names.txt


Usage
-----

Rivals appear on highways. Some will challenge you to race; others will simply speed past.
Settings are in scripts/RivalCars.ini; rivals' names and driving styles are in scripts/RivalCars/names.txt.

To have a rival always drive the same car, add its model name after the profile: Keisuke = fast, sultanrs. For the usual
profile, leave it empty: Keisuke = , sultanrs.

Rival Profile: the mod learns your driving style as you race rivals. When it's done (50km of racing), your profile code
is added to scripts/RivalCars/player_code.txt. Add it to names.txt, or share it, for a rival that drives like you in-game.

It is recommended to use the Radar Detector mod with this mod, which adds radar cops who will chase rival drivers.
Some rivals have radar detectors and will brake for cops, and radar detector habits are learned by the Rival Profile.


Important Settings
------------------

By default, a rival will spawn once per minute of freeway driving, and the Advantage meter is shown. This assumes you are
using the mod to race. If you want to experience them more ambiently as you drive around, increase the spawn time to a few
minutes or more, and disable the Advantage meter. If you want to race non-stop, reduce the spawn time.

By default, rivals use cars that have similar specs to yours, and have a 50% chance to use add-on cars. You can make them
use completely random cars, and use only add-on cars or vanilla cars if you want.


Uninstallation
--------------

To uninstall, delete the files listed above. scripts/RivalCars/ also has your Rival Profile and best scores.


License
-------

See LICENSE.txt.
