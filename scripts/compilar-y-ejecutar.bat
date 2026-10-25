@echo off
REM ============================================================
REM  RadioFreeDAM - compila la API y la app Windows y las arranca
REM  Los resultados quedan en la carpeta logs\
REM ============================================================
chcp 65001 >nul
cd /d "%~dp0.."
if not exist logs mkdir logs

echo [1/5] Comprobando SDK de .NET...
dotnet --list-sdks > logs\01-sdks.txt 2>&1
dotnet workload list > logs\02-workloads.txt 2>&1

echo [2/5] Compilando la API...
dotnet build src\RadioFreeDAM.Api\RadioFreeDAM.Api.csproj -c Debug > logs\03-api-build.log 2>&1
if errorlevel 1 (
  echo ERROR compilando la API. Mira logs\03-api-build.log
  echo API_BUILD_FAILED > logs\resultado.txt
  pause
  exit /b 1
)

echo [3/5] Arrancando la API en http://localhost:5080 ...
start "RadioFreeDAM API" /D "%cd%\src\RadioFreeDAM.Api" cmd /k "dotnet run --no-build --launch-profile RadioFreeDAM.Api"

echo [4/5] Compilando la app Windows (la primera vez tarda varios minutos)...
dotnet build src\RadioFreeDAM.App\RadioFreeDAM.App.csproj -c Debug -f net10.0-windows10.0.19041.0 > logs\04-app-build.log 2>&1
if errorlevel 1 (
  echo ERROR compilando la app. Mira logs\04-app-build.log
  echo APP_BUILD_FAILED > logs\resultado.txt
  pause
  exit /b 1
)

echo [5/5] Abriendo la app...
start "RadioFreeDAM App" /D "%cd%" cmd /c "dotnet run --no-build --project src\RadioFreeDAM.App\RadioFreeDAM.App.csproj -f net10.0-windows10.0.19041.0 > logs\05-app-run.log 2>&1"

echo OK > logs\resultado.txt
echo.
echo Todo en marcha. Puedes cerrar esta ventana.
timeout /t 8 >nul
