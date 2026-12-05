@echo off
cd /d "%~dp0.."
where py >nul 2>nul
if %errorlevel% equ 0 (
  py -3 Setup\setup.py --install-tools %*
) else (
  python Setup\setup.py --install-tools %*
)
if errorlevel 1 exit /b 1
