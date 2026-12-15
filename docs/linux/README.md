# Nerd Launcher — edição Linux (prévia)

Versão Linux do Nerd Launcher, feita em **.NET 10 LTS + Avalonia 12**, distribuída como pacote **self-contained**
(`tar.gz`) que roda em qualquer distro x86-64 com **glibc 2.27 ou mais nova** — Ubuntu 18.04+, Debian 10+, Fedora 28+,
Mint, Pop!_OS, openSUSE Leap 15+, RHEL/Alma/Rocky 8+. As decisões técnicas e o motivo de cada escolha estão em
[DECISOES.md](DECISOES.md) e os resultados dos testes em [TESTES.md](TESTES.md).

O código fica em `linux/` e **não altera** o build do Windows (`build.ps1` compila uma lista fixa de arquivos da raiz).

## O que já funciona

- Interface (Avalonia) com lista de instâncias, criar/editar/remover, abrir pasta, conta, Java e registro do jogo.
- Instâncias isoladas em `~/.local/share/RN Team/Nerd Launcher/instances/<versão>/<id>` (passadas ao jogo como `--gameDir`),
  registradas no `profiles.json` **com o mesmo formato do Windows**.
- Download e verificação (SHA-1) do Minecraft Vanilla (releases 1.12.2 até 26.x), bibliotecas com regras `linux`,
  natives Linux (`.so`), assets e configuração de log.
- Java oficial da Mojang para Linux baixado e verificado automaticamente (8, 17, 21 ou 25, conforme a versão do jogo);
  ou um Java do sistema (botão **Detectar Java do sistema**).
- Loaders **Fabric**, **Quilt**, **Forge 1.20.1** (47.x) e **NeoForge 1.21.1** (21.1.x) — as mesmas versões de Forge/NeoForge do Windows.
  O Forge/NeoForge é instalado pelo instalador oficial (verificado por SHA-1) numa pasta própria, sem abrir janela (ver ADR-025 a 030).
- Conta **offline** e conta **Microsoft** (o navegador padrão abre o login; o retorno volta para `http://localhost`).
- Sessão Microsoft cifrada (AES-256-GCM, arquivos 0600), instância única (`flock`), cache de metadados selado.
- Mudar a versão de uma instância **move a pasta junto** (os mundos não ficam presos na versão antiga) e remover uma instância
  manda a pasta para `lixeira/` em vez de deixá-la órfã.
