@echo off
setlocal
cd /d "%~dp0"
echo ============================================
echo   编译 多协议共享工具
echo ============================================
dotnet build "src\MultiShare.Win\MultiShare.Win.csproj" -c Release
if errorlevel 1 (
  echo.
  echo 编译失败，请把上面的报错发出来。
) else (
  echo.
  echo 编译成功，程序在这里：
  echo   src\MultiShare.Win\bin\Release\net6.0-windows\MultiShare.exe
)
pause