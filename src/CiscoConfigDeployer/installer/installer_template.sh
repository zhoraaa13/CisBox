#!/usr/bin/env bash
# ==============================================================================
# CisBox — Автономний графічний та консольний установщик для Linux
# ==============================================================================
set -e

APP_NAME="CisBox"
APP_VERSION="1.0.0"
DEFAULT_INSTALL_DIR="$HOME/.local/share/cisbox"
DEFAULT_BIN_DIR="$HOME/.local/bin"
DEFAULT_DESKTOP_DIR="$(xdg-user-dir DESKTOP 2>/dev/null || echo "$HOME/Стільниця")"
[ ! -d "$DEFAULT_DESKTOP_DIR" ] && DEFAULT_DESKTOP_DIR="$HOME/Desktop"
[ ! -d "$DEFAULT_DESKTOP_DIR" ] && DEFAULT_DESKTOP_DIR="$HOME/Стільниця"

GUI_MODE=false
if [ -n "$DISPLAY" ] || [ -n "$WAYLAND_DISPLAY" ]; then
    if command -v zenity >/dev/null 2>&1; then
        GUI_MODE=true
    fi
fi

if [ "$1" = "--cli" ] || [ "$1" = "-c" ]; then
    GUI_MODE=false
fi

# Function to extract payload
extract_payload() {
    local target_dir="$1"
    mkdir -p "$target_dir"
    local payload_start
    payload_start=$(awk '/^__PAYLOAD_START_BELOW__/ {print NR + 1; exit 0; }' "$0")
    tail -n +"$payload_start" "$0" | tar -xz -C "$target_dir"
}

