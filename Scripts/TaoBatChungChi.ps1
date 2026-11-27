# Tạo file CaiChungChi_MES.bat cho MÁY TÍNH Windows (27/11/2026 – anh Sơn): cài chứng chỉ gốc InjectionMES Local CA
# vào kho "Trusted Root" để Chrome / Edge mở https://<server> không báo NET::ERR_CERT_AUTHORITY_INVALID.
# File .bat chứa sẵn chứng chỉ (base64) → chạy được ở mọi máy, không cần mạng. Tải ở trang Cài app (/CaiChungChi_MES.bat).
# Gọi từ Scripts\CaiHttps.ps1 sau khi xuất ca.cer; chạy riêng được:  powershell -File Scripts\TaoBatChungChi.ps1
param([string]$CaFile = "$PSScriptRoot\..\Web\wwwroot\ca.cer")
$R = (Resolve-Path "$PSScriptRoot\..").Path
$bytes = [IO.File]::ReadAllBytes((Resolve-Path $CaFile).Path)
$cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2(, $bytes)
$b64 = [Convert]::ToBase64String($bytes)
$tp = $cert.Thumbprint
$exp = $cert.NotAfter.ToString('dd/MM/yyyy')

$lines = @(
'@echo off'
'chcp 65001 >nul'
'title Cai chung chi MES (InjectionMES Local CA)'
'rem Cai chung chi goc InjectionMES Local CA vao kho Trusted Root cua Windows.'
'rem Sau khi cai: Chrome / Edge mo https://192.168.70.250 khong con bao NET::ERR_CERT_AUTHORITY_INVALID.'
"rem Chung chi het han $exp - van tay (thumbprint): $tp"
'echo.'
'echo  ===== CÀI CHỨNG CHỈ MES CHO MÁY TÍNH ====='
'echo.'
'net session >nul 2>&1'
'if errorlevel 1 if not "%~1"=="/user" if not "%~1"=="/elev" ('
'  echo  Đang xin quyền quản trị - bấm Yes ở cửa sổ Windows hỏi...'
'  powershell -NoProfile -Command "try { Start-Process -FilePath ''%~f0'' -ArgumentList ''/elev'' -Verb RunAs -ErrorAction Stop; exit 0 } catch { exit 1 }"'
'  if not errorlevel 1 exit /b'
'  echo  Không có quyền quản trị - cài cho riêng tài khoản Windows này.'
'  call "%~f0" /user'
'  exit /b'
')'
"set `"B=$b64`""
'set "T=%TEMP%\InjectionMES-CA.cer"'
'powershell -NoProfile -Command "[IO.File]::WriteAllBytes($env:T, [Convert]::FromBase64String($env:B))"'
'if not exist "%T%" ( echo  [LỖI] Không ghi được file tạm %T% & goto :end )'
'net session >nul 2>&1'
'if errorlevel 1 ('
'  echo  Windows sẽ hỏi "Do you want to install this certificate?" - bấm Yes.'
'  certutil -user -f -addstore Root "%T%" >nul'
') else ('
'  certutil -f -addstore Root "%T%" >nul'
')'
'set "E=%errorlevel%"'
'del "%T%" >nul 2>&1'
'echo.'
'if "%E%"=="0" ('
'  echo  [OK] Đã cài chứng chỉ InjectionMES Local CA.'
'  echo.'
'  echo  Bước tiếp: TẮT HẲN Chrome / Edge ^(đóng mọi cửa sổ^) rồi mở lại'
'  echo     https://192.168.70.250'
'  echo  Firefox dùng kho riêng: about:config → security.enterprise_roots.enabled = true.'
') else ('
'  echo  [LỖI] Cài không thành công ^(mã %E%^). Chuột phải file này → Run as administrator rồi thử lại.'
')'
':end'
'echo.'
'pause'
)
$out = "$R\Web\wwwroot\CaiChungChi_MES.bat"
$utf8 = New-Object System.Text.UTF8Encoding($false)        # UTF-8 không BOM (BOM làm hỏng dòng @echo off), xuống dòng CRLF
[IO.File]::WriteAllText($out, ($lines -join "`r`n") + "`r`n", $utf8)
foreach ($d in @("$R\bin\Release\Web\wwwroot")) { if (Test-Path $d) { Copy-Item $out "$d\CaiChungChi_MES.bat" -Force } }
Write-Output "Đã tạo $out (chứng chỉ $tp, hết hạn $exp)"
