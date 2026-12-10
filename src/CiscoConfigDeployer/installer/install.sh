#!/usr/bin/env bash
set -e

# ==============================================================================
# CisBox — Інсталятор для Linux (Ubuntu, Debian, Fedora, Arch, Mint)
# ==============================================================================

RED='\033[0;31m'
GREEN='\033[0;32m'
BLUE='\033[0;34m'
YELLOW='\033[1;33m'
CYAN='\033[0;36m'
NC='\033[0m' # No Color

echo -e "${CYAN}================================================================================${NC}"
echo -e "${CYAN}                    ⚡ CisBox — Встановлення програми                          ${NC}"
echo -e "${CYAN}================================================================================${NC}"

# Визначення кореневої директорії скрипта
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

# Визначення режиму встановлення: PREFIX, root чи звичайний користувач
if [ -n "$PREFIX" ]; then
    INSTALL_DIR="$PREFIX/share/cisbox"
    BIN_DIR="$PREFIX/bin"
    DESKTOP_DIR="$PREFIX/share/applications"
    ICON_DIR="$PREFIX/share/icons/hicolor/256x256/apps"
    echo -e "${BLUE}▶ Режим встановлення:${NC} Користувацький каталог ($PREFIX)"
elif [ "$EUID" -eq 0 ]; then
    INSTALL_DIR="/opt/cisbox"
    BIN_DIR="/usr/local/bin"
    DESKTOP_DIR="/usr/share/applications"
    ICON_DIR="/usr/share/icons/hicolor/256x256/apps"
    echo -e "${BLUE}▶ Режим встановлення:${NC} Системний (для всіх користувачів)"
else
    INSTALL_DIR="$HOME/.local/share/cisbox"
    BIN_DIR="$HOME/.local/bin"
    DESKTOP_DIR="$HOME/.local/share/applications"
    ICON_DIR="$HOME/.local/share/icons/hicolor/256x256/apps"
    echo -e "${BLUE}▶ Режим встановлення:${NC} Користувацький ($HOME)"
fi

mkdir -p "$INSTALL_DIR"
mkdir -p "$BIN_DIR"
mkdir -p "$DESKTOP_DIR"
mkdir -p "$ICON_DIR"

# Перевірка наявності опублікованих файлів
PUBLISH_DIR="$PROJECT_ROOT/publish/cisbox-linux"
if [ ! -f "$PUBLISH_DIR/CiscoConfigDeployer" ]; then
    echo -e "${YELLOW}▶ Збірка релізу не знайдена. Запускаємо компіляцію release бінарників...${NC}"
    export DOTNET_CLI_HOME="$PROJECT_ROOT/../.dotnet"
    dotnet publish "$PROJECT_ROOT/CiscoConfigDeployer.csproj" -c Release --no-self-contained -o "$PUBLISH_DIR"
fi

echo -e "${BLUE}▶ Копіювання файлів програми в ${INSTALL_DIR}...${NC}"
cp -r "$PUBLISH_DIR"/* "$INSTALL_DIR/"
chmod +x "$INSTALL_DIR/CiscoConfigDeployer"

# Копіювання іконки
ICON_SOURCE="$PROJECT_ROOT/assets/icon.png"
if [ -f "$ICON_SOURCE" ]; then
    cp "$ICON_SOURCE" "$ICON_DIR/cisbox.png"
    ICON_PATH="$ICON_DIR/cisbox.png"
else
    ICON_PATH="utilities-terminal"
fi

# Створення виконуваного wrapper-скрипта в BIN_DIR
LAUNCHER="$BIN_DIR/cisbox"
cat << EOF > "$LAUNCHER"
#!/usr/bin/env bash
exec "$INSTALL_DIR/CiscoConfigDeployer" "\$@"
EOF
chmod +x "$LAUNCHER"

# Створення ярлика .desktop для системного меню
DESKTOP_FILE="$DESKTOP_DIR/cisbox.desktop"
cat << EOF > "$DESKTOP_FILE"
[Desktop Entry]
Version=1.0
Type=Application
Name=CisBox
GenericName=Налаштування Cisco
Comment=CisBox — зручне налаштування та термінал для пристроїв Cisco
Exec=$LAUNCHER
Icon=$ICON_PATH
Terminal=false
Categories=Network;Development;System;
StartupNotify=true
StartupWMClass=CiscoConfigDeployer
Keywords=cisco;terminal;putty;ssh;serial;console;provisioning;winbox;
EOF
chmod 644 "$DESKTOP_FILE"

# Оновлення бази даних додатків GNOME/KDE
if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database "$DESKTOP_DIR" 2>/dev/null || true
fi

echo -e "\n${GREEN}✔ CisBox успішно встановлено!${NC}"
echo -e "  • Виконуваний файл: ${CYAN}$LAUNCHER${NC}"
echo -e "  • Меню додатків:   ${CYAN}$DESKTOP_FILE${NC}"

# Перевірка прав на Serial-порти (/dev/ttyUSB*, /dev/ttyACM*)
CURRENT_USER="${SUDO_USER:-$USER}"
if [ -n "$CURRENT_USER" ] && [ "$CURRENT_USER" != "root" ]; then
    if ! id -nG "$CURRENT_USER" | grep -qw "dialout" && ! id -nG "$CURRENT_USER" | grep -qw "uucp"; then
        echo -e "\n${YELLOW}⚠ УВАГА: Доступ до консольного кабелю (COM/TTY):${NC}"
        echo -e "  Користувач '$CURRENT_USER' ще не входить до групи 'dialout' або 'uucp'."
        echo -e "  Щоб підключатися до консолі Cisco без sudo, виконайте команду:"
        echo -e "  ${CYAN}sudo usermod -aG dialout,uucp $CURRENT_USER${NC}"
        echo -e "  (після цього перезапустіть сесію або виконайте: su - $CURRENT_USER)"
    fi
fi

# Перевірка наявності BIN_DIR у PATH
if [[ ":$PATH:" != *":$BIN_DIR:"* ]]; then
    echo -e "\n${YELLOW}💡 Порада:${NC} Додайте $BIN_DIR до змінної PATH у вашому ~/.bashrc:"
    echo -e "  ${CYAN}export PATH=\"\$PATH:$BIN_DIR\"${NC}"
fi

echo -e "\n${GREEN}🚀 Запустити програму:${NC} ${CYAN}cisbox${NC} або через меню 'CisBox'\n"
