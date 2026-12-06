# Script đóng gói bản nộp bài gọn nhẹ (CHỈ ĐỌC dự án gốc, KHÔNG xóa/sửa gì ở gốc)
# Chạy từ thư mục gốc repository: powershell -ExecutionPolicy Bypass -File tools\DongGoiNopBai.ps1

$ErrorActionPreference = "Stop"
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$rootDir = Split-Path -Parent $scriptDir
$parentDir = Split-Path -Parent $rootDir
$outDir = Join-Path $parentDir "NopBai"
$zipPath = Join-Path $parentDir "SKYVN_AIR_NopBai.zip"

function Get-FolderSizeMB($path) {
    if (-not (Test-Path $path)) { return 0 }
    $sum = (Get-ChildItem $path -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
    return [math]::Round(($sum / 1MB), 2)
}

$origMB = Get-FolderSizeMB $rootDir
$libMB = Get-FolderSizeMB (Join-Path $rootDir "QL_DatVeMayBay\wwwroot\lib")

if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
New-Item -ItemType Directory -Path $outDir -Force | Out-Null

# Danh mục loại trừ khi copy (dùng robocopy để loại trừ chính xác, an toàn, chỉ đọc gốc)
$excludeDirs = @(".git", ".vs", "bin", "obj", "tools", "node_modules")
$excludeFiles = @("appsettings.Development.json", "*.user", "*.suo", "*.db-wal", "*.db-shm", "*.tmp", "Thumbs.db")

# Copy toàn bộ cây dự án trừ các thư mục/file nặng & nhạy cảm
# Lưu ý: giữ lại thư mục tools/ ở gốc (chứa chính script này), chỉ loại trừ App_Data\tools!
$roboArgs = @(
    $rootDir, $outDir, "/E", "/NFL", "/NDL", "/NJH", "/NJS", "/NP",
    "/XD", ".git", ".vs", "bin", "obj", "node_modules", (Join-Path $rootDir "QL_DatVeMayBay\App_Data\tools"),
    "/XF", "appsettings.Development.json", "*.user", "*.suo", "*.db-wal", "*.db-shm", "*.tmp", "Thumbs.db"
)
& robocopy @roboArgs | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Robocopy thất bại với mã $LASTEXITCODE" }

# Dọn wwwroot/uploads/* trong bản NopBai (chỉ giữ .gitkeep)
$outUploads = Join-Path $outDir "QL_DatVeMayBay\wwwroot\uploads"
if (Test-Path $outUploads) {
    Get-ChildItem $outUploads -Recurse -File -Force | Where-Object { $_.Name -ne ".gitkeep" } | Remove-Item -Force
}

# Nén thành SKYVN_AIR_NopBai.zip
Compress-Archive -Path (Join-Path $outDir "*") -DestinationPath $zipPath -CompressionLevel Optimal -Force

$cleanMB = Get-FolderSizeMB $outDir
$zipMB = [math]::Round(((Get-Item $zipPath).Length / 1MB), 2)

Write-Output "=== DONG GOI BAN NOP THANH CONG ==="
Write-Output "Thu muc goc          : $rootDir ($origMB MB)"
Write-Output "Thu muc NopBai       : $outDir ($cleanMB MB)"
Write-Output "File nen nop bai     : $zipPath ($zipMB MB)"
Write-Output "Giu lai wwwroot/lib  : $libMB MB (chua loai bo vi can xac nhan)"
Write-Output "Cac muc da loai bo   : .git, .vs, bin, obj, App_Data/tools (cloudflared.exe), wwwroot/uploads/* (giu .gitkeep), appsettings.Development.json (giu .example), *.user, *.suo, *.db-wal/-shm"
