#!/usr/bin/env bash
set -e

# ==============================================================================
# CisBox — Скрипт видалення програми (Uninstall)
# ==============================================================================

RED='\033[0;31m'
GREEN='\033[0;32m'
BLUE='\033[0;34m'
CYAN='\033[0;36m'
NC='\033[0m'

echo -e "${CYAN}================================================================================${NC}"
echo -e "${CYAN}                    ⚡ CisBox — Видалення програми                            ${NC}"
echo -e "${CYAN}================================================================================${NC}"

if [ -n "$PREFIX" ]; then
    INSTALL_DIR="$PREFIX/share/cisbox"
    LAUNCHER="$PREFIX/bin/cisbox"
    DESKTOP_FILE="$PREFIX/share/applications/cisbox.desktop"
    ICON_FILE="$PREFIX/share/icons/hicolor/256x256/apps/cisbox.png"
elif [ "$EUID" -eq 0 ]; then
    INSTALL_DIR="/opt/cisbox"
    LAUNCHER="/usr/local/bin/cisbox"
    DESKTOP_FILE="/usr/share/applications/cisbox.desktop"
    ICON_FILE="/usr/share/icons/hicolor/256x256/apps/cisbox.png"
else
    INSTALL_DIR="$HOME/.local/share/cisbox"
    LAUNCHER="$HOME/.local/bin/cisbox"
    DESKTOP_FILE="$HOME/.local/share/applications/cisbox.desktop"
    ICON_FILE="$HOME/.local/share/icons/hicolor/256x256/apps/cisbox.png"
fi

echo -e "${BLUE}▶ Видалення файлів програми...${NC}"
[ -d "$INSTALL_DIR" ] && rm -rf "$INSTALL_DIR" && echo "  - Видалено каталог: $INSTALL_DIR"
[ -f "$LAUNCHER" ] && rm -f "$LAUNCHER" && echo "  - Видалено команду: $LAUNCHER"
[ -f "$DESKTOP_FILE" ] && rm -f "$DESKTOP_FILE" && echo "  - Видалено ярлик меню: $DESKTOP_FILE"
[ -f "$ICON_FILE" ] && rm -f "$ICON_FILE" && echo "  - Видалено іконку: $ICON_FILE"

if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$(dirname "$DESKTOP_FILE")" 2>/dev/null || true
fi

echo -e "\n${GREEN}✔ CisBox повністю видалено з системи.${NC}\n"
