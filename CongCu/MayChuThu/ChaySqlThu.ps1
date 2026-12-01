# Chạy 1 script SQL của dự án lên DB thử MES_THU (01/12/2026) – KHÔNG BAO GIỜ chạy lên MES.
# Ví dụ: powershell -NoProfile -File CongCu\MayChuThu\ChaySqlThu.ps1 -File Database\61_NhatKyLyDoDung.sql
# Tự bỏ BOM (kể cả BOM kép), đổi "USE MES;" → "USE MES_THU;", bật QUOTED_IDENTIFIER (-I), kiểm tra không tạo nhầm vào master.
param([Parameter(Mandatory = $true)][string]$File)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$Root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$src = if ([IO.Path]::IsPathRooted($File)) { $File } else { Join-Path $Root $File }
$s = [IO.File]::ReadAllText($src, [Text.Encoding]::UTF8).TrimStart([char]0xFEFF)
if ($s -notmatch '(?im)^\s*USE\s+\[?MES\]?\s*;') { throw "Script không có dòng 'USE MES;' – không chạy để tránh chạy nhầm DB." }
if ($s -match '(?i)\bMES\s*\.\s*dbo\b|\[MES\]\s*\.|ALTER\s+DATABASE\s+\[?MES\b') { throw "Script tham chiếu cứng DB MES (MES.dbo / ALTER DATABASE MES) – không chạy lên MES_THU được an toàn." }
$s = $s -replace '(?im)^(\s*USE\s+)\[?MES\]?(\s*;)', '$1MES_THU$2'
$tmp = Join-Path $env:TEMP ('mes_thu_' + [IO.Path]::GetFileName($src))
[IO.File]::WriteAllText($tmp, $s, (New-Object Text.UTF8Encoding $true))
try {
    & sqlcmd -S 'localhost,14330' -E -C -b -f 65001 -I -d MES_THU -i $tmp
    $code = $LASTEXITCODE
} finally { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
"exit=$code"
try {
    $m = & sqlcmd -S 'localhost,14330' -E -C -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM master.sys.objects WHERE is_ms_shipped = 0 AND create_date >= DATEADD(minute, -5, GETDATE())"
    if ([int]($m | Select-Object -First 1) -gt 0) { "CẢNH BÁO: có object mới trong master trong 5 phút qua – kiểm tra ngay (BOM / USE bị bỏ qua?)" }
} catch { "Không kiểm tra được master: $($_.Exception.Message)" }
exit $code
