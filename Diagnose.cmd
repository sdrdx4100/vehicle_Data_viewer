@echo off
setlocal
set "LOG=%TEMP%\VehicleViewer-%RANDOM%-%RANDOM%.log"
echo Diagnostic log: "%LOG%"
ver > "%LOG%"
if errorlevel 1 goto failed
echo Architecture: %PROCESSOR_ARCHITECTURE% %PROCESSOR_ARCHITEW6432% >> "%LOG%"
set "COREHOST_TRACE=1"
set "DOTNET_HOST_TRACE=1"
set "COREHOST_TRACE_VERBOSITY=2"
set "DOTNET_HOST_TRACE_VERBOSITY=2"
set "VEHICLEVIEWER_DIAGNOSTICS=1"
"%~dp0VehicleViewer.exe" >> "%LOG%" 2>&1
set "RESULT=%ERRORLEVEL%"
echo ExitCode=%RESULT% >> "%LOG%"
type "%LOG%"
pause
exit /b %RESULT%
:failed
echo Could not write diagnostic log.
pause
exit /b 1