- **Importar de outro launcher** (CurseForge App e Modrinth App): escolha a pasta (ou clique num atalho encontrado) e o launcher
  **copia** mods, configs, defaultconfigs, kubejs, scripts, datapacks, mundos, resourcepacks, shaderpacks, `options.txt` e `servers.dat`
  para uma instância nova e isolada — a origem nunca é alterada. Também tem **Importar só mundos…** para uma instância existente.
  Detalhes em [Importar de outro launcher](#importar-de-outro-launcher).
- Modo texto para diagnóstico: `--self-test`, `--paths`, `--prepare <versão> [--loader fabric|quilt|forge|neoforge] [--launch]`, `--prepare --instance <id>`,
  `--import <pasta>`, `--import-worlds`, `--import-self-test`.

## O que ainda não funciona (fica para os próximos PRs)

- Forge em outras versões além da 1.20.1 e NeoForge além da 1.21.1 (mesma regra do Windows; ver ADR-025).
- Catálogo **CurseForge/Modrinth**, modpacks, gerenciador de mods, backup/restauração de packs, skins, servidores em destaque,
  portal de notícias e várias contas — tudo isso existe só na edição Windows por enquanto.
- Atualização automática assinada (ver ADR-013), AppImage/Flatpak, ARM64 e Alpine (musl).

---

## Testar no Ubuntu (passo a passo)

Rode **um comando por vez**, no Terminal, a partir da pasta onde você quer baixar o código.

### Opção A — compilar com Docker (não instala .NET na máquina)

1. Instale o Docker (se ainda não tiver):

   ```bash
   sudo apt install -y docker.io git
   ```

2. Baixe o código:

   ```bash
   git clone -b feature/versao-linux https://github.com/Michel1412/Nerd-Launcher.git
   ```

   É a branch do PR #2 (edição Linux + importação + Forge/NeoForge). Depois que o PR for aceito, use
   `git clone https://github.com/cristhyandp21/Nerd-Launcher.git`.

3. Entre na pasta:

   ```bash
   cd Nerd-Launcher
   ```

4. Compile, rode os testes e gere o pacote (leva alguns minutos na primeira vez):

   ```bash
   sudo bash linux/docker/build.sh
   ```

   O pacote fica em `linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz`.

### Opção B — compilar com o SDK .NET 10

1. Instale o SDK (no Ubuntu 24.04 ou mais novo o pacote está no repositório oficial):

   ```bash
   sudo apt install -y dotnet-sdk-10.0
   ```

   No Ubuntu 22.04, adicione antes o PPA da Canonical (`sudo add-apt-repository ppa:dotnet/backports`) ou use o script oficial:
   https://learn.microsoft.com/dotnet/core/install/linux-scripted-manual

2. Gere o pacote (dentro da pasta `Nerd-Launcher`):

   ```bash
   bash linux/packaging/build-package.sh
   ```

### Rodar

1. Extraia o pacote:

   ```bash
   tar -xzf linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz -C ~
   ```

2. (Opcional) Confira o núcleo — não precisa de internet:

   ```bash
   ~/nerd-launcher-0.33.5-linux.3-linux-x64/nerd-launcher --self-test
   ```

3. Abra o launcher:

   ```bash
   ~/nerd-launcher-0.33.5-linux.3-linux-x64/nerd-launcher
   ```

4. (Opcional) Instale no menu de aplicativos e no comando `nerd-launcher` (só para o seu usuário, sem sudo):

   ```bash
   ~/nerd-launcher-0.33.5-linux.3-linux-x64/install.sh
   ```

Para remover: `~/.local/opt/nerd-launcher/uninstall.sh` (seus mundos e instâncias continuam em `~/.local/share/RN Team/Nerd Launcher`).

### Roteiro de teste sugerido

1. **Nova** → nome "Vanilla", versão 1.21.1, loader Vanilla → **Salvar** → **JOGAR** (modo Offline com seu apelido).
   Na primeira vez ele baixa ~700 MB (jogo, assets e Java 21).
2. **Nova** → "Fabric", 1.21.1, Fabric (versão mais recente) → **JOGAR**. Coloque um mod Fabric em **Abrir pasta → mods**.
3. **Nova** → "Forge", **1.20.1**, Forge (versão mais recente) → **JOGAR**. Na 1ª vez o launcher baixa o instalador oficial e roda
   os processadores (uns 30 s a 2 min, o Registro mostra o tempo). Repita com **NeoForge** na **1.21.1**.
4. Conta **Microsoft** → **Entrar com Microsoft** → faça o login no navegador → volte e jogue num servidor online.
5. **Editar** uma instância e troque a versão: a pasta (mundos) deve ir junto.
6. **Importar de outro launcher** → clique no atalho **Modrinth App** (se você usa o Modrinth App no Ubuntu) ou em **Escolher pasta…**
   e aponte para a pasta `Instances` do CurseForge (ex.: o disco do Windows montado em `/media/<você>/<disco>/CurseForge/Instances`)
   → marque as instâncias → **Importar**. Depois **JOGAR** numa instância importada (Fabric, Quilt, Forge 1.20.1 ou NeoForge 1.21.1).

Se der erro, o quadro **Registro** mostra a mensagem. O comando de lançamento completo também aparece lá (com o token escondido).

### Importar de outro launcher

Botão **Importar de outro launcher** (embaixo da lista de instâncias):

| De onde | Pasta que pode ser escolhida | Como o launcher reconhece |
|---|---|---|
| CurseForge App | a instância, a raiz (`CurseForge`, `curseforge/minecraft`) ou a pasta `Instances` | `minecraftinstance.json` (`gameVersion`, `baseModLoader`); se faltar, `manifest.json` (exportações: copia só `overrides`) |
| Modrinth App atual | a raiz (`~/.local/share/ModrinthApp`), a pasta `profiles` ou um perfil | `app.db` (SQLite, lido só para leitura, inclusive com o app aberto) |
| Modrinth App antigo (≤ 0.7) | `~/.config/com.modrinth.theseus` ou um perfil | `profile.json` |

O CurseForge não tem app oficial para Linux, mas a pasta pode vir de um disco do Windows montado, do Wine ou de uma cópia —
qualquer pasta serve. Os atalhos aparecem sozinhos quando o launcher encontra as pastas padrão (Modrinth App nativo/Flatpak,
CurseForge na pasta pessoal, no Wine ou em discos montados em `/media`, `/run/media` e `/mnt`).

- **Copiado:** tudo da instância, incluindo `mods`, `config`, `defaultconfigs`, `kubejs`, `scripts`, `datapacks`, `saves`, `resourcepacks`,
  `shaderpacks`, `options.txt`, `servers.dat` e pastas de mods (mapas do JourneyMap/Xaero etc.).
- **Fica de fora:** `logs`, `crash-reports`, `natives`, `downloads`, caches, `.mixin.out`, `session.lock` e os metadados do outro launcher.
- **Nunca muda a origem:** os arquivos são só lidos (provado por SHA-256 nos testes).
- **Incompatíveis** aparecem desmarcados e travados com o motivo (ex.: Forge fora da 1.20.1). **Forge 1.20.1 / NeoForge 1.21.1** vêm
  marcados e rodam no Linux.
- Nomes repetidos viram "Nome (2)"; pastas `Mods`/`Config` vindas do Windows viram `mods`/`config`; links simbólicos para fora da
  pasta escolhida são ignorados e listados no Registro.

Pelo terminal (útil para testar):

```bash
nerd-launcher --import "/media/$USER/Dados/CurseForge/Instances" --dry-run   # só lista
nerd-launcher --import ~/.local/share/ModrinthApp                            # importa as que rodam no Linux
nerd-launcher --import-worlds ~/Downloads/saves --instance <id>              # só mundos
nerd-launcher --import-self-test                                             # 13 testes da importação, sem internet
```

### Dependências de sistema

Num Ubuntu desktop normal já está tudo instalado. Em instalações mínimas:

```bash
sudo apt install -y libx11-6 libice6 libsm6 libfontconfig1 xdg-utils libgl1 libgl1-mesa-dri
```

Fedora: `sudo dnf install libX11 libICE libSM fontconfig xdg-utils mesa-dri-drivers`.

---

## Para desenvolvedores

```
linux/
  NerdLauncher.Linux.slnx
  src/NerdLauncher.Core/     núcleo sem UI (portado do código Windows)
    Platform/                pastas XDG, LocalProtector (substitui DPAPI), lock de instância única
    IO/                      SafePath portátil, JSON defensivo
    Net/                     HttpClient com lista de hosts, cache selado
    Game/                    versões, instalador Vanilla, Java Mojang Linux, Fabric/Quilt, Forge/NeoForge (ForgeLoaders), plano de lançamento
    Auth/                    login Microsoft (PKCE + localhost) e sessão cifrada
    Profiles/                profiles.json (mesmo formato do Windows)
    Import/                  importação de CurseForge/Modrinth (LauncherImport), leitor SQLite gerenciado (SqliteReader),
                             fixtures no formato real e autotestes da importação
    SelfTest.cs              autotestes (também via --self-test)
  src/NerdLauncher.Linux/    interface Avalonia (MainWindow, InstanceDialog, ImportWindow) + modo texto (Program.cs)
  tests/NerdLauncher.Core.Tests/  xUnit (autotestes + teste de rede opcional)
  packaging/                 build-package.sh, install.sh, uninstall.sh, .desktop
  docker/                    build.sh, smoke-test.sh, game-launch-test.sh, import-test.sh, import-prepare-test.sh
docs/linux/                  este README e DECISOES.md
```

Comandos úteis (com SDK .NET 10):

```bash
dotnet test linux/tests/NerdLauncher.Core.Tests                         # autotestes
NERD_NETWORK_TESTS=1 dotnet test linux/tests/NerdLauncher.Core.Tests    # + download real do 1.21.1/Fabric/Java e instalação real do Forge 1.20.1/NeoForge 1.21.1
dotnet run --project linux/src/NerdLauncher.Linux                       # abre a interface
```

Testes em containers (precisa de Docker; nada roda fora deles):

```bash
bash linux/docker/build.sh
bash linux/docker/smoke-test.sh ubuntu:24.04 linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz /tmp/nerd-smoke
bash linux/docker/game-launch-test.sh linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz /tmp/nerd-game 1.21.1 fabric
bash linux/docker/game-launch-test.sh linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz /tmp/nerd-game 1.20.1 forge
bash linux/docker/game-launch-test.sh linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz /tmp/nerd-game 1.21.1 neoforge
bash linux/docker/import-test.sh fedora:41 linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz /tmp/nerd-import
bash linux/docker/import-prepare-test.sh linux/artifacts/nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz /tmp/nerd-import
```

Variável `NERD_LAUNCHER_HOME=/alguma/pasta` isola dados e configuração (útil para testar sem mexer nas suas instâncias).
