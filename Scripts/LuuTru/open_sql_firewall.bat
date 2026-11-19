@echo off
REM KHONG CON DUNG. Tu ban web, may khac chi can trinh duyet (http://IP_server:8080) - khong mo cong SQL 1433 ra mang nua.
REM Neu truoc day da chay file nay, lenh duoi day se dong lai cong 1433:
netsh advfirewall firewall delete rule name="InjectionMES SQL 1433"
pause
