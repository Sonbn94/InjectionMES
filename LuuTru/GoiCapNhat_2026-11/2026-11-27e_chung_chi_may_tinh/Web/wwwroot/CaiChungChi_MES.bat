@echo off
chcp 65001 >nul
title Cai chung chi MES (InjectionMES Local CA)
rem Cai chung chi goc InjectionMES Local CA vao kho Trusted Root cua Windows.
rem Sau khi cai: Chrome / Edge mo https://192.168.70.250 khong con bao NET::ERR_CERT_AUTHORITY_INVALID.
rem Chung chi het han 18/11/2036 - van tay (thumbprint): 525A7D7F3AB213E8C800B55C536C0AD2571CBF06
echo.
echo  ===== CÀI CHỨNG CHỈ MES CHO MÁY TÍNH =====
echo.
net session >nul 2>&1
if errorlevel 1 if not "%~1"=="/user" if not "%~1"=="/elev" (
  echo  Đang xin quyền quản trị - bấm Yes ở cửa sổ Windows hỏi...
  powershell -NoProfile -Command "try { Start-Process -FilePath '%~f0' -ArgumentList '/elev' -Verb RunAs -ErrorAction Stop; exit 0 } catch { exit 1 }"
  if not errorlevel 1 exit /b
  echo  Không có quyền quản trị - cài cho riêng tài khoản Windows này.
  call "%~f0" /user
  exit /b
)
set "B=MIIDUjCCAjqgAwIBAgIQJsTy2v28ToBCAATHFSq4BjANBgkqhkiG9w0BAQsFADAyMRAwDgYDVQQKDAdLQiBUZWNoMR4wHAYDVQQDDBVJbmplY3Rpb25NRVMgTG9jYWwgQ0EwHhcNMjYxMTE4MDEyMTI4WhcNMzYxMTE4MDEzMDIyWjAyMRAwDgYDVQQKDAdLQiBUZWNoMR4wHAYDVQQDDBVJbmplY3Rpb25NRVMgTG9jYWwgQ0EwggEiMA0GCSqGSIb3DQEBAQUAA4IBDwAwggEKAoIBAQDmWWdlK4ges7JDYzY8OgH0JtohkEf81t8R7YTIvY8G2wnd5EvRsWiUYJInzsVqdZ1etQXYEgIHeXtwhVoEm3vS3iLPMEqzxFSkz7C1BPsTiyc+b3CNkMI05aUqzUci/F9OZ1x79cZYGkSZ/zU3L1073jsb780iMxOS73ggGrYk4WcvGglHM3Bn+qyiwGJQFBynmnwr267X2/5csJIe9Zs1iUtJfmsTeylHMMEvZgptjxtfvOlfWf6Fk6mDl7Wy4x2eQch9+OjBdkiNCDAIXksAA9rT4oG5lyZjcK7n0PlB6pmQ3/kAIjS6enUQ9wfG8C/CeBIWKs1huKvSeNa2kTGpAgMBAAGjZDBiMA4GA1UdDwEB/wQEAwIBhjAdBgNVHSUEFjAUBggrBgEFBQcDAgYIKwYBBQUHAwEwEgYDVR0TAQH/BAgwBgEB/wIBADAdBgNVHQ4EFgQUTLhLIwmaRW0JJoWVnf+3VcbGFg0wDQYJKoZIhvcNAQELBQADggEBAI1nFgxlvJwUvgU69VjrlCSeJLBAGuONZ+eKHr7JUFPkY4LtogiTy9go2A8/uCi0UkmRqzeJ6kn14N82UoHWm0fG1MtTGhtM9cWyBRLDqmvJE7ghI58Nx6lVvDAREViU7MmCYDRytyXvaks5SQ+flmnzfXR9Kzm6wf4yJex4vEFTjAE5xKf44a/MepMLK+f5jIyE/e3mu4saNX7VCZjhQierdFYX3AAAAoEfIEZom/0WHFUAkhdH0HB4qVUrHMxpqXVPNei1W+PLIC914qRFh8FexH1f1y7XsyScc3a3otXJJ0fjwITSglK3+dba7SzbUppsi1bHTlLH+a+ZowhFn8Y="
set "T=%TEMP%\InjectionMES-CA.cer"
powershell -NoProfile -Command "[IO.File]::WriteAllBytes($env:T, [Convert]::FromBase64String($env:B))"
if not exist "%T%" ( echo  [LỖI] Không ghi được file tạm %T% & goto :end )
net session >nul 2>&1
if errorlevel 1 (
  echo  Windows sẽ hỏi "Do you want to install this certificate?" - bấm Yes.
  certutil -user -f -addstore Root "%T%" >nul
) else (
  certutil -f -addstore Root "%T%" >nul
)
set "E=%errorlevel%"
del "%T%" >nul 2>&1
echo.
if "%E%"=="0" (
  echo  [OK] Đã cài chứng chỉ InjectionMES Local CA.
  echo.
  echo  Bước tiếp: TẮT HẲN Chrome / Edge ^(đóng mọi cửa sổ^) rồi mở lại
  echo     https://192.168.70.250
  echo  Firefox dùng kho riêng: about:config → security.enterprise_roots.enabled = true.
) else (
  echo  [LỖI] Cài không thành công ^(mã %E%^). Chuột phải file này → Run as administrator rồi thử lại.
)
:end
echo.
pause
