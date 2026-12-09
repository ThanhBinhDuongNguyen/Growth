@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0frontend"
set "VITE_GROWTH_DATA_MODE=api"
if not exist node_modules call npm ci
if errorlevel 1 exit /b 1
call npm run dev -- --port 3215
if errorlevel 1 pause
