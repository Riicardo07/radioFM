@echo off
REM Prepara la grabacion: abre Neon en Chrome y el proyecto en VS Code con los archivos del video.
cd /d "%~dp0.."
set "ROOT=%cd%"
if not exist logs mkdir logs
set "LOG=%ROOT%\logs\preparar.log"
echo inicio %date% %time% > "%LOG%"

set "CODE=%LOCALAPPDATA%\Programs\Microsoft VS Code\bin\code.cmd"
if not exist "%CODE%" set "CODE=%ProgramFiles%\Microsoft VS Code\bin\code.cmd"
if not exist "%CODE%" set "CODE=code"
echo CODE=%CODE% >> "%LOG%"

set "A=%ROOT%\src\RadioFreeDAM.App"
set "P=%ROOT%\src\RadioFreeDAM.Api"
call "%CODE%" -r "%ROOT%" "%A%\Services\FavoritesService.cs" >> "%LOG%" 2>&1
echo abierto proyecto: %errorlevel% >> "%LOG%"
ping -n 6 127.0.0.1 >nul
call "%CODE%" -r -g "%A%\Services\ApiClient.cs:130" >> "%LOG%" 2>&1
call "%CODE%" -r -g "%P%\Controllers\FavoritesController.cs:9" >> "%LOG%" 2>&1
call "%CODE%" -r -g "%P%\Services\FavoriteService.cs:41" >> "%LOG%" 2>&1
call "%CODE%" -r -g "%P%\Repositories\FavoriteRepository.cs:27" >> "%LOG%" 2>&1
call "%CODE%" -r -g "%P%\Data\AppDbContext.cs:25" >> "%LOG%" 2>&1
call "%CODE%" -r -g "%P%\Services\StationService.cs:90" >> "%LOG%" 2>&1
call "%CODE%" -r -g "%A%\Services\FavoritesService.cs:66" >> "%LOG%" 2>&1
echo fin %errorlevel% >> "%LOG%"
