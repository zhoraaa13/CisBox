#!/usr/bin/env bash
set -e

# ==============================================================================
# CisBox — Скрипт пакування релізного архіву (tar.gz)
# ==============================================================================

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
DIST_DIR="$PROJECT_ROOT/dist"
BUNDLE_DIR="$DIST_DIR/cisbox-linux"
ARCHIVE_NAME="cisbox-linux.tar.gz"

echo "=== Збірка релізу CisBox ==="
export DOTNET_CLI_HOME="$PROJECT_ROOT/../.dotnet"
dotnet publish "$PROJECT_ROOT/CiscoConfigDeployer.csproj" -c Release --no-self-contained -o "$BUNDLE_DIR/bin"

echo "=== Копіювання інсталятора та ресурсів ==="
mkdir -p "$BUNDLE_DIR"
cp "$SCRIPT_DIR/install.sh" "$BUNDLE_DIR/"
cp "$SCRIPT_DIR/uninstall.sh" "$BUNDLE_DIR/"
chmod +x "$BUNDLE_DIR/install.sh" "$BUNDLE_DIR/uninstall.sh"

mkdir -p "$BUNDLE_DIR/assets"
cp "$PROJECT_ROOT/assets/icon.png" "$BUNDLE_DIR/assets/"

cat << 'EOF' > "$BUNDLE_DIR/README.txt"
================================================================================
                    ⚡ CisBox — WinBox for Cisco Systems
================================================================================

ВСТАНОВЛЕННЯ:
  Щоб встановити CisBox у систему (для поточного користувача):
    ./install.sh

  Для системного встановлення (для всіх користувачів):
    sudo ./install.sh

ЗАПУСК:
  Після встановлення запускайте командою:
    cisbox
  або знайдіть "CisBox" у системному меню додатків.

ВИДАЛЕННЯ:
  ./uninstall.sh (або sudo ./uninstall.sh)
================================================================================
EOF

echo "=== Створення архіву $ARCHIVE_NAME ==="
cd "$DIST_DIR"
tar -czf "$ARCHIVE_NAME" cisbox-linux/

echo "✔ Готово! Релізний архів створено:"
ls -lh "$DIST_DIR/$ARCHIVE_NAME"
