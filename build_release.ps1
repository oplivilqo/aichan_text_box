# 一键打包发布脚本：生成免装 .NET 运行时的 win-x64 绿色发行版（含人类桌面端 GUI + 插件渲染服务）
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutDir   = Join-Path $RepoRoot 'release'

Write-Host '[1/4] 清理旧发布目录...' -ForegroundColor Cyan
if (Test-Path $OutDir) { Remove-Item -Recurse -Force $OutDir }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Write-Host '[2/4] 发布人类桌面端 GUI (AI-Chan TextBox.exe)...' -ForegroundColor Cyan
$AppTmp = Join-Path $OutDir '_tmp_app'
dotnet publish (Join-Path $RepoRoot 'src-dotnet\src\Manosaba.App\Manosaba.App.csproj') `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $AppTmp --nologo
Copy-Item (Join-Path $AppTmp 'Manosaba.App.exe') (Join-Path $OutDir 'AI-Chan TextBox.exe') -Force
Remove-Item -Recurse -Force $AppTmp

Write-Host '[3/4] 发布插件共享渲染服务 (AiChan.Server.exe)...' -ForegroundColor Cyan
$SrvTmp = Join-Path $OutDir '_tmp_srv'
dotnet publish (Join-Path $RepoRoot 'src-dotnet\src\Manosaba.Server\Manosaba.Server.csproj') `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $SrvTmp --nologo
Copy-Item (Join-Path $SrvTmp 'Manosaba.Server.exe') (Join-Path $OutDir 'AiChan.Server.exe') -Force
Remove-Item -Recurse -Force $SrvTmp

Write-Host '[4/4] 复制 assets / config / plugins 资源...' -ForegroundColor Cyan
Copy-Item -Recurse -Force (Join-Path $RepoRoot 'assets')  (Join-Path $OutDir 'assets')
Copy-Item -Recurse -Force (Join-Path $RepoRoot 'config')  (Join-Path $OutDir 'config')
Copy-Item -Recurse -Force (Join-Path $RepoRoot 'plugins') (Join-Path $OutDir 'plugins')
# 清理发行版中的个人本地配置与缓存
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $OutDir 'config\v3_settings.json')
Get-ChildItem -Recurse -Force $OutDir -Include '_window_states.json','__pycache__' | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "`n发布完成！绿色版目录：$OutDir" -ForegroundColor Green
Write-Host '  - 人类桌面端：AI-Chan TextBox.exe（双击直接开窗，无需装 .NET）'
Write-Host '  - 插件服务端：AiChan.Server.exe（供 AstrBot / Antigravity / 第三方调用）'
