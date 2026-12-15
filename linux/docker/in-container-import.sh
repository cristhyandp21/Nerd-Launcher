#!/usr/bin/env bash
# Executado DENTRO do container (ver import-test.sh).
set -euo pipefail
echo "### Distro: $(. /etc/os-release; echo "$PRETTY_NAME")"
if command -v apt-get >/dev/null; then
  export DEBIAN_FRONTEND=noninteractive
  apt-get update -qq >/dev/null
  apt-get install -y -qq --no-install-recommends libx11-6 libice6 libsm6 libfontconfig1 ca-certificates xdg-utils \
    xvfb x11-utils imagemagick binutils >/dev/null
elif command -v dnf >/dev/null; then
  dnf install -y -q libX11 libICE libSM fontconfig ca-certificates xdg-utils xorg-x11-server-Xvfb xdpyinfo ImageMagick binutils findutils procps-ng diffutils >/dev/null
fi
mkdir -p /opt && tar -xzf /pkg.tar.gz -C /opt
APP="$(ls -d /opt/nerd-launcher-*-linux-x64)"
NL="$APP/nerd-launcher"
echo "### Versão: $("$NL" --version)"
echo "### Bibliotecas SQLite nativas no pacote (esperado: nenhuma): $(ls "$APP"/app | grep -ci sqlite || true)"

echo "### Autotestes de importação (--import-self-test):"
"$NL" --import-self-test

# Usuário de teste com o Modrinth App na pasta padrão do Linux (~/.local/share/ModrinthApp).
export HOME=/tmp/home NERD_LAUNCHER_HOME=/tmp/nh
mkdir -p "$HOME/.local/share"
"$NL" --make-import-fixtures /tmp/fx
cp -a /tmp/fx/ModrinthApp "$HOME/.local/share/ModrinthApp"
FO="$HOME/.local/share/ModrinthApp/profiles/Fabulously Optimized"
echo "segredo fora da origem" > /tmp/fora.txt
ln -s sodium-fabric-0.6.0+mc1.21.1.jar "$FO/mods/link-interno.jar"
ln -s /tmp/fora.txt "$FO/config/segredo-fora.txt"
ln -s "$FO/saves" "$FO/saves-atalho"

snapshot() { (cd "$1" && find . -printf '%y %p %l\n' | sort && find . -type f -print0 | sort -z | xargs -0 sha256sum && find . -type f -printf '%T@ %p\n' | sort); }
snapshot /tmp/fx > /tmp/antes-fx.txt
snapshot "$HOME/.local/share/ModrinthApp" > /tmp/antes-mr.txt

echo "### Atalhos encontrados (--import-shortcuts):"
"$NL" --import-shortcuts
echo "### Simulação na raiz do CurseForge (--dry-run):"
"$NL" --import /tmp/fx/CurseForge --dry-run | tee /tmp/dry.txt
grep -qE "\[ok\] +Modpack Forge 1\.20\.1" /tmp/dry.txt && echo "OK: Forge 1.20.1 vem marcado (roda no Linux)" || { echo "FALHA: Forge 1.20.1 não veio marcado"; exit 1; }
grep -qE "\[recusa\] +Pack Antigo 1\.19\.2" /tmp/dry.txt && echo "OK: Forge 1.19.2 continua recusado com motivo" || { echo "FALHA: Forge 1.19.2"; exit 1; }
echo "### Importando a pasta Instances do CurseForge:"
"$NL" --import /tmp/fx/CurseForge/Instances
echo "### Importando os perfis do Modrinth App (NeoForge 1.21.1 vem marcado):"
"$NL" --import "$HOME/.local/share/ModrinthApp/profiles"
echo "### Importando de novo uma instância só (nome duplicado):"
"$NL" --import "/tmp/fx/CurseForge/Instances/All the Fabric"
echo "### Modrinth antigo (app.db 2024 e profile.json):"
"$NL" --import /tmp/fx/ModrinthApp-2025
"$NL" --import /tmp/fx/com.modrinth.theseus

