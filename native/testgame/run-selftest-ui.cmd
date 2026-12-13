@echo off
rem Runs the loader inside a stand-in game with widescreen and the interface scaler on.
rem Nothing outside this folder is touched.
cd /d "%~dp0"
if exist fake-asi-loaded.txt del fake-asi-loaded.txt
rem An old log from a run that was cut short would be read as "the last start died".
if exist relight\relight.log del relight\relight.log
copy /y relight\relight.cfg relight\relight.cfg.keep >nul
(echo enabled=1& echo k1dc=1& echo memfix=1& echo width=1920& echo height=1200& echo ui=2& echo uifonts=1& echo uirows=1) > relight\relight.cfg
fakegame.exe patched wide ui
set CODE=%ERRORLEVEL%
echo.
echo fakegame exit code: %CODE%   (0 means every check passed)
echo.
echo --- relight\relight.log
type relight\relight.log
echo.
echo Expected in the log: gate reached, wide applied 1920x1200, applying ui, ui applied s=2, uifonts applied, uirows applied 16/16, then panel and font lines
copy /y relight\relight.cfg.keep relight\relight.cfg >nul
del relight\relight.cfg.keep
echo.
if not "%1"=="nopause" pause
exit /b %CODE%
