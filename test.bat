@echo off
rem Builds and runs the tests with simulated microphones; see tests\run.ps1. "test.bat -All" prints every check.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0tests\run.ps1" %*
