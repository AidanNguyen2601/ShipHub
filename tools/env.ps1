# Tạo .env lần đầu: mật khẩu ngẫu nhiên và cổng web còn trống. Đã có .env thì giữ nguyên.
$ErrorActionPreference = "Stop"
$file = Join-Path (Split-Path $PSScriptRoot -Parent) ".env"
if (Test-Path $file) { exit 0 }
function New-Secret([int]$n) {
    $abc = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789"
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $b = New-Object byte[] 1; $s = ""
    while ($s.Length -lt $n) { $rng.GetBytes($b); if ($b[0] -lt 224) { $s += $abc[$b[0] % 56] } }
    $s
}
# Bỏ qua cổng đang có chương trình nghe và cổng đã gán cho container khác, kể cả container đang tắt.
$busy = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | ForEach-Object { [int]$_.LocalPort })
$ids = @(docker ps -aq)
if ($ids.Count) { $busy += @(docker inspect --format "{{range `$p, `$b := .HostConfig.PortBindings}}{{range `$b}}{{.HostPort}} {{end}}{{end}}" $ids) -split "\s+" | Where-Object { $_ } | ForEach-Object { [int]$_ } }
$port = 8230
while ($busy -contains $port) { $port++ }
$lines = @(
    "POSTGRES_PASSWORD=$(New-Secret 28)",
    "JWT_KEY=$(New-Secret 56)",
    "ADMIN_PASSWORD=$(New-Secret 12)",
    "DEMO_PASSWORD=$(New-Secret 10)",
    "DEMO_DAYS=14",
    "DEMO_LIVE=1",
    "MAP_PROVIDER=osm",
    "MAP_SERVER_KEY=",
    "MAP_BROWSER_KEY=",
    "WEB_PORT=$port",
    "WEB_BIND=127.0.0.1"
)
[IO.File]::WriteAllLines($file, $lines, (New-Object System.Text.UTF8Encoding $false))
Write-Host "Da tao .env, cong web $port."
