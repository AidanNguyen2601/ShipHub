# Chuẩn bị app (chạy 1 lần, chạy lại được): sinh thư mục Android/iOS, cài gói, thêm quyền.
$ErrorActionPreference = "Continue"
Set-Location $PSScriptRoot
$flutter = (Get-Command flutter -ErrorAction SilentlyContinue).Source
if (-not $flutter) { $flutter = "C:\src\flutter\bin\flutter.bat" }
if (-not (Test-Path $flutter)) { Write-Host "Chua tim thay Flutter SDK." -ForegroundColor Red; exit 1 }

if (-not (Test-Path "android")) {
    & $flutter create . --project-name shiphub --org vn.congty --platforms android,ios
    if ($LASTEXITCODE) { exit 1 }
    Remove-Item "test\widget_test.dart" -ErrorAction SilentlyContinue
}
& $flutter pub get
if ($LASTEXITCODE) { exit 1 }

$utf8 = New-Object System.Text.UTF8Encoding $false
$manifest = Join-Path $PSScriptRoot "android\app\src\main\AndroidManifest.xml"
$xml = [IO.File]::ReadAllText($manifest)
if ($xml -notmatch "android.permission.INTERNET") { $xml = $xml -replace "<application", "<uses-permission android:name=`"android.permission.INTERNET`"/>`r`n    <application" }
# Tài xế gửi vị trí cả khi tắt màn hình, qua dịch vụ nền có thông báo.
foreach ($perm in "ACCESS_FINE_LOCATION", "ACCESS_COARSE_LOCATION", "FOREGROUND_SERVICE", "FOREGROUND_SERVICE_LOCATION", "POST_NOTIFICATIONS", "WAKE_LOCK") {
    if ($xml -notmatch "android.permission.$perm`"") { $xml = $xml -replace "<application", "<uses-permission android:name=`"android.permission.$perm`"/>`r`n    <application" }
}
# Android 11 trở lên cần khai báo trước khi mở app gọi điện, bản đồ.
if ($xml -notmatch 'android:scheme="tel"') {
    $intents = "<intent><action android:name=`"android.intent.action.DIAL`"/><data android:scheme=`"tel`"/></intent>`r`n        <intent><action android:name=`"android.intent.action.VIEW`"/><data android:scheme=`"https`"/></intent>"
    if ($xml -match "<queries>") { $xml = $xml -replace "<queries>", "<queries>`r`n        $intents" } else { $xml = $xml -replace "</manifest>", "    <queries>`r`n        $intents`r`n    </queries>`r`n</manifest>" }
}
# HTTP chỉ để thử trong mạng nội bộ; khi có HTTPS hãy bỏ usesCleartextTraffic.
if ($xml -notmatch "usesCleartextTraffic") { $xml = $xml -replace "<application", "<application android:usesCleartextTraffic=`"true`"" }
# Kênh, biểu tượng và cách nhận diện máy của Firebase.
if ($xml -notmatch "firebase_messaging_installation_id_enabled") {
    $meta = "<meta-data android:name=`"firebase_messaging_installation_id_enabled`" android:value=`"true`"/>`r`n        <meta-data android:name=`"com.google.firebase.messaging.default_notification_channel_id`" android:value=`"tin`"/>`r`n        <meta-data android:name=`"com.google.firebase.messaging.default_notification_icon`" android:resource=`"@drawable/ic_thongbao`"/>"
    $xml = $xml -replace "</application>", "    $meta`r`n    </application>"
}
$xml = $xml -replace 'android:label="shiphub"', 'android:label="ShipHub"'
[IO.File]::WriteAllText($manifest, $xml, $utf8)

# Chuông báo đơn viết bằng Kotlin, và biểu tượng thông báo.
$main = Join-Path $PSScriptRoot "android\app\src\main"
Copy-Item "native\MainActivity.kt" "$main\kotlin\vn\congty\shiphub\MainActivity.kt" -Force
New-Item -ItemType Directory "$main\res\drawable" -Force | Out-Null
Copy-Item "native\ic_thongbao.xml" "$main\res\drawable\ic_thongbao.xml" -Force

# Có google-services.json (tải từ Firebase) thì nối Firebase; không có thì app chỉ báo khi còn chạy nền.
$values = "$main\res\values\firebase.xml"
$google = Join-Path $PSScriptRoot "google-services.json"
if (Test-Path $google) {
    $g = [IO.File]::ReadAllText($google) | ConvertFrom-Json
    $c = $g.client | Where-Object { $_.client_info.android_client_info.package_name -eq "vn.congty.shiphub" } | Select-Object -First 1
    if (-not $c) { Write-Host "google-services.json khong co app Android vn.congty.shiphub." -ForegroundColor Red; exit 1 }
    $rows = @{ gcm_defaultSenderId = $g.project_info.project_number; project_id = $g.project_info.project_id; google_app_id = $c.client_info.mobilesdk_app_id; google_api_key = $c.api_key[0].current_key }
    $text = ($rows.GetEnumerator() | ForEach-Object { "    <string name=`"$($_.Key)`" translatable=`"false`">$([Security.SecurityElement]::Escape($_.Value))</string>" }) -join "`n"
    [IO.File]::WriteAllText($values, "<?xml version=`"1.0`" encoding=`"utf-8`"?>`n<resources>`n$text`n</resources>`n", $utf8)
    Write-Host "Da noi Firebase: $($g.project_info.project_id)"
} else {
    if (Test-Path $values) { Remove-Item $values }
    Write-Host "Chua co google-services.json: app chua nhan duoc tin khi da tat han."
}

$plist = Join-Path $PSScriptRoot "ios\Runner\Info.plist"
$p = [IO.File]::ReadAllText($plist)
if ($p -notmatch "NSCameraUsageDescription") {
    $p = $p -replace "(?s)</dict>\s*</plist>", "`t<key>NSCameraUsageDescription</key>`n`t<string>Chụp ảnh lúc lấy và giao hàng.</string>`n`t<key>NSPhotoLibraryUsageDescription</key>`n`t<string>Chọn ảnh đính kèm.</string>`n`t<key>NSLocationWhenInUseUsageDescription</key>`n`t<string>Tìm đơn gần bạn và cho khách thấy tài xế đang tới đâu.</string>`n</dict>`n</plist>"
    [IO.File]::WriteAllText($plist, $p, $utf8)
}
Write-Host "Xong." -ForegroundColor Green
exit 0
