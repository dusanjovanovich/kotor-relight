@echo off
rem Runs the loader inside a stand-in game. Nothing outside this folder is touched.
cd /d "%~dp0"
if exist fake-asi-loaded.txt del fake-asi-loaded.txt
fakegame.exe patched
echo.
echo fakegame exit code: %ERRORLEVEL%   (0 means every check passed)
echo.
echo --- relight\relight.log
type relight\relight.log
echo.
if exist fake-asi-loaded.txt (echo The stand-in graphics fix was loaded.) else (echo The stand-in graphics fix was NOT loaded.)
echo.
pause
