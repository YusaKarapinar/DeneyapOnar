@echo off
rem Cift tikla: yonetici izni ister, pilot SSH betigini GitHub main dalindan indirip calistirir.
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -NoExit -ExecutionPolicy Bypass -Command irm https://raw.githubusercontent.com/YusaKarapinar/DeneyapOnar/main/scripts/pilot-ssh-ac.ps1 | iex'"
