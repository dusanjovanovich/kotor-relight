@echo off
rem Runs the loader inside a stand-in game, with the workaround for Intel's driver (M5g). Nothing outside this folder is touched.
cd /d "%~dp0"
if exist fake-asi-loaded.txt del fake-asi-loaded.txt
rem An old log from a run that was cut short would be read as "the last start died".
if exist relight\relight.log del relight\relight.log
fakegame.exe patched gl
set CODE=%ERRORLEVEL%
echo.
echo fakegame exit code: %CODE%   (0 means every check passed)
echo.
echo --- relight\relight.log
type relight\relight.log
echo.
if exist fake-asi-loaded.txt (echo The stand-in graphics fix was loaded.) else (echo The stand-in graphics fix was NOT loaded.)
echo.
if not "%1"=="nopause" pause
exit /b %CODE%
