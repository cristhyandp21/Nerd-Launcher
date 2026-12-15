#!/bin/sh
# Instala o Nerd Launcher só para o usuário atual (sem sudo):
#   programa  -> ~/.local/opt/nerd-launcher
#   comando   -> ~/.local/bin/nerd-launcher
#   atalho    -> ~/.local/share/applications/nerd-launcher.desktop
set -eu
SRC="$(dirname "$(readlink -f "$0")")"
DEST="$HOME/.local/opt/nerd-launcher"
DATA="${XDG_DATA_HOME:-$HOME/.local/share}"
mkdir -p "$HOME/.local/opt" "$HOME/.local/bin" "$DATA/applications" "$DATA/icons/hicolor/256x256/apps"
if [ "$SRC" != "$DEST" ]; then
  rm -rf "$DEST.new"
  cp -a "$SRC" "$DEST.new"
  rm -rf "$DEST"
  mv "$DEST.new" "$DEST"
fi
ln -sf "$DEST/nerd-launcher" "$HOME/.local/bin/nerd-launcher"
cp "$DEST/nerd-launcher.png" "$DATA/icons/hicolor/256x256/apps/nerd-launcher.png"
sed "s|@EXEC@|$DEST/nerd-launcher|" "$DEST/nerd-launcher.desktop" > "$DATA/applications/nerd-launcher.desktop"
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$DATA/applications" >/dev/null 2>&1 || true
echo "Nerd Launcher instalado em $DEST"
echo "Abra pelo menu de aplicativos ou rode: nerd-launcher"
