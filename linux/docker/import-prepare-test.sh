#!/usr/bin/env bash
# Importa as instâncias Fabric e Forge 1.20.1 das fixtures e valida que "--prepare --instance <id>" monta o lançamento com a pasta
# importada como --gameDir (baixa Minecraft 1.21.1 + Fabric, 1.20.1 + Forge 47.3.0 e os Java oficiais; precisa de internet).
# Uso: bash linux/docker/import-prepare-test.sh <pacote.tar.gz> <pasta-de-saída>   (CACHE=/pasta reaproveita downloads)
set -euo pipefail
PKG="$(readlink -f "$1")"; OUTDIR="$(readlink -f "$2")"
CACHE="$(printenv CACHE || echo "$OUTDIR/game-cache")"; mkdir -p "$OUTDIR" "$CACHE"
docker run --rm -v "$PKG":/pkg.tar.gz:ro -v "$CACHE":/nerdhome ubuntu:22.04 bash -c '
set -euo pipefail
export DEBIAN_FRONTEND=noninteractive
apt-get update -qq >/dev/null && apt-get install -y -qq --no-install-recommends ca-certificates libfontconfig1 >/dev/null
mkdir -p /opt && tar -xzf /pkg.tar.gz -C /opt
NL=$(ls -d /opt/nerd-launcher-*-linux-x64)/nerd-launcher
export NERD_LAUNCHER_HOME=/nerdhome
rm -f /nerdhome/data/profiles.json; rm -rf /nerdhome/data/instances
"$NL" --make-import-fixtures /tmp/fx >/dev/null
"$NL" --import "/tmp/fx/CurseForge/Instances/All the Fabric"
ID=$(grep -o "\"Id\": \"[a-f0-9]\{32\}\"" /nerdhome/data/profiles.json | head -1 | grep -o "[a-f0-9]\{32\}")
"$NL" --prepare --instance "$ID" --nick NerdLinux > /tmp/prep.log 2>&1 || { tail -20 /tmp/prep.log; exit 1; }
grep -E "^\[(instância|java|classpath|gameDir)\]" /tmp/prep.log
GAMEDIR=$(grep "^\[gameDir\]" /tmp/prep.log | cut -d" " -f2-)
[ "$GAMEDIR" = "/nerdhome/data/instances/1.21.1/$ID" ] && echo "OK: --gameDir é a pasta importada"
grep -q "net.fabricmc.loader.impl.launch.knot.KnotClient" /tmp/prep.log && echo "OK: classe principal do Fabric (KnotClient)"
grep -q "fabric-loader-0.16.14" /tmp/prep.log && echo "OK: Fabric Loader 0.16.14 do minecraftinstance.json no classpath"
ls "$GAMEDIR/mods" "$GAMEDIR/saves"
echo "### Forge 1.20.1 importado (pasta Mods do Windows vira mods):"
"$NL" --import "/tmp/fx/CurseForge/Instances/Modpack Forge 1.20.1" | tee /tmp/imp-forge.log
FID=$(grep -o "id [a-f0-9]\{32\}" /tmp/imp-forge.log | head -1 | cut -d" " -f2)
"$NL" --prepare --instance "$FID" --nick NerdLinux > /tmp/prep-forge.log 2>&1 || { tail -20 /tmp/prep-forge.log; exit 1; }
grep -E "^\[(instância|java|classpath|gameDir)\]" /tmp/prep-forge.log
FDIR=$(grep "^\[gameDir\]" /tmp/prep-forge.log | cut -d" " -f2-)
[ "$FDIR" = "/nerdhome/data/instances/1.20.1/$FID" ] && echo "OK: --gameDir é a pasta importada do Forge" || { echo "FALHA: gameDir do Forge"; exit 1; }
grep -q "cpw.mods.bootstraplauncher.BootstrapLauncher" /tmp/prep-forge.log && echo "OK: classe principal BootstrapLauncher" || { echo "FALHA: mainClass"; exit 1; }
grep -q -- "--version 1.20.1-forge-47.3.0" /tmp/prep-forge.log && echo "OK: Forge 47.3.0 do minecraftinstance.json" || { echo "FALHA: versão do Forge"; exit 1; }
grep -q -- "--launchTarget forgeclient" /tmp/prep-forge.log && echo "OK: argumentos de jogo do Forge" || { echo "FALHA: argumentos de jogo"; exit 1; }
[ -d "$FDIR/mods" ] && [ ! -e "$FDIR/Mods" ] && echo "OK: Mods do Windows virou mods"
echo "### PREPARE OK"
' 2>&1 | tee "$OUTDIR/import-prepare-ubuntu_22.04.log"
