@echo off
setlocal
pushd "%~dp0" || exit /b 1
where dotnet >nul 2>&1 || (echo .NET 10 SDK required. & goto fail)
set "CACHE=%CD%\obj\feed-cache"
if not exist packages mkdir packages
dotnet restore MirrorDesk.csproj -r win-x64 --force --packages "%CACHE%" --source https://api.nuget.org/v3/index.json || goto fail
for /r "%CACHE%" %%F in (*.nupkg) do (
  copy /y "%%F" "packages\" >nul || goto fail
)
if not exist "packages\Microsoft.Web.WebView2.1.0.4129.50.nupkg" goto fail
echo Offline feed is ready in windows\packages. Use matching SDK versions.
popd
exit /b 0
:fail
echo Failed to prepare offline packages.
popd
exit /b 1
