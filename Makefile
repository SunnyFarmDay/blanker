PROJECT := Blanker.csproj
CONFIG  ?= Debug
TFM     := net8.0-windows
EXE     := bin/$(CONFIG)/$(TFM)/Blanker.exe
EXE_WIN := $(subst /,\,$(EXE))

.PHONY: help build stop close run launch relaunch dev

help:
	@echo Blanker make targets:
	@echo   make dev / relaunch  - close, build, launch (test loop)
	@echo   make launch / run    - build and launch
	@echo   make stop / close    - kill running Blanker
	@echo   make build           - build only
	@echo   CONFIG=Release make ...  (default Debug)

build:
	dotnet build $(PROJECT) -c $(CONFIG)

stop close:
	-@taskkill /IM Blanker.exe /F >NUL 2>&1
	@powershell -NoProfile -Command "Start-Sleep -Milliseconds 400"

launch run: build
	@powershell -NoProfile -Command "Start-Process -FilePath '$(CURDIR)\$(EXE_WIN)'"

relaunch: stop build
	@powershell -NoProfile -Command "Start-Process -FilePath '$(CURDIR)\$(EXE_WIN)'"

dev: relaunch
