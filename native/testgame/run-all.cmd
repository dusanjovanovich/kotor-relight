@echo off
rem Runs the five loader self-tests one after another and says PASS or FAIL for each.
rem Nothing outside this folder is touched. The full output of each test is kept in a text file.
cd /d "%~dp0"
echo Relight loader self-test (this takes about twenty seconds)
echo.
call run-selftest.cmd nopause > result-1-basic.txt 2>&1
if errorlevel 1 (echo   1  crash guards and graphics fix ..... FAIL) else (echo   1  crash guards and graphics fix ..... PASS)
call run-selftest-wide.cmd nopause > result-2-widescreen.txt 2>&1
if errorlevel 1 (echo   2  widescreen and the start gate ..... FAIL) else (echo   2  widescreen and the start gate ..... PASS)
call run-selftest-ui.cmd nopause > result-3-interface.txt 2>&1
if errorlevel 1 (echo   3  HUD pinned to the screen's edges .. FAIL) else (echo   3  HUD pinned to the screen's edges .. PASS)
call run-selftest-save.cmd nopause > result-4-savefix.txt 2>&1
if errorlevel 1 (echo   4  save fix .......................... FAIL) else (echo   4  save fix .......................... PASS)
call run-selftest-gl.cmd nopause > result-5-gl.txt 2>&1
if errorlevel 1 (echo   5  Intel driver workaround ........... FAIL) else (echo   5  Intel driver workaround ........... PASS)
echo.
echo Details: result-1-basic.txt, result-2-widescreen.txt, result-3-interface.txt, result-4-savefix.txt, result-5-gl.txt (in this folder).
echo If anything says FAIL, or this window showed an error from Windows, keep those five files:
echo they say exactly which step went wrong.
echo.
pause
