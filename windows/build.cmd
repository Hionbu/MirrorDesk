@echo off
setlocal
pushd "%~dp0" || exit /b 1
where dotnet >nul 2>&1 || (echo .NET 10 SDK required. & goto fail)
set "OUT=bin\package\win-x64"
if /i "%~1"=="offline" goto offline
dotnet restore MirrorDesk.csproj -r win-x64 || goto fail
goto publish
:offline
if not exist "packages\*.nupkg" (echo Missing local feed in windows\packages. & goto fail)
dotnet restore MirrorDesk.csproj -r win-x64 --source "%CD%\packages" -p:NuGetAudit=false || goto fail
:publish
dotnet publish MirrorDesk.csproj -c Release -r win-x64 --self-contained true --no-restore -o "%OUT%" || goto fail
if not exist "%OUT%\MirrorDesk.exe" goto fail
echo Built: "%CD%\%OUT%\MirrorDesk.exe"
dir /b "%OUT%"
popd
exit /b 0
:fail
echo Build failed. See README.md for prerequisites.
popd
exit /b 1