# ------------------------------------------------------------------------------
# GUI MODE (Zenity)
# ------------------------------------------------------------------------------
if [ "$GUI_MODE" = true ]; then
    zenity --info \
        --title="$APP_NAME v$APP_VERSION — Майстер встановлення" \
        --width=450 \
        --ok-label="Далі ▶" \
        --text="<big><b>Ласкаво просимо до встановлення $APP_NAME!</b></big>\n\n$APP_NAME — зручний інструмент для автоматизації, налаштування та моніторингу комутаторів і маршрутизаторів Cisco.\n\nНатисніть <b>«Далі»</b>, щоб обрати каталог та параметри встановлення." 2>/dev/null || exit 0

    INSTALL_DIR=$(zenity --file-selection \
        --directory \
        --save \
        --confirm-overwrite \
        --title="Виберіть каталог для встановлення $APP_NAME" \
        --filename="$DEFAULT_INSTALL_DIR" 2>/dev/null)

    if [ -z "$INSTALL_DIR" ]; then
        exit 0
    fi

    CHOICES=$(zenity --list --checklist \
        --title="Параметри встановлення $APP_NAME" \
        --text="Позначте галочками потрібні опції:" \
        --width=520 --height=320 \
        --column="Вибір" --column="ID" --column="Параметр" \
        --hide-column=2 --print-column=2 --separator="," \
        TRUE "desktop" "Створити ярлик на Робочому столі" \
        TRUE "menu" "Додати до головного меню додатків" \
        TRUE "path" "Створити команду 'cisbox' у терміналі (~/.local/bin)" \
        TRUE "dialout" "Перевірити права доступу до консолі (COM-порт)" \
        TRUE "launch" "Запустити CisBox після завершення" 2>/dev/null)

    if [ $? -ne 0 ]; then
        exit 0
    fi

    (
        echo "10"; echo "# Створення цільової папки..."; sleep 0.2
        mkdir -p "$INSTALL_DIR"
        mkdir -p "$DEFAULT_BIN_DIR"
        mkdir -p "$HOME/.local/share/applications"
        mkdir -p "$HOME/.local/share/icons/hicolor/256x256/apps"

        echo "30"; echo "# Розпакування файлів програми..."; sleep 0.2
        extract_payload "$INSTALL_DIR"

        chmod +x "$INSTALL_DIR/CiscoConfigDeployer"
        if [ -f "$INSTALL_DIR/assets/icon.png" ]; then
            cp "$INSTALL_DIR/assets/icon.png" "$HOME/.local/share/icons/hicolor/256x256/apps/cisbox.png"
            ICON_PATH="$HOME/.local/share/icons/hicolor/256x256/apps/cisbox.png"
        else
            ICON_PATH="utilities-terminal"
        fi

        echo "60"; echo "# Налаштування лаунчера та меню..."; sleep 0.2
        LAUNCHER="$DEFAULT_BIN_DIR/cisbox"
        cat << EOF_LAUNCHER > "$LAUNCHER"
#!/usr/bin/env bash
exec "$INSTALL_DIR/CiscoConfigDeployer" "\$@"
EOF_LAUNCHER
        chmod +x "$LAUNCHER"

        # Створення .desktop файлу
        DESKTOP_TEMPLATE="$INSTALL_DIR/cisbox.desktop"
        cat << EOF_DESKTOP > "$DESKTOP_TEMPLATE"
[Desktop Entry]
Version=1.0
Type=Application
Name=CisBox
GenericName=Налаштування Cisco
Comment=CisBox — зручне налаштування та моніторинг пристроїв Cisco
Exec=$LAUNCHER
Icon=$ICON_PATH
Terminal=false
Categories=Network;Development;System;
StartupNotify=true
StartupWMClass=CiscoConfigDeployer
Keywords=cisco;terminal;putty;ssh;serial;console;provisioning;winbox;
EOF_DESKTOP
        chmod 644 "$DESKTOP_TEMPLATE"

        # Опція: Меню додатків
        if echo "$CHOICES" | grep -qw "menu"; then
            cp "$DESKTOP_TEMPLATE" "$HOME/.local/share/applications/cisbox.desktop"
            if command -v update-desktop-database >/dev/null 2>&1; then
                update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
            fi
        fi

        # Опція: Робочий стіл
        if echo "$CHOICES" | grep -qw "desktop"; then
            mkdir -p "$DEFAULT_DESKTOP_DIR"
            DESKTOP_SHORTCUT="$DEFAULT_DESKTOP_DIR/cisbox.desktop"
            cp "$DESKTOP_TEMPLATE" "$DESKTOP_SHORTCUT"
            chmod +x "$DESKTOP_SHORTCUT"
            if command -v gio >/dev/null 2>&1; then
                gio set "$DESKTOP_SHORTCUT" metadata::trusted true 2>/dev/null || true
            fi
        fi

        # Створення деінсталятора
        cat << EOF_UNINSTALL > "$INSTALL_DIR/uninstall.sh"
#!/usr/bin/env bash
echo "Видалення CisBox..."
rm -f "$DEFAULT_BIN_DIR/cisbox"
rm -f "$HOME/.local/share/applications/cisbox.desktop"
rm -f "$DEFAULT_DESKTOP_DIR/cisbox.desktop"
rm -f "$HOME/.local/share/icons/hicolor/256x256/apps/cisbox.png"
rm -rf "$INSTALL_DIR"
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
fi
echo "CisBox успішно видалено."
EOF_UNINSTALL
        chmod +x "$INSTALL_DIR/uninstall.sh"

        echo "90"; echo "# Завершення інсталяції..."; sleep 0.2
        echo "100"; echo "# Готово!"
    ) | zenity --progress \
        --title="Встановлення $APP_NAME" \
        --text="Підготовка до встановлення..." \
        --percentage=0 \
        --auto-close 2>/dev/null

    # Перевірка dialout
    DIALOUT_NOTICE=""
    if echo "$CHOICES" | grep -qw "dialout"; then
        if ! id -nG "$USER" | grep -qw "dialout" && ! id -nG "$USER" | grep -qw "uucp"; then
            DIALOUT_NOTICE="\n\n<span color=\"#e67e22\"><b>Зверніть увагу на COM-порти:</b></span>\nВаш користувач ще не має прав доступу до консольного кабелю без sudo.\nЩоб додати права, виконайте у терміналі:\n<code>sudo usermod -aG dialout,uucp $USER</code>"
        fi
    fi

    zenity --info \
        --title="Успішно встановлено" \
        --width=450 \
        --ok-label="Завершити" \
        --text="<big><b>✔ $APP_NAME успішно встановлено!</b></big>\n\n• Каталог програми: <b>$INSTALL_DIR</b>\n• Запуск у терміналі: <b>cisbox</b>$DIALOUT_NOTICE" 2>/dev/null

    if echo "$CHOICES" | grep -qw "launch"; then
        nohup "$INSTALL_DIR/CiscoConfigDeployer" >/dev/null 2>&1 &
    fi

    exit 0
fi

# ------------------------------------------------------------------------------
# CLI / TUI MODE
# ------------------------------------------------------------------------------
GREEN='\033[0;32m'
BLUE='\033[0;34m'
YELLOW='\033[1;33m'
CYAN='\033[0;36m'
NC='\033[0m'

echo -e "${CYAN}================================================================================${NC}"
echo -e "${CYAN}                    ⚡ CisBox — Встановлення програми                          ${NC}"
echo -e "${CYAN}================================================================================${NC}"

echo -e "\n${BLUE}Каталог для встановлення:${NC} [$DEFAULT_INSTALL_DIR]"
read -r -p "Введіть каталог або натисніть Enter для типового: " USER_DIR
INSTALL_DIR="${USER_DIR:-$DEFAULT_INSTALL_DIR}"

read -r -p "Створити ярлик на Робочому столі ($DEFAULT_DESKTOP_DIR)? [Y/n]: " OPT_DESKTOP
OPT_DESKTOP=${OPT_DESKTOP:-Y}

