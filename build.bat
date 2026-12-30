@echo off
chcp 65001 >nul
rem 蛋蛋分屏殼 Windows 建置腳本
rem 需要 .NET 10 SDK（https://dotnet.microsoft.com/download/dotnet/10.0）
set DOTNET_CLI_TELEMETRY_OPTOUT=1
set DOTNET_NOLOGO=1
cd /d %~dp0
dotnet --version || (echo 找不到 dotnet，請先安裝 .NET 10 SDK & pause & exit /b 1)
dotnet publish src\EggSplitShell.csproj -c Release -r win-x64 --self-contained true -o publish\win-x64
if errorlevel 1 (echo 建置失敗 & pause & exit /b 1)
copy /y README.md publish\win-x64\README-使用說明.md >nul
echo.
echo 建置完成：publish\win-x64\EggSplitShell.exe
pause
