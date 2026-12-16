@echo off
rem Runs the loader inside a stand-in game at 2560x1440 with the interface scaler at x2 and the HUD
rem pinned (loader 11, docs/adr/0019). Nothing outside this folder is touched.
cd /d "%~dp0"
if exist fake-asi-loaded.txt del fake-asi-loaded.txt
rem An old log from a run that was cut short would be read as "the last start died".
if exist relight\relight.log del relight\relight.log
copy /y relight\relight.cfg relight\relight.cfg.keep >nul
copy /y swkotor.ini swkotor.ini.keep >nul
(echo enabled=1& echo k1dc=1& echo memfix=1& echo width=2560& echo height=1440& echo hud=1& echo ui=2& echo uifonts=1& echo uirows=1) > relight\relight.cfg
(echo [Graphics Options]& echo Width=2560& echo Height=1440) > swkotor.ini
fakegame.exe patched wide qhd hud ui
set CODE=%ERRORLEVEL%
echo.
echo fakegame exit code: %CODE%   (0 means every check passed)
echo.
echo --- relight\relight.log
type relight\relight.log
echo.
echo Expected in the log: wide applied 2560x1440, applying ui, ui applied s=2, uifonts applied, panel ... inventory 0,0,640,480 controls=3 scaled, hud pinned mipc28x6 1600x1200 to 2560x1440: moved=3 kept=1 stretched=1
copy /y relight\relight.cfg.keep relight\relight.cfg >nul
del relight\relight.cfg.keep
copy /y swkotor.ini.keep swkotor.ini >nul
del swkotor.ini.keep
echo.
if not "%1"=="nopause" pause
exit /b %CODE%
