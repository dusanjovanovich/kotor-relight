@echo off
rem Runs the loader inside a stand-in game with the save fix switched on (it frees the buffer
rem the game forgets when it saves). Nothing outside this folder is touched.
cd /d "%~dp0"
if exist fake-asi-loaded.txt del fake-asi-loaded.txt
rem An old log from a run that was cut short would be read as "the last start died".
if exist relight\relight.log del relight\relight.log
copy /y relight\relight.cfg relight\relight.cfg.keep >nul
(echo enabled=1& echo k1dc=1& echo memfix=1& echo savefix=1) > relight\relight.cfg
fakegame.exe patched savefix
set CODE=%ERRORLEVEL%
echo.
echo fakegame exit code: %CODE%   (0 means every check passed)
echo.
echo --- relight\relight.log
type relight\relight.log
echo.
echo Expected in the log: savefix applied mode=on, then savefix freed=3 saves=1 hits=5 refused=2 disarmed=0
copy /y relight\relight.cfg.keep relight\relight.cfg >nul
del relight\relight.cfg.keep
echo.
if not "%1"=="nopause" pause
exit /b %CODE%
