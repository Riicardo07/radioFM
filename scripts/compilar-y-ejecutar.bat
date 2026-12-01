@echo off
REM ============================================================
REM  RadioFreeDAM - compila, prueba y arranca todo en modo Release
REM  (mucho mas fluido que Debug) y deja listos los instalables:
REM    dist\windows\RadioFreeDAM.App.exe   -> cualquier PC con Windows 10/11
REM    dist\android\RadioFreeDAM.apk       -> cualquier movil Android o emulador
REM  Si hay un movil o emulador conectado (adb), instala la app en el.
REM  Todo lo que pasa queda en la carpeta logs\
REM ============================================================
chcp 65001 >nul
cd /d "%~dp0.."
if not exist logs mkdir logs
if not exist dist mkdir dist

echo [1/9] Comprobando SDK de .NET...
dotnet --list-sdks > logs\01-sdks.txt 2>&1
dotnet workload list > logs\02-workloads.txt 2>&1

REM Si quedo abierta la API de una ejecucion anterior, se cierra (si no, no se puede recompilar).
REM Si la app sigue abierta, Windows no deja sobrescribir el .exe: se cierra antes.
taskkill /f /im RadioFreeDAM.App.exe >nul 2>&1
taskkill /f /t /fi "WINDOWTITLE eq RadioFreeDAM API*" >nul 2>&1
for /f "tokens=5" %%p in ('netstat -ano ^| findstr /r /c:":5080 .*LISTENING"') do taskkill /f /pid %%p >nul 2>&1
del /q src\RadioFreeDAM.Api\api-arranque.log >nul 2>&1

echo [2/9] Compilando la API...
dotnet build src\RadioFreeDAM.Api\RadioFreeDAM.Api.csproj -c Release > logs\03-api-build.log 2>&1
if errorlevel 1 (
  echo ERROR compilando la API. Mira logs\03-api-build.log
  echo API_BUILD_FAILED > logs\resultado.txt
  pause
  exit /b 1
)

echo [3/9] Ejecutando los tests automaticos...
dotnet test tests\RadioFreeDAM.Api.Tests\RadioFreeDAM.Api.Tests.csproj -c Release --logger "console;verbosity=normal" > logs\06-tests.log 2>&1
if errorlevel 1 (
  echo AVISO: algun test ha fallado. Mira logs\06-tests.log
) else (
  echo Tests OK.
)

echo [4/9] Permitiendo que los moviles de tu Wi-Fi encuentren la API (cortafuegos)...
REM Solo red privada (casa), nunca redes publicas. Necesita permisos de administrador:
REM si falla, ejecuta este .bat con "Ejecutar como administrador" una vez.
netsh advfirewall firewall delete rule name="RadioFreeDAM API" >nul 2>&1
netsh advfirewall firewall add rule name="RadioFreeDAM API" dir=in action=allow protocol=TCP localport=5080 profile=private > logs\08-firewall.log 2>&1
netsh advfirewall firewall delete rule name="RadioFreeDAM descubrimiento" >nul 2>&1
netsh advfirewall firewall add rule name="RadioFreeDAM descubrimiento" dir=in action=allow protocol=UDP localport=5081 profile=private >> logs\08-firewall.log 2>&1
if errorlevel 1 (
  echo AVISO: sin permisos de administrador. El PC y el emulador funcionan igual;
  echo        para un movil real ejecuta este .bat como administrador una vez.
)

echo [5/9] Arrancando la API en http://localhost:5080 ...
start "RadioFreeDAM API" /D "%cd%\src\RadioFreeDAM.Api" cmd /k "dotnet run -c Release --no-build --launch-profile RadioFreeDAM.Api"
REM Espera a que la API responda (como mucho 40 s) y deja el resultado en logs\05-api.txt
set "API_OK="
for /l %%i in (1,1,40) do if not defined API_OK (
  curl.exe -s --noproxy "*" -m 2 http://127.0.0.1:5080/api/health > logs\05-api.txt 2>nul && set "API_OK=1" || ping -n 2 127.0.0.1 >nul
)
if not defined API_OK echo LA API NO RESPONDE (mira la ventana "RadioFreeDAM API") > logs\05-api.txt
type logs\05-api.txt
if exist src\RadioFreeDAM.Api\api-arranque.log type src\RadioFreeDAM.Api\api-arranque.log

echo [6/9] Generando la app de Windows (.exe autonomo; la primera vez tarda varios minutos)...
call scripts\publicar-windows.bat > logs\04-app-build.log 2>&1
if errorlevel 1 (
  echo ERROR compilando la app de Windows. Mira logs\04-app-build.log
  echo APP_BUILD_FAILED > logs\resultado.txt
  pause
  exit /b 1
)

echo [7/9] Abriendo la app...
start "" "%cd%\dist\windows\RadioFreeDAM.App.exe"
echo OK > logs\resultado.txt

echo [8/9] Generando el APK para moviles Android y emuladores (puede tardar; puedes usar la app mientras)...
call scripts\publicar-android.bat > logs\07-android-build.log 2>&1
if errorlevel 1 (
  echo AVISO: la compilacion Android ha fallado. Mira logs\07-android-build.log
  echo ANDROID_FAILED > logs\android.txt
  goto fin
)
echo OK > logs\android.txt
echo APK listo: dist\android\RadioFreeDAM.apk

echo [9/9] Instalando en el movil o emulador conectado (si hay alguno)...
set "ADB=adb"
where adb >nul 2>&1 || set "ADB=%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe"
if not exist "%ADB%" if not "%ADB%"=="adb" set "ADB=%ProgramFiles(x86)%\Android\android-sdk\platform-tools\adb.exe"
"%ADB%" devices > logs\09-adb.log 2>&1
findstr /r /c:"device$" logs\09-adb.log >nul
if errorlevel 1 (
  echo No hay ningun movil ni emulador conectado. Para instalarla, copia dist\android\RadioFreeDAM.apk al movil.
) else (
  "%ADB%" install -r dist\android\RadioFreeDAM.apk >> logs\09-adb.log 2>&1
  if errorlevel 1 (echo AVISO: no se pudo instalar. Mira logs\09-adb.log) else (echo App instalada en el movil/emulador.)
)

:fin
echo.
echo Todo listo. Instalables en la carpeta dist\. Puedes cerrar esta ventana.
timeout /t 15 >nul
