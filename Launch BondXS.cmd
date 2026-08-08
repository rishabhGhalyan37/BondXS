@echo off
setlocal
cd /d "%~dp0"

start "BondXS Server" /min dotnet run --project BondXS.csproj --urls http://0.0.0.0:5077
timeout /t 4 /nobreak >nul
start "" http://localhost:5077
