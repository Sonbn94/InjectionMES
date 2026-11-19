@echo off
chcp 65001 >nul
rem Xuat bo du lieu huan luyen doc so bo dem khuon (anh + nhan) ra E:\MES_DuLieuOCR. Chi doc du lieu MES.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0XuatDuLieuOCR.ps1" %*
pause
