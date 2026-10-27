@echo off
setlocal
pushd "%~dp0"
dotnet run --project build/Build.fsproj -- %*
set rc=%errorlevel%
popd
exit /b %rc%