read -r -p "Додати до головного меню додатків? [Y/n]: " OPT_MENU
OPT_MENU=${OPT_MENU:-Y}

read -r -p "Створити команду 'cisbox' у терміналі (~/.local/bin)? [Y/n]: " OPT_PATH
OPT_PATH=${OPT_PATH:-Y}

read -r -p "Запустити CisBox після завершення? [Y/n]: " OPT_LAUNCH
OPT_LAUNCH=${OPT_LAUNCH:-Y}

echo -e "\n${BLUE}▶ Розпакування файлів програми...${NC}"
mkdir -p "$INSTALL_DIR"
mkdir -p "$DEFAULT_BIN_DIR"
mkdir -p "$HOME/.local/share/applications"
mkdir -p "$HOME/.local/share/icons/hicolor/256x256/apps"

extract_payload "$INSTALL_DIR"
chmod +x "$INSTALL_DIR/CiscoConfigDeployer"

if [ -f "$INSTALL_DIR/assets/icon.png" ]; then
    cp "$INSTALL_DIR/assets/icon.png" "$HOME/.local/share/icons/hicolor/256x256/apps/cisbox.png"
    ICON_PATH="$HOME/.local/share/icons/hicolor/256x256/apps/cisbox.png"
else
    ICON_PATH="utilities-terminal"
fi

LAUNCHER="$DEFAULT_BIN_DIR/cisbox"
cat << EOF_LAUNCHER > "$LAUNCHER"
#!/usr/bin/env bash
exec "$INSTALL_DIR/CiscoConfigDeployer" "\$@"
EOF_LAUNCHER
chmod +x "$LAUNCHER"

DESKTOP_TEMPLATE="$INSTALL_DIR/cisbox.desktop"
cat << EOF_DESKTOP > "$DESKTOP_TEMPLATE"
[Desktop Entry]
Version=1.0
Type=Application
Name=CisBox
GenericName=Налаштування Cisco
Comment=CisBox — зручне налаштування та моніторинг пристроїв Cisco
Exec=$LAUNCHER
Icon=$ICON_PATH
Terminal=false
Categories=Network;Development;System;
StartupNotify=true
StartupWMClass=CiscoConfigDeployer
Keywords=cisco;terminal;putty;ssh;serial;console;provisioning;winbox;
EOF_DESKTOP
chmod 644 "$DESKTOP_TEMPLATE"

if [[ "$OPT_MENU" =~ ^[Yy]$ ]]; then
    cp "$DESKTOP_TEMPLATE" "$HOME/.local/share/applications/cisbox.desktop"
    if command -v update-desktop-database >/dev/null 2>&1; then
        update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
    fi
    echo -e "${GREEN}✔ Додано до меню додатків${NC}"
fi

if [[ "$OPT_DESKTOP" =~ ^[Yy]$ ]]; then
    mkdir -p "$DEFAULT_DESKTOP_DIR"
    DESKTOP_SHORTCUT="$DEFAULT_DESKTOP_DIR/cisbox.desktop"
    cp "$DESKTOP_TEMPLATE" "$DESKTOP_SHORTCUT"
    chmod +x "$DESKTOP_SHORTCUT"
    if command -v gio >/dev/null 2>&1; then
        gio set "$DESKTOP_SHORTCUT" metadata::trusted true 2>/dev/null || true
    fi
    echo -e "${GREEN}✔ Створено ярлик на Робочому столі: $DESKTOP_SHORTCUT${NC}"
fi

cat << EOF_UNINSTALL > "$INSTALL_DIR/uninstall.sh"
#!/usr/bin/env bash
echo "Видалення CisBox..."
rm -f "$DEFAULT_BIN_DIR/cisbox"
rm -f "$HOME/.local/share/applications/cisbox.desktop"
rm -f "$DEFAULT_DESKTOP_DIR/cisbox.desktop"
rm -f "$HOME/.local/share/icons/hicolor/256x256/apps/cisbox.png"
rm -rf "$INSTALL_DIR"
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$HOME/.local/share/applications" 2>/dev/null || true
fi
echo "CisBox успішно видалено."
EOF_UNINSTALL
chmod +x "$INSTALL_DIR/uninstall.sh"

echo -e "\n${GREEN}✔ Встановлення успішно завершено!${NC}"
echo -e "  • Каталог: $INSTALL_DIR"
echo -e "  • Видалення: $INSTALL_DIR/uninstall.sh"

if [[ "$OPT_LAUNCH" =~ ^[Yy]$ ]]; then
    echo -e "\n${GREEN}🚀 Запуск CisBox...${NC}"
    nohup "$INSTALL_DIR/CiscoConfigDeployer" >/dev/null 2>&1 &
fi

exit 0

__PAYLOAD_START_BELOW__
