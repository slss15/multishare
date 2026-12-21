@echo off
setlocal
cd /d "%~dp0"
echo ============================================
echo   发布（单文件 exe，目标机不用装 .NET）
echo ============================================
tasklist /FI "IMAGENAME eq MultiShare.Avalonia.exe" 2>nul | find /I "MultiShare.Avalonia.exe" >nul
if not errorlevel 1 (
  echo 检测到 MultiShare.Avalonia.exe 正在运行，请先关掉程序再运行本脚本。
  goto end
)
tasklist /FI "IMAGENAME eq MultiShare.exe" 2>nul | find /I "MultiShare.exe" >nul
if not errorlevel 1 (
  echo 检测到 MultiShare.exe 正在运行，请先关掉程序再运行本脚本。
  goto end
)

if exist "_publish_tmp" rd /s /q "_publish_tmp"
dotnet publish "src\MultiShare.Avalonia\MultiShare.Avalonia.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "_publish_tmp"
if errorlevel 1 (
  echo.
  echo Avalonia 版发布失败。
  goto end
)
if not exist "发布" mkdir "发布"
copy /Y "_publish_tmp\MultiShare.Avalonia.exe" "发布\MultiShare.Avalonia.exe" >nul
if errorlevel 1 (
  echo 复制失败，MultiShare.Avalonia.exe 可能正在运行。
  goto end
)
rd /s /q "_publish_tmp"
echo.
echo 发布完成：发布\MultiShare.Avalonia.exe（发布\data 与 发布\logs 保持不变）

echo.
echo 需要 WinForms 版的话，再跑一次下面的命令：
echo   dotnet publish "src\MultiShare.Win\MultiShare.Win.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o 发布
:end
pause