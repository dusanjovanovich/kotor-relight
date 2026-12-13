Relight loader self-test
========================

This folder tests Relight's loader on a Windows PC WITHOUT the game. Nothing is installed, and
nothing outside this folder is read or written. Delete the folder when you are done.

Why it exists: the loader was written and checked on a Mac, where it cannot run. This is its
first run on Windows. Do this before letting it near the real game.

How to run it
-------------
Double-click run-all.cmd. It runs four tests and prints one line for each:

  1  crash guards and graphics fix ..... PASS
  2  widescreen and the start gate ..... PASS
  3  interface scaler .................. PASS
  4  save fix .......................... PASS

Four times PASS: the loader does on your PC what it was designed to do, as far as a stand-in
game can show. Go on to the real game (docs/testing.md in the Relight source, or the user guide).

Anything else: stop here. Keep result-1-basic.txt, result-2-widescreen.txt,
result-3-interface.txt and result-4-savefix.txt from this folder; they say which step went wrong.

Windows may ask first
---------------------
The programs here are new and unsigned, so Windows SmartScreen may show "Windows protected your
PC". Choose "More info", then "Run anyway". If your antivirus removes binkw32.dll or fakegame.exe
from this folder, note which product did it: that is one of the things this test is for.
On a PC with Smart App Control switched on, the test may be blocked outright; that is a finding too.

What is in the folder (all built from Relight's own source, native/ in the repository)
---------------------------------------------------------------------------------------
  fakegame.exe          a stand-in for the game: it has the places the loader patches, at the
                        same addresses, and checks afterwards that each was patched correctly
  binkw32.dll           Relight's loader, built to accept the stand-in fix below instead of the real one
  relight_bink.dll      a stand-in for the game's own video library
  relight\*.asi         a stand-in for the graphics fix: it only leaves a file called fake-asi-loaded.txt
  relight\relight.cfg   the loader's settings
  swkotor.ini           a stand-in for the game's settings file (the size the tests ask for)
  run-selftest*.cmd     the four tests one at a time, with their full output on screen

What a pass looks like inside the result files
----------------------------------------------
Each ends with "fakegame: PASS" and "fakegame exit code: 0", followed by the loader's log.

Test 1, the log:
  relight-loader 5 strikes=0 ui=on
  applying
  k1dc loaded
  memfix applied 4/4 waited=... ms
  done

Test 2 adds:
  gate reached
  wide applied 1920x1200
  gate released held=... ms

Test 3 adds:
  applying ui
  ui applied s=2
  uiwrap applied
  uifonts applied
  uirows applied 16/16
  ...then lines starting "layout", "panel" and "font"

Test 4 adds:
  savefix applied mode=on
  savefix freed=3 saves=1 hits=5 refused=2 disarmed=0

"gate missed", "not applied" or a missing line is a finding.
