@echo off
rem 跟喵走 启动器
cd /d "%~dp0"
if not exist "FollowMomo.exe" (
  echo 正在编译，请稍等...
  call build.bat
  if not exist "FollowMomo.exe" exit /b 1
)
start "" "FollowMomo.exe"
