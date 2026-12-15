#!/bin/sh
# Remove o programa e o atalho. NÃO apaga instâncias/mundos (ficam em ~/.local/share/RN Team/Nerd Launcher).
set -eu
DATA="${XDG_DATA_HOME:-$HOME/.local/share}"
rm -rf "$HOME/.local/opt/nerd-launcher"
rm -f "$HOME/.local/bin/nerd-launcher" "$DATA/applications/nerd-launcher.desktop" "$DATA/icons/hicolor/256x256/apps/nerd-launcher.png"
echo "Nerd Launcher removido. Seus dados continuam em: $DATA/RN Team/Nerd Launcher"
