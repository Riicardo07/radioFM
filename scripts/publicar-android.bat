@echo off
REM Genera dist\android\RadioFreeDAM.apk: se instala en cualquier movil Android (fisico) o emulador.
REM La usan compilar-y-ejecutar.bat y la integracion continua de GitHub.
cd /d "%~dp0.."
dotnet publish src\RadioFreeDAM.App\RadioFreeDAM.App.csproj -c Release -f net10.0-android ^
  -p:AndroidPackageFormat=apk -o dist\android-build
if errorlevel 1 exit /b 1
if not exist dist\android mkdir dist\android
set "APK="
for %%f in (dist\android-build\*-Signed.apk) do set "APK=%%f"
if not defined APK exit /b 1
copy /y "%APK%" dist\android\RadioFreeDAM.apk >nul
exit /b 0
