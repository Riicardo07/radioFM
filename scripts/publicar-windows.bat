@echo off
REM Genera dist\windows\RadioFreeDAM.App.exe: funciona en cualquier PC con Windows 10/11 sin instalar .NET.
REM La usan compilar-y-ejecutar.bat y la integracion continua de GitHub (asi se prueba exactamente lo mismo).
REM RuntimeIdentifierOverride (y no -r) para que la restauracion no intente preparar Android para Windows.
cd /d "%~dp0.."
dotnet publish src\RadioFreeDAM.App\RadioFreeDAM.App.csproj -c Release -f net10.0-windows10.0.19041.0 ^
  -p:RuntimeIdentifierOverride=win-x64 -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true ^
  -p:SelfContained=true -o dist\windows
if errorlevel 1 exit /b 1
if not exist dist\windows\RadioFreeDAM.App.exe exit /b 1
exit /b 0
