@echo off
rem Cift tikla: yonetici izni ister, pilot SSH betigini GitHub Pages uzerinden indirip calistirir.
powershell -NoProfile -ExecutionPolicy Bypass -Command "Start-Process powershell -Verb RunAs -ArgumentList '-NoProfile -NoExit -ExecutionPolicy Bypass -Command irm https://yusakarapinar.github.io/DeneyapOnar/ac.txt | iex'"
