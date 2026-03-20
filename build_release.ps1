$ErrorActionPreference = "Stop"

$Version = "v1.0.0-beta"
$ProjectPath = ".\src\EasyKVM.Wpf\EasyKVM.Wpf.csproj"
$Runtime = "win-x64"
$Configuration = "Release"
$PublishPath = ".\src\EasyKVM.Wpf\bin\$Configuration\net8.0-windows10.0.19041.0\$Runtime\publish"
$AssemblePath = ".\EasyKVM_Release"
$ZipPath = ".\EasyKVM_${Version}_win-x64.zip"

Write-Host "==> Publishing EasyKVM $Version ..." -ForegroundColor Cyan

dotnet publish $ProjectPath `
    -c $Configuration `
    -r $Runtime `
    --self-contained false `
    -p:PublishSingleFile=true

if (Test-Path $AssemblePath) {
    Remove-Item $AssemblePath -Recurse -Force
}

if (Test-Path $ZipPath) {
    Remove-Item $ZipPath -Force
}

New-Item -ItemType Directory -Path $AssemblePath | Out-Null

$PublishedExe = Join-Path $PublishPath "EasyKVM.Wpf.exe"
if (-not (Test-Path $PublishedExe)) {
    throw "未找到发布产物：$PublishedExe"
}

Copy-Item $PublishedExe -Destination $AssemblePath -Force
Copy-Item ".\bin" -Destination (Join-Path $AssemblePath "bin") -Recurse -Force

Compress-Archive -Path (Join-Path $AssemblePath "*") -DestinationPath $ZipPath -Force

Remove-Item $AssemblePath -Recurse -Force

Write-Host ""
Write-Host "打包成功：$ZipPath" -ForegroundColor Green
