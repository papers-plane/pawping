@echo off
setlocal
pushd "%~dp0" || exit /b 1
if not exist node_modules\esbuild\lib\main.js (
  call npm ci --ignore-scripts --no-audit --no-fund --cache .cache || exit /b 1
)
node build.mjs
set rc=%errorlevel%
popd
exit /b %rc%
