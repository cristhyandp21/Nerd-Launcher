#!/usr/bin/env bash
# Executado DENTRO do container (ver smoke-test.sh).
set -euo pipefail
echo "### Distro: $(. /etc/os-release; echo "$PRETTY_NAME")"
echo "### glibc: $(ldd --version | head -1)"
if command -v apt-get >/dev/null; then
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq >/dev/null
  # Dependências de execução (as mesmas que o README pede no Ubuntu) + ferramentas do teste (xvfb, imagemagick, binutils).
  apt-get install -y -qq --no-install-recommends libx11-6 libice6 libsm6 libfontconfig1 ca-certificates xdg-utils \
    xvfb x11-utils imagemagick binutils >/dev/null
elif command -v dnf >/dev/null; then
  dnf install -y -q libX11 libICE libSM fontconfig ca-certificates xdg-utils xorg-x11-server-Xvfb xdpyinfo ImageMagick binutils findutils procps-ng >/dev/null
fi
mkdir -p /opt && tar -xzf /pkg.tar.gz -C /opt
APP="$(ls -d /opt/nerd-launcher-*-linux-x64)"
echo "### Versão: $("$APP/nerd-launcher" --version)"
echo "### Autotestes:"
"$APP/nerd-launcher" --self-test
echo "### Bibliotecas nativas (ldd, procurando 'not found'):"
MISSING=0
for f in "$APP/app/nerd-launcher" "$APP"/app/*.so; do
  if ldd "$f" 2>&1 | grep -q "not found"; then echo "FALTANDO em $f:"; ldd "$f" | grep "not found"; MISSING=1; fi
done
[ "$MISSING" = 0 ] && echo "OK: todas as dependências resolvidas"
echo "### Maior versão de GLIBC exigida pelos binários nativos do pacote:"
for f in "$APP/app/nerd-launcher" "$APP"/app/*.so; do objdump -T "$f" 2>/dev/null | grep -o 'GLIBC_[0-9.]*' ; done | sort -uV | tail -1
echo "### Interface no Xvfb:"
export NERD_LAUNCHER_HOME=/tmp/nh
mkdir -p /tmp/nh/data
cat > /tmp/nh/data/profiles.json <<'JSON'
{"Nickname":"Chelzin","AccountMode":"offline","CloseBehavior":"ask","Java":"","Memory":4096,
 "LastPlayedInstanceId":"a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1",
 "Instances":[
  {"GameVersion":"1.21.1","Loader":"fabric","LoaderVersion":"0.16.14","Id":"a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1a1","Name":"Fabric 1.21.1","Memory":6144},
  {"GameVersion":"1.21.1","Loader":null,"LoaderVersion":null,"Id":"b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2b2","Name":"Vanilla 1.21.1","Memory":4096},
  {"GameVersion":"1.20.1","Loader":"forge","LoaderVersion":"47.4.10","Id":"c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3c3","Name":"Modpack Forge (do Windows)","Memory":8192}],
 "Servers":[]}
JSON
Xvfb :99 -screen 0 1280x800x24 -nolisten tcp >/tmp/xvfb.log 2>&1 &
export DISPLAY=:99
for i in $(seq 1 50); do xdpyinfo >/dev/null 2>&1 && break; sleep 0.2; done
"$APP/nerd-launcher" >/tmp/ui.log 2>&1 &
UI=$!
sleep 12
if kill -0 $UI 2>/dev/null; then
  echo "OK: interface em execução após 12 s (PID $UI)"
  import -window root "/out/ui-$TAG.png" && echo "Screenshot: ui-$TAG.png"
  # Segunda instância deve ser barrada pelo lock (flock) e abrir só o aviso.
  "$APP/nerd-launcher" >/tmp/ui2.log 2>&1 & UI2=$!; sleep 6
  import -window root "/out/ui-segunda-instancia-$TAG.png" || true
  kill $UI2 2>/dev/null || true
  kill $UI; wait $UI 2>/dev/null || true
else
  echo "FALHA: a interface encerrou"; cat /tmp/ui.log; exit 1
fi
echo "### SMOKE TEST OK ($TAG)"
