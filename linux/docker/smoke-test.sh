#!/usr/bin/env bash
# Teste de fumaça do pacote dentro de um container da distro informada:
#   1) --version e --self-test   2) bibliotecas nativas resolvidas (ldd)   3) GLIBC máxima exigida
#   4) abre a interface no Xvfb e tira um screenshot
# Uso: bash linux/docker/smoke-test.sh ubuntu:22.04 <pacote.tar.gz> <pasta-de-saída>
set -euo pipefail
IMAGE="$1"; PKG="$(readlink -f "$2")"; OUTDIR="$(readlink -f "$3")"
TAG="$(echo "$IMAGE" | tr ':/' '__')"
mkdir -p "$OUTDIR"
docker run --rm -v "$PKG":/pkg.tar.gz:ro -v "$OUTDIR":/out -v "$(dirname "$(readlink -f "$0")")/in-container-smoke.sh":/smoke.sh:ro \
  -e TAG="$TAG" "$IMAGE" bash /smoke.sh 2>&1 | tee "$OUTDIR/smoke-$TAG.log"
