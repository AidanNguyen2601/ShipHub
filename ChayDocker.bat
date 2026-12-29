@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
set LOG=run.log
echo ShipHub %date% %time% > %LOG%
docker info >nul 2>&1
if errorlevel 1 (
  echo Docker Desktop chua chay. Mo Docker Desktop roi chay lai tep nay.
  echo ===FAIL docker >> %LOG%
  goto end
)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\env.ps1 >> %LOG% 2>&1
if errorlevel 1 (
  echo Khong tao duoc .env, xem %LOG%
  echo ===FAIL env >> %LOG%
  goto end
)
for /f "usebackq eol=# tokens=1,2 delims==" %%a in (".env") do set %%a=%%b

rem Sao luu CSDL truoc khi cap nhat, giu trong thu muc backups.
docker ps -q -f name=^^shiphub-postgres$ > "%TEMP%\shiphub.id"
set PGID=
set /p PGID=<"%TEMP%\shiphub.id"
if defined PGID (
  if not exist backups mkdir backups
  for /f %%t in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"') do set STAMP=%%t
  docker exec shiphub-postgres pg_dump -U shiphub -Fc shiphub > "backups\shiphub-!STAMP!.dump"
  if errorlevel 1 (
    echo Sao luu khong thanh cong, dung lai de giu an toan du lieu.
    echo ===FAIL backup >> %LOG%
    goto end
  )
  echo Da sao luu backups\shiphub-!STAMP!.dump
)

echo Dang build va khoi dong. Lan dau mat vai phut...
docker compose up -d --build >> %LOG% 2>&1
if errorlevel 1 (
  echo Loi khi build, xem %LOG%
  echo ===FAIL build >> %LOG%
  goto end
)
echo Dang tao CSDL va du lieu mau...
set /a N=0
:wait
curl -s -f -o nul http://localhost:%WEB_PORT%/health && goto ok
set /a N+=1
if %N% geq 120 (
  echo Chua khoi dong duoc, xem %LOG%
  docker logs --tail 60 shiphub-web >> %LOG% 2>&1
  echo ===FAIL start >> %LOG%
  goto end
)
timeout /t 5 /nobreak >nul
goto wait
:ok
echo ===OK http://localhost:%WEB_PORT% >> %LOG%
echo.
echo Website khach:  http://localhost:%WEB_PORT%
echo Trang quan ly:  http://localhost:%WEB_PORT%/admin
echo Mat khau nam trong tep .env (ADMIN_PASSWORD, DEMO_PASSWORD)
:end
echo.
pause
