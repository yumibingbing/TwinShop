@echo off
setlocal
if not "%~1"=="" goto command
python "%~dp0..\..\tools\grok_chat.py" start
if errorlevel 1 pause
exit /b %errorlevel%
:command
python "%~dp0..\..\tools\grok_chat.py" %*
exit /b %errorlevel%
