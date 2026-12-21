@echo off
setlocal
cd /d "%~dp0"
echo ============================================
echo   打包独立版（单文件 exe，目标机不用装 .NET）
echo ============================================
tasklist /FI "IMAGENAME eq MultiShare.exe" 2>nul | find /I "MultiShare.exe" >nul
if errorlevel 1 goto build
echo.
echo 检测到 MultiShare.exe 正在运行。请先关闭程序，再重新运行本脚本。
goto end

:build
if exist "_publish_tmp" rd /s /q "_publish_tmp"
dotnet publish "src\MultiShare.Win\MultiShare.Win.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "_publish_tmp"
if errorlevel 1 (
  echo.
  echo 打包失败，请把上面的报错发出来。
  goto end
)
if not exist "发布" mkdir "发布"
copy /Y "_publish_tmp\MultiShare.exe" "发布\MultiShare.exe" >nul
if errorlevel 1 (
  echo.
  echo 复制失败：MultiShare.exe 可能还在运行，请关闭程序后重新运行本脚本。
  goto end
)
rd /s /q "_publish_tmp"
echo.
echo 打包完成：发布\MultiShare.exe（发布\data 和 发布\logs 保持不变）

:end
pause