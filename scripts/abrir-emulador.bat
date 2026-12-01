@echo off
REM ============================================================
REM  RadioFreeDAM - abre el emulador Android (Pixel_8), instala el APK y abre la app.
REM  Antes hay que haber generado el APK (compilar-y-ejecutar.bat o publicar-android.bat)
REM  y tener la API arrancada. El emulador llega a la API por http://10.0.2.2:5080
REM  (la app lo detecta sola).
REM  Uso: scripts\abrir-emulador.bat  [nombre_del_AVD]
REM ============================================================
chcp 65001 >nul
cd /d "%~dp0.."
if not exist logs mkdir logs

set "SDK=%LOCALAPPDATA%\Android\Sdk"
if not exist "%SDK%\emulator\emulator.exe" set "SDK=%ProgramFiles(x86)%\Android\android-sdk"
set "EMU=%SDK%\emulator\emulator.exe"
set "ADB=%SDK%\platform-tools\adb.exe"
if not exist "%EMU%" (
  echo No encuentro el emulador de Android. Instala Android Studio o el SDK de Android.
  pause
  exit /b 1
)

set "AVD=%~1"
if "%AVD%"=="" (
  for /f "usebackq delims=" %%a in (`"%EMU%" -list-avds`) do if not defined AVD set "AVD=%%a"
)
for /f "usebackq delims=" %%a in (`"%EMU%" -list-avds`) do if /i "%%a"=="Pixel_8" if "%~1"=="" set "AVD=Pixel_8"
if "%AVD%"=="" (
  echo No hay ningun dispositivo virtual creado. Crea uno en Android Studio ^(Device Manager^).
  pause
  exit /b 1
)

if not exist dist\android\RadioFreeDAM.apk (
  echo Generando el APK primero ^(la primera vez tarda varios minutos^)...
  call scripts\publicar-android.bat > logs\07-android-build.log 2>&1
  if errorlevel 1 (
    echo ERROR generando el APK. Mira logs\07-android-build.log
    pause
    exit /b 1
  )
)

"%ADB%" start-server >nul 2>&1
"%ADB%" devices | findstr /r /c:"emulator-.*device$" >nul
if errorlevel 1 (
  echo Abriendo el emulador %AVD% ...
  start "Emulador Android" "%EMU%" -avd %AVD% -no-snapshot-save -gpu auto
) else (
  echo El emulador ya estaba abierto.
)

echo Esperando a que Android termine de arrancar ^(1-2 minutos la primera vez^)...
"%ADB%" wait-for-device
set "BOOTED="
for /l %%i in (1,1,120) do if not defined BOOTED (
  for /f "delims=" %%b in ('"%ADB%" shell getprop sys.boot_completed 2^>nul') do if "%%b"=="1" set "BOOTED=1"
  if not defined BOOTED ping -n 3 127.0.0.1 >nul
)
if not defined BOOTED (
  echo El emulador no termino de arrancar. Vuelve a ejecutar este .bat cuando se vea la pantalla de inicio.
  pause
  exit /b 1
)

echo Instalando RadioFreeDAM en el emulador...
"%ADB%" install -r dist\android\RadioFreeDAM.apk > logs\10-emulador.log 2>&1
if errorlevel 1 (
  echo ERROR instalando. Mira logs\10-emulador.log
  pause
  exit /b 1
)

echo Abriendo la app...
"%ADB%" shell monkey -p com.riicardo07.radiofreedam -c android.intent.category.LAUNCHER 1 >> logs\10-emulador.log 2>&1
echo Listo. La app esta abierta en el emulador.
timeout /t 8 >nul
