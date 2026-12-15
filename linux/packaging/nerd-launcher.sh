#!/bin/sh
# Inicia o Nerd Launcher a partir da pasta do pacote (funciona mesmo via link simbólico).
SELF="$(readlink -f "$0")"
DIR="$(dirname "$SELF")"
exec "$DIR/app/nerd-launcher" "$@"
