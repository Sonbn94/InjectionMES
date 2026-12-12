@echo off
REM Go 2 dich vu MesCollector va MesWeb (khong xoa du lieu, khong xoa thu muc). Chay bang "Run as administrator".
for %%s in (MesCollector InjectionCollector MesWeb) do (
  sc stop %%s >nul 2>&1
  timeout /t 5 /nobreak >nul
  sc delete %%s
)
netsh advfirewall firewall delete rule name="InjectionMES Web 8080" >nul 2>&1
pause
