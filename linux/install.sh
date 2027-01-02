#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
if (( EUID == 0 )); then echo 'Запустите ./install.sh без sudo.' >&2; exit 1; fi
if [[ $(uname -m) != x86_64 ]]; then echo "Нужна система x86_64"; exit 1; fi
if [[ ${1:-} == --help ]]; then echo 'install.sh [--local|--setup]  --local без пакетов, --setup с установкой polkit'; exit 0; fi
case "${1:-}" in
  --local|--setup|"") ;;
  *) echo 'install.sh [--local|--setup]'; exit 2 ;;
esac
if [[ ${1:-} != --local ]] && { ! /usr/bin/python3 -I -c 'import tkinter, PyQt5.QtWidgets' 2>/dev/null || ! command -v pkexec >/dev/null; }; then
  auth=sudo
  command -v sudo >/dev/null || auth=pkexec
  if command -v apt-get >/dev/null; then
    "$auth" apt-get install python3 python3-tk python3-pyqt5 polkitd pkexec
  elif command -v pacman >/dev/null; then
    "$auth" pacman -S --needed python tk python-pyqt5 polkit
  elif command -v dnf >/dev/null; then
    "$auth" dnf install python3 python3-tkinter python3-qt5 polkit
  elif command -v zypper >/dev/null; then
    "$auth" zypper install python3-tk python3-qt5 polkit
  else
    echo 'Установите Python 3, Tk, PyQt5 и polkit через менеджер пакетов.'
  fi
fi
data="${XDG_DATA_HOME:-$HOME/.local/share}"
dest="$data/smart-zapret-host/3.1.0"
mkdir -p "$dest" "$data/applications" "$HOME/.local/bin"
if [[ ! "$dest" -ef . ]]; then
  cp score score.rs ciadpi catalog.json tune.py tune_ui.py BYEDPI-LICENSE smart-zapret-host main.py helper.py nettools.py profiles.py updater.py core.py tray.py ui.py session.py README.md install.sh "$dest/"
fi
chmod 755 "$dest"/{score,ciadpi,smart-zapret-host,install.sh}
cat > "$HOME/.local/bin/smart-zapret-host.tmp.$$" <<EOF
#!/usr/bin/env bash
exec $(printf '%q' "$dest/smart-zapret-host") "\$@"
EOF
chmod 755 "$HOME/.local/bin/smart-zapret-host.tmp.$$"
mv -f "$HOME/.local/bin/smart-zapret-host.tmp.$$" "$HOME/.local/bin/smart-zapret-host"
cat > "$data/applications/smart-zapret-host.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Smart Zapret Host
Exec="$dest/smart-zapret-host" gui
Terminal=false
Categories=Network;Utility;
EOF
echo "Панель установлена в $dest"
if [[ ${1:-} == --setup ]]; then "$dest/smart-zapret-host" install-polkit; fi
