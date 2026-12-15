#!/usr/bin/env bash
# Testes da importação de outros launchers (CurseForge App / Modrinth App) no pacote, dentro da distro informada:
#   autotestes de importação, fixtures realistas, importação pela linha de comando, prova de origem intacta
#   (SHA-256 antes/depois), "só mundos" e screenshot da tela de importação no Xvfb.
# Uso: bash linux/docker/import-test.sh ubuntu:22.04 <pacote.tar.gz> <pasta-de-saída>
set -euo pipefail
IMAGE="$1"; PKG="$(readlink -f "$2")"; OUTDIR="$(readlink -f "$3")"
TAG="$(echo "$IMAGE" | tr ':/' '__')"
mkdir -p "$OUTDIR"
docker run --rm -v "$PKG":/pkg.tar.gz:ro -v "$OUTDIR":/out -v "$(dirname "$(readlink -f "$0")")/in-container-import.sh":/import.sh:ro \
  -e TAG="$TAG" "$IMAGE" bash /import.sh 2>&1 | tee "$OUTDIR/import-$TAG.log"
