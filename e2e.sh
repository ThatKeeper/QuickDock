#!/bin/bash
# Uso: ./e2e.sh [filtro]   Abre una ventana de prueba y teclea en ella durante un minuto.
cd "$(dirname "$0")"; export DOTNET_ROOT="$(cygpath -w "$LOCALAPPDATA/Microsoft/dotnet")"
timeout ${QD_LIMITE:-170} tests/QuickDock.E2E/bin/Debug/net10.0-windows/QuickDock.E2E.exe "$(cygpath -w "${QD_EXE:-src/QuickDock.App/bin/Debug/net10.0-windows/QuickDock.exe}")" "$@"
