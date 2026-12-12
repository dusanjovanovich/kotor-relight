Relight loader self-test
========================

This folder tests Relight's loader on a Windows PC WITHOUT the game. It is optional.

What is in it (all built from Relight's own source, native/ in the repository):

  fakegame.exe          a stand-in for the game: it has the four places the crash guards patch
  binkw32.dll           Relight's loader, built to accept the stand-in fix below instead of the real one
  relight_bink.dll      a stand-in for the game's own video library
  relight\*.asi         a stand-in for the graphics fix: it only leaves a file called fake-asi-loaded.txt
  relight\relight.cfg   the loader's settings

How to run it: double-click run-selftest.cmd.

What a pass looks like:

  fakegame: bink says "forwarded to the original"
  fakegame: expecting the crash guards
    ok    (ten lines)
  fakegame: PASS
  fakegame exit code: 0
  --- relight\relight.log
  relight-loader 1
  k1dc loaded
  memfix applied 4/4 waited=... ms
  done
  The stand-in graphics fix was loaded.

Second test, for widescreen: double-click run-selftest-wide.cmd. It switches widescreen on for
the stand-in game and checks the loader's start gate. A pass also ends with "fakegame: PASS" and
exit code 0, and the log shows:

  gate reached
  applying
  memfix applied 4/4 waited=... ms
  wide applied 1920x1200
  gate released held=... ms

If the log says "gate missed" or "wide not applied", that is a finding: please send the log back.

Nothing is installed and nothing outside this folder is read or written. Delete the folder when done.
Windows SmartScreen or your antivirus may ask about fakegame.exe because it is unsigned and new.
If your antivirus removes binkw32.dll from this folder, please tell us which product: that is
exactly what this test is meant to find out before the real game is involved.