echo "### Verificações:"
P=/tmp/nh/data/profiles.json
COUNT=$(grep -o '"Id": "[a-f0-9]\{32\}"' "$P" | wc -l)
echo "instâncias no profiles.json: $COUNT"; [ "$COUNT" = 11 ]   # 10 até o linux.2 + o Forge 1.20.1, que agora entra sem --include-forge
grep -q '"Name": "All the Fabric (2)"' "$P" && echo "OK: nome duplicado virou 'All the Fabric (2)'"
grep -q '"Name": "Survival (2)"' "$P" && echo "OK: 'Survival' do Modrinth virou 'Survival (2)'"
FAB=""
for d in /tmp/nh/data/instances/1.21.1/*/; do
  if [ -f "$d/saves/Mundo Ação/region/r.0.0.mca" ] && [ -f "$d/mods/fabric-api-0.102.0+1.21.1.jar" ] && [ -f "$d/kubejs/server_scripts/receitas.js" ]; then FAB="$d"; break; fi
done
[ -n "$FAB" ] && echo "OK: mods, kubejs e mundo copiados em $FAB"
for item in logs crash-reports cache downloads natives .mixin.out minecraftinstance.json usercache.json modlist.html; do [ ! -e "$FAB/$item" ] || { echo "FALHA: $item copiado"; exit 1; }; done
echo "OK: logs, crash-reports, caches e metadados ficaram de fora"
MRI=""
for d in /tmp/nh/data/instances/1.21.1/*/; do if [ -e "$d/mods/link-interno.jar" ]; then MRI="$d"; break; fi; done
[ -f "$MRI/mods/link-interno.jar" ] && [ ! -L "$MRI/mods/link-interno.jar" ] && echo "OK: link interno virou arquivo comum"
[ ! -e "$MRI/config/segredo-fora.txt" ] && [ ! -e "$MRI/saves-atalho" ] && echo "OK: links para fora da origem e links de pasta não foram seguidos"
[ -z "$(find /tmp/nh/data/instances -type l)" ] && echo "OK: nenhum link simbólico no destino"
LONGF=$(find /tmp/nh/data/instances -name '*arquivo final.json' | head -1)
echo "OK: caminho longo copiado ($(printf '%s' "$LONGF" | wc -m) caracteres, $(printf '%s' "$LONGF" | wc -c) bytes)"
ID=$(grep -B6 '"Name": "Survival"' "$P" | grep -o '"Id": "[a-f0-9]\{32\}"' | head -1 | grep -o '[a-f0-9]\{32\}')
echo "### Importar só mundos para a instância $ID:"
"$NL" --import-worlds "/tmp/fx/CurseForge/Instances/All the Fabric/saves" --instance "$ID"
"$NL" --import-worlds "/tmp/fx/CurseForge/Instances/All the Fabric/saves/Mundo Ação" --instance "$ID"
ls "/tmp/nh/data/instances/1.21.1/$ID/saves"

snapshot /tmp/fx > /tmp/depois-fx.txt
snapshot "$HOME/.local/share/ModrinthApp" > /tmp/depois-mr.txt
if cmp -s /tmp/antes-fx.txt /tmp/depois-fx.txt && cmp -s /tmp/antes-mr.txt /tmp/depois-mr.txt; then
  echo "OK: ORIGEM INTACTA ($(grep -c '^[0-9a-f]\{64\} ' /tmp/antes-fx.txt) + $(grep -c '^[0-9a-f]\{64\} ' /tmp/antes-mr.txt) arquivos com SHA-256, datas e links iguais antes/depois)"
else
  echo "FALHA: a origem mudou"; diff /tmp/antes-fx.txt /tmp/depois-fx.txt | head; diff /tmp/antes-mr.txt /tmp/depois-mr.txt | head; exit 1
fi

echo "### Autotestes completos (--self-test):"
"$NL" --self-test | tail -1

echo "### Tela de importação no Xvfb:"
Xvfb :99 -screen 0 1280x800x24 -nolisten tcp >/tmp/xvfb.log 2>&1 &
export DISPLAY=:99
for i in $(seq 1 50); do xdpyinfo >/dev/null 2>&1 && break; sleep 0.2; done
shot() {
  local name="$1"; shift
  "$NL" "$@" >"/tmp/ui-$name.log" 2>&1 &
  local pid=$!
  sleep 14
  if kill -0 "$pid" 2>/dev/null; then
    import -window root "/out/importacao-$name-$TAG.png" && echo "Screenshot: importacao-$name-$TAG.png"
    kill "$pid"; wait "$pid" 2>/dev/null || true
  else
    echo "FALHA: a interface encerrou"; cat "/tmp/ui-$name.log"; exit 1
  fi
}
rm -rf /tmp/nh   # tela com profiles.json limpo
shot curseforge --import-ui /tmp/fx/CurseForge/Instances
shot modrinth --import-ui "$HOME/.local/share/ModrinthApp"
# Tela principal depois de importar (lista com as instâncias importadas e o botão "Importar de outro launcher").
"$NL" --import /tmp/fx/CurseForge/Instances >/dev/null
shot principal
echo "### IMPORT TEST OK ($TAG)"
