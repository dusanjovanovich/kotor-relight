@echo off
rem Runs the loader inside a stand-in game with widescreen and the HUD pinned to the screen's edges.
rem Nothing outside this folder is touched.
cd /d "%~dp0"
if exist fake-asi-loaded.txt del fake-asi-loaded.txt
rem An old log from a run that was cut short would be read as "the last start died".
if exist relight\relight.log del relight\relight.log
copy /y relight\relight.cfg relight\relight.cfg.keep >nul
(echo enabled=1& echo k1dc=1& echo memfix=1& echo width=1920& echo height=1200& echo hud=1) > relight\relight.cfg
fakegame.exe patched wide hud
set CODE=%ERRORLEVEL%
echo.
echo fakegame exit code: %CODE%   (0 means every check passed)
echo.
echo --- relight\relight.log
type relight\relight.log
echo.
echo Expected in the log: gate reached, wide applied 1920x1200, hud hooks in, hud applied, applying hud t=..., hud pinned mipc28x6 800x600 to 1920x1200: moved=3 kept=1 stretched=1, hud held
copy /y relight\relight.cfg.keep relight\relight.cfg >nul
del relight\relight.cfg.keep
echo.
if not "%1"=="nopause" pause
exit /b %CODE%
