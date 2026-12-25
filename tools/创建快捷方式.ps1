$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$icon = Join-Path $root "assets\icon.ico"
$wsh = New-Object -ComObject WScript.Shell

function Resolve-FirstExisting([string[]]$paths) {
    foreach ($p in $paths) {
        if (Test-Path $p) { return $p }
    }
    return $null
}

$appExe = Resolve-FirstExisting @(
    (Join-Path $root "release\AI-Chan TextBox.exe"),
    (Join-Path $root "src-dotnet\src\Manosaba.App\bin\Release\net9.0-windows10.0.19041.0\Manosaba.App.exe"),
    (Join-Path $root "src-dotnet\src\Manosaba.App\bin\Debug\net9.0-windows10.0.19041.0\Manosaba.App.exe")
)

$srvExe = Resolve-FirstExisting @(
    (Join-Path $root "release\AiChan.Server.exe"),
    (Join-Path $root "src-dotnet\src\Manosaba.Server\bin\Release\net9.0\Manosaba.Server.exe"),
    (Join-Path $root "src-dotnet\src\Manosaba.Server\bin\Debug\net9.0\Manosaba.Server.exe")
)

$items = @()
if ($appExe) {
    $items += @{ Name = "AI-Chan TextBox.lnk"; Target = $appExe; Desc = "启动 AI-Chan TextBox 桌面端" }
}
if ($srvExe) {
    $items += @{ Name = "AI-Chan 插件控制台.lnk"; Target = $srvExe; Desc = "静默启动本地渲染服务并打开网页控制台" }
}

foreach ($it in $items) {
    $lnk = $wsh.CreateShortcut((Join-Path $root $it.Name))
    $lnk.TargetPath = $it.Target
    $lnk.WorkingDirectory = Split-Path -Parent $it.Target
    $lnk.Description = $it.Desc
    if (Test-Path $icon) { $lnk.IconLocation = "$icon,0" }
    $lnk.Save()
    Write-Host "Created native shortcut:" (Join-Path $root $it.Name) "->" $it.Target
}
