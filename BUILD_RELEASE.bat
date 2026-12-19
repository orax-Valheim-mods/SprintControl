@echo off

REM Use the solution in this folder.
for %%I in (*.sln) do set "solution=%%~nxI"

REM Build the solution.
echo on
dotnet build "%solution%" -c Release -v diag
if %errorlevel% neq 0 exit /b %errorlevel%
