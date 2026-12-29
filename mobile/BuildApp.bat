@echo off
chcp 65001 >nul
cd /d "%~dp0"
set LOG=build-log.txt
set "PATH=%PATH%;C:\src\flutter\bin"
echo Dang chuan bi, kiem tra va build APK. Lan dau co the mat nhieu phut...
echo ===SETUP> %LOG%
powershell -NoProfile -ExecutionPolicy Bypass -File setup.ps1 >> %LOG% 2>&1
if errorlevel 1 goto fail
echo ===ANALYZE>> %LOG%
call flutter analyze --no-pub >> %LOG% 2>&1
if errorlevel 1 goto fail
echo ===TEST>> %LOG%
call flutter test --no-pub >> %LOG% 2>&1
if errorlevel 1 goto fail
echo ===BUILD>> %LOG%
call flutter build apk --release --no-pub >> %LOG% 2>&1
if errorlevel 1 goto fail
echo ===OK>> %LOG%
echo XONG: build\app\outputs\flutter-apk\app-release.apk
pause
exit /b 0
:fail
echo ===FAIL>> %LOG%
echo LOI - xem build-log.txt
pause
exit /b 1
