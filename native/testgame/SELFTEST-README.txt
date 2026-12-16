Relight loader self-test
========================

This folder tests Relight's loader on a Windows PC WITHOUT the game. Nothing is installed, and
nothing outside this folder is read or written. Delete the folder when you are done.

Why it exists: the loader is written and checked on a Mac, where it cannot run. The kit runs it on a
Windows PC without the game. Do this before letting a new loader near the real game.

How to run it
-------------
Double-click run-all.cmd. It runs six tests and prints one line for each:

  1  crash guards and graphics fix ..... PASS
  2  widescreen and the start gate ..... PASS
  3  HUD pinned to the screen's edges .. PASS
  4  save fix .......................... PASS
  5  Intel driver workaround ........... PASS
  6  interface scaler, experimental .... PASS

Six times PASS: the loader does on your PC what it was designed to do, as far as a stand-in
game can show. Go on to the real game (docs/testing.md in the Relight source, or the user guide).

Anything else: stop here. Keep result-1-basic.txt, result-2-widescreen.txt,
result-3-hud.txt, result-4-savefix.txt, result-5-gl.txt and result-6-ui.txt from this folder; they say which
step went wrong.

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
  relight\*.asi         a stand-in for the graphics fix: it leaves a file called fake-asi-loaded.txt and,
                        in test 5, hands shader programs to fakegl.dll the way the real fix does
  fakegl.dll            a stand-in for the OpenGL driver that reads programs like Intel's driver:
                        to the first zero byte, ignoring the length it is given
  relight\relight.cfg   the loader's settings
  swkotor.ini           a stand-in for the game's settings file (the size the tests ask for)
  run-selftest*.cmd     the six tests one at a time, with their full output on screen

What a pass looks like inside the result files
----------------------------------------------
Each ends with "fakegame: PASS" and "fakegame exit code: 0", followed by the loader's log.

Test 1, the log:
  relight-loader 10 strikes=0 ui=on
  applying t=...
  k1dc loaded
  k1dc nul guard in
  gate reached
  memfix applied 4/4 waited=... ms
  gate released held=... ms
  done

Test 2 adds:
  wide applied 1920x1200

Test 3 adds (the HUD pinned to the screen's edges, docs/adr/0018):
  hud hooks in
  hud applied
  and after "done", when the stand-in loads its pretend HUD:
  applying hud t=...   (the moment the HUD is first changed)
  layout 0x... mipc28x6
  hud control 700,10 -> 1820,10
  hud control 700,500 -> 1820,1100
  hud control 418,521 -> 978,1121      (the middle of the bottom row moves by half)
  hud stretch 3,129 -> 3,129 1914x933  (what reaches across is stretched)
  hud pinned mipc28x6 800x600 to 1920x1200: moved=3 kept=1 stretched=1
  hud held             (five seconds later: the stand-in is still running)
  ("ui off" is in every log but test 6's: the interface scaler is off unless asked for.)

Test 4 adds:
  savefix applied mode=on
  savefix freed=3 saves=1 hits=5 refused=2 disarmed=0

Test 6 (the interface scaler at x2, experimental, docs/adr/0019) runs at 2560x1440 and adds:
  applying ui
  ui applied s=2
  uirows applied 16/16, uiwrap applied, uifonts applied
  panel 0x... inventory 0,0,640,480 controls=3 scaled
  font fnt_d16x16b scaled
  hud pinned mipc28x6 1600x1200 to 2560x1440: moved=3 kept=1 stretched=1

Test 5 adds (the workaround for Intel's driver, docs/adr/0017):
  k1dc nul guard handed=2 calls=30 terminated=30 passed=0 nomem=0 missing=0 declined=0
  and on screen: "every program was read exactly (the workaround)"

"gate missed", "not applied" or a missing line is a finding.
