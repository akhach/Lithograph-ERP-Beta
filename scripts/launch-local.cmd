@echo off
rem Desktop shortcut target for a separately approved single-PC installation.
rem No service control, URL arguments, alternate origin or certificate exceptions.
start "" "%ProgramFiles%\Google\Chrome\Application\chrome.exe" "https://lithograph.localhost/"
