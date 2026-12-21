@echo off
setlocal
cd /d "%~dp0"
echo ============================================
echo   编译 多协议共享工具（Avalonia 版 + WinForms 版）
echo ============================================
dotnet build "src\MultiShare.Avalonia\MultiShare.Avalonia.csproj" -c Release
if errorlevel 1 (
  echo.
  echo Avalonia 版编译失败，请看上面的错误信息。
  goto end
)
dotnet build "src\MultiShare.Win\MultiShare.Win.csproj" -c Release
if errorlevel 1 (
  echo.
  echo WinForms 版编译失败，请看上面的错误信息。
  goto end
)
echo.
echo 编译成功，程序在这里：
echo   src\MultiShare.Avalonia\bin\Release\net6.0-windows\MultiShare.Avalonia.exe
echo   src\MultiShare.Win\bin\Release\net6.0-windows\MultiShare.exe
:end
pause