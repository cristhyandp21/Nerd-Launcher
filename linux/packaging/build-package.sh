#!/usr/bin/env bash
# Gera o pacote Linux (tar.gz self-contained). Roda dentro do container do SDK .NET 10
# (ver docker/build.sh) ou em qualquer máquina com o SDK .NET 10 instalado.
set -euo pipefail
cd "$(dirname "$0")/.."
VERSION="0.33.5-linux.3"
NAME="nerd-launcher-$VERSION-linux-x64"
OUT="${OUT:-$PWD/artifacts}"
rm -rf "$OUT/$NAME" "$OUT/$NAME.tar.gz"
mkdir -p "$OUT"

echo "==> Testes automatizados (xUnit)"
dotnet test tests/NerdLauncher.Core.Tests -c Release

echo "==> Publicando self-contained linux-x64"
dotnet publish src/NerdLauncher.Linux -c Release -r linux-x64 --self-contained true -o "$OUT/$NAME/app"

# O provedor de tracing LTTng é opcional (só é carregado se liblttng-ust existir); removido para não deixar dependência ausente.
rm -f "$OUT/$NAME/app/libcoreclrtraceptprovider.so"

echo "==> Montando pacote"
install -m 755 packaging/nerd-launcher.sh "$OUT/$NAME/nerd-launcher"
install -m 755 packaging/install.sh "$OUT/$NAME/install.sh"
install -m 755 packaging/uninstall.sh "$OUT/$NAME/uninstall.sh"
install -m 644 packaging/nerd-launcher.desktop "$OUT/$NAME/nerd-launcher.desktop"
install -m 644 ../rabbit.png "$OUT/$NAME/nerd-launcher.png"
install -m 644 ../LICENSE "$OUT/$NAME/LICENSE"
install -m 644 packaging/LEIAME.txt "$OUT/$NAME/LEIAME.txt"
tar -C "$OUT" -czf "$OUT/$NAME.tar.gz" "$NAME"
(cd "$OUT" && sha256sum "$NAME.tar.gz" > "$NAME.tar.gz.sha256")
echo "==> Pronto: $OUT/$NAME.tar.gz"
