#!/usr/bin/env bash
# Smart Zapret Host Linux one-shot installer:
# 1) Installs missing system dependencies (Python 3, Tk, polkit/pkexec)
# 2) Installs a scoped polkit rule for passwordless zapret2/zapret control
# 3) Installs the launcher and desktop shortcut for the current user
set -euo pipefail

APP_SRC="$(cd "$(dirname "$0")" && pwd)"
TARGET_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/smart-zapret-host/app"
BIN_DIR="$HOME/.local/bin"
DESKTOP_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/applications"
POLKIT_RULE="/etc/polkit-1/rules.d/50-smart-zapret-host.rules"

echo "==> Smart Zapret Host · установка для Linux"

SUDO=""
if [ "$(id -u)" -ne 0 ]; then
    if command -v sudo >/dev/null 2>&1; then
        SUDO="sudo"
    elif command -v pkexec >/dev/null 2>&1; then
        SUDO="pkexec"
    else
        echo "Ошибка: нужен sudo или pkexec для установки зависимостей и правила polkit." >&2
        exit 1
    fi
fi

echo "==> 1/3 Проверка и установка системных зависимостей..."
if command -v pacman >/dev/null 2>&1; then
    $SUDO pacman -S --needed --noconfirm python tk polkit nftables
elif command -v apt-get >/dev/null 2>&1; then
    $SUDO apt-get update -qq
    $SUDO apt-get install -y python3 python3-tk policykit-1 nftables || \
        $SUDO apt-get install -y python3 python3-tk polkitd pkexec nftables
elif command -v dnf >/dev/null 2>&1; then
    $SUDO dnf install -y python3 python3-tkinter polkit nftables
elif command -v zypper >/dev/null 2>&1; then
    $SUDO zypper --non-interactive install python3 python3-tk polkit nftables
else
    echo "Неизвестный пакетный менеджер — убедитесь, что установлены python3, tk и polkit."
fi

echo "==> 2/3 Настройка управления zapret2/zapret без пароля (polkit)..."
if [ -d /run/systemd/system ]; then
    TMP_RULE="$(mktemp)"
    trap 'rm -f "$TMP_RULE"' EXIT
    cat > "$TMP_RULE" <<'EOF'
// Smart Zapret Host: allow passwordless start/stop/restart for zapret services only.
polkit.addRule(function(action, subject) {
    if (action.id == "org.freedesktop.systemd1.manage-units" &&
        (action.lookup("unit") == "zapret2.service" || action.lookup("unit") == "zapret.service") &&
        (subject.isInGroup("wheel") || subject.isInGroup("sudo"))) {
        return polkit.Result.YES;
    }
});
EOF
    $SUDO install -D -m 644 "$TMP_RULE" "$POLKIT_RULE"
    echo "    Правило установлено: $POLKIT_RULE"
else
    echo "    systemd не обнаружен, шаг polkit пропущен."
fi

if [ -f /opt/zapret2/config ] && grep -q '^NFQWS2_ENABLE=0' /opt/zapret2/config; then
    echo "    Включаю NFQWS2_ENABLE=1 в /opt/zapret2/config..."
    $SUDO sed -i 's/^NFQWS2_ENABLE=0/NFQWS2_ENABLE=1/' /opt/zapret2/config
fi

echo "==> 3/3 Установка лаунчера и ярлыка..."
mkdir -p "$TARGET_DIR" "$BIN_DIR" "$DESKTOP_DIR"
for f in smart-zapret-host main.py core.py ui.py session.py README.md install.sh; do
    if [ -f "$APP_SRC/$f" ]; then
        cp -f "$APP_SRC/$f" "$TARGET_DIR/$f"
    fi
done
chmod 0755 "$TARGET_DIR/smart-zapret-host" "$TARGET_DIR/install.sh"
ln -sf "$TARGET_DIR/smart-zapret-host" "$BIN_DIR/smart-zapret-host"

cat > "$DESKTOP_DIR/smart-zapret-host.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Smart Zapret Host
Comment=Управление службами zapret2/zapret и Telegram WS Proxy
Exec=$TARGET_DIR/smart-zapret-host gui
Terminal=false
Categories=Network;Utility;
EOF

echo ""
echo "Готово! Теперь можно запускать Smart Zapret Host из меню приложений или командой:"
echo "  $BIN_DIR/smart-zapret-host"
