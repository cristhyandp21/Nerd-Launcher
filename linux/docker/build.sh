#!/usr/bin/env bash
# Compila, testa e empacota dentro do container oficial do SDK .NET 10 (nada é instalado na máquina).
# Uso (na raiz do repositório):  bash linux/docker/build.sh
set -euo pipefail
REPO="$(cd "$(dirname "$0")/../.." && pwd)"
docker run --rm -v "$REPO":/repo -e OUT=/repo/linux/artifacts -w /repo/linux \
  mcr.microsoft.com/dotnet/sdk:10.0 bash packaging/build-package.sh
