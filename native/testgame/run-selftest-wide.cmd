@echo off
rem Runs the loader inside a stand-in game with widescreen switched on:
rem tests the start gate and the size check. Nothing outside this folder is touched.
cd /d "%~dp0"
if exist fake-asi-loaded.txt del fake-asi-loaded.txt
copy /y relight\relight.cfg relight\relight.cfg.keep >nul
(echo enabled=1& echo k1dc=1& echo memfix=1& echo width=1920& echo height=1200) > relight\relight.cfg
fakegame.exe patched wide
echo.
echo fakegame exit code: %ERRORLEVEL%   (0 means every check passed)
echo.
echo --- relight\relight.log
type relight\relight.log
echo.
echo Expected in the log: gate reached, memfix applied 4/4, wide applied 1920x1200, gate released
copy /y relight\relight.cfg.keep relight\relight.cfg >nul
del relight\relight.cfg.keep
echo.
pause
