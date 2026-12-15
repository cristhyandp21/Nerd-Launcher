# Testes realizados — edição Linux

Todos os testes rodaram em containers Docker numa máquina Linux de desenvolvimento (Debian 13, Docker 26.1),
sem GitHub Actions. Data: 15/12/2026.

- **Pacote atual (edição Linux + importação + Forge/NeoForge):** `nerd-launcher-0.33.5-linux.3-linux-x64.tar.gz`
  (51 MiB, SHA-256 `6bf90b198b8134a481feb45fffdc5e94bc89d2e4f52d440aec606f34ffb511e0`) — seções 1, 2, 5 e 6.
- Pacote anterior, só com a importação: `nerd-launcher-0.33.5-linux.2-linux-x64.tar.gz`
  (51 MiB, SHA-256 `699841fcee9afa629e56e2d3ec912cdbf8cead0dd9943f235b0fdac1dbcc1287`).
- Pacote do PR da edição Linux: `nerd-launcher-0.33.5-linux.1-linux-x64.tar.gz`
  (52 MB, SHA-256 `953296bf6edfe8a6f61ee3220116c94d28881dc2341bf380aac7c7b157ab3534`) — seções 3 e 4.

## 1. Build + testes automatizados (`mcr.microsoft.com/dotnet/sdk:10.0`, SDK 10.0.405)

| Teste | Resultado |
|---|---|
| `dotnet test` — 14 autotestes do núcleo (agora com as checagens de Forge/NeoForge) + 13 da importação + 7 do leitor SQLite (contra o SQLite real) + gerador de fixtures + testes de rede | **38/38 aprovados** (linux.3) |
| Teste de rede (`NERD_NETWORK_TESTS=1`): baixa Minecraft 1.21.1 + Fabric + Java 21 oficial Linux e confere o classpath | **Aprovado** — classpath com `:`, natives `linux`, nenhum jar Windows/ARM |
| Teste de rede Forge/NeoForge (`NERD_NETWORK_TESTS=1`, pasta vazia): instala de verdade Forge 1.20.1-47.4.29 (Java 17) e NeoForge 21.1.268 (Java 21) pelo instalador oficial e confere o comando | **Aprovado** (22 s e 15 s) — `mainClass` BootstrapLauncher, todo jar do classpath e do `-p` existe, nenhum `;` nem `${` sobrando, `--launchTarget` presente, jar PATCHED gerado |

## 2. Mesmo pacote em 6 distros (`linux/docker/smoke-test.sh`)

| Imagem | glibc da distro | `--self-test` (linux.3: núcleo + importação) | Dependências nativas (`ldd`) | Interface no Xvfb | 2ª instância bloqueada |
|---|---|---|---|---|---|
| ubuntu:18.04 | 2.27 | 27/27 | todas resolvidas | abriu | sim |
| ubuntu:20.04 | 2.31 | 27/27 | todas resolvidas | abriu | sim |
| ubuntu:22.04 | 2.35 | 27/27 | todas resolvidas | abriu | sim |
| ubuntu:24.04 | 2.39 | 27/27 | todas resolvidas | abriu | sim |
| debian:12 | 2.36 | 27/27 | todas resolvidas | abriu | sim |
| fedora:41 | 2.40 | 27/27 | todas resolvidas | abriu | sim |

Maior versão de glibc exigida pelos binários do pacote (`objdump -T`): **GLIBC_2.27** — continua igual com a importação e com o Forge/NeoForge, porque o
`app.db` do Modrinth é lido por um leitor gerenciado, sem biblioteca SQLite nativa (ver ADR-019).

## 3. Lançamento real do jogo (`linux/docker/game-launch-test.sh`, ubuntu:22.04, Xvfb + Mesa llvmpipe)

`nerd-launcher --prepare 1.21.1 --loader fabric --launch` em modo offline:

- Java usado: runtime oficial Mojang `java-runtime-delta` (Java 21) baixado e verificado pelo launcher.
- Classpath: 65 entradas separadas por `:`.
- Log do jogo: `Loading Minecraft 1.21.1 with Fabric Loader 0.20.1`, `Setting user: NerdLinux`, `Backend library: LWJGL version 3.3.3`,
  texturas criadas e **menu principal renderizado** (screenshots aos 60 s e 120 s).
- Avisos esperados por estar num container sem áudio: narrador (`libflite`) indisponível e OpenAL sem dispositivo de som.
  Num Ubuntu desktop com som isso não acontece.

## 4. Instalação por usuário (ubuntu:24.04, usuário comum)

`install.sh` criou `~/.local/opt/nerd-launcher`, o link `~/.local/bin/nerd-launcher` e o atalho
`~/.local/share/applications/nerd-launcher.desktop`; `--version` e `--paths` funcionaram pelo link;
`uninstall.sh` removeu o programa e manteve os dados.

## 5. Importação de outros launchers (`linux/docker/import-test.sh`, pacote linux.3)

Fixtures no formato real geradas pelo próprio binário (`--make-import-fixtures`): 6 instâncias do CurseForge (Fabric com BOM,
Forge 1.20.1 com pastas `Mods`/`Config`/`Options.txt`, Forge 1.19.2 incompatível, Vanilla, exportação Quilt com `overrides`,
nome com acentos e caminho de 1.423 caracteres), Modrinth App atual (`app.db` 2026 + WAL não checkpointado, com o
Modrinth em `~/.local/share/ModrinthApp`), Modrinth 2024 (tabela `profiles`) e `profile.json` legado. No perfil do Modrinth foram criados
3 links simbólicos (arquivo interno, arquivo para `/tmp/fora.txt` e link de pasta).

| Imagem | `--import-self-test` | Importadas pela CLI | Ignorados ficaram de fora | Links seguros | Caminho longo | Só mundos | Origem intacta (SHA-256 + data + links) | Telas (Xvfb) |
|---|---|---|---|---|---|---|---|---|
| ubuntu:18.04 | 13/13 | 11 | sim | sim | 1.423 caracteres | sim | 194/194 arquivos iguais | 3 |
| ubuntu:20.04 | 13/13 | 11 | sim | sim | 1.423 caracteres | sim | 194/194 arquivos iguais | 3 |
| ubuntu:22.04 | 13/13 | 11 | sim | sim | 1.423 caracteres | sim | 194/194 arquivos iguais | 3 |
| ubuntu:24.04 | 13/13 | 11 | sim | sim | 1.423 caracteres | sim | 194/194 arquivos iguais | 3 |
| debian:12 | 13/13 | 11 | sim | sim | 1.423 caracteres | sim | 194/194 arquivos iguais | 3 |
| fedora:41 | 13/13 | 11 | sim | sim | 1.423 caracteres | sim | 194/194 arquivos iguais | 3 |

Detalhes conferidos em todas as distros:
- Detecção nas três formas de pasta (instância, raiz, `Instances`/`profiles`) e com `instances` em minúsculas; os três formatos do Modrinth.
- `Pack Antigo 1.19.2` recusado com o motivo; Forge 1.20.1 e NeoForge 1.21.1 aparecem como `[ok]` e são importados **marcados**, sem `--include-forge` (por isso 11 instâncias, eram 10 no linux.2);
  perfil sem registro no `app.db` recusado com o motivo.
- Nomes duplicados: `All the Fabric (2)` e `Survival (2)`. Atalho "Modrinth App" encontrado sozinho.
- `logs`, `crash-reports`, `cache`, `downloads`, `natives`, `.mixin.out`, `minecraftinstance.json`, `usercache.json`, `modlist.html` e `session.lock` não copiados;
  `mods`, `config`, `defaultconfigs`, `kubejs`, `scripts`, `datapacks`, `saves`, `resourcepacks`, `shaderpacks`, `options.txt`, `servers.dat` copiados com o mesmo conteúdo.
- Link de arquivo interno virou arquivo comum; link para fora e link de pasta pulados; nenhum link no destino.
- Telas: lista do CurseForge (Forge 1.20.1 marcado, "Importar 5 selecionadas"), lista do Modrinth (NeoForge marcado e motivo do perfil órfão) e janela principal com as instâncias importadas.

**Fabric importado + `--prepare`** (`linux/docker/import-prepare-test.sh`, ubuntu:22.04, com internet): importou "All the Fabric"
(Fabric 0.16.14 do `minecraftinstance.json`) e `--prepare --instance <id>` montou o lançamento: Java 21 oficial, classpath com 65
entradas, classe principal `KnotClient`, `fabric-loader-0.16.14` no classpath e `--gameDir` = pasta importada (com `mods` e `saves/Mundo Ação`).
Na mesma execução (pacote linux.3), "Modpack Forge 1.20.1" (Forge 47.3.0, pasta `Mods` vinda do Windows) foi importado e
`--prepare --instance <id>` montou o lançamento: Java 17 oficial, classpath com 82 entradas, `BootstrapLauncher`,
`--version 1.20.1-forge-47.3.0`, `--launchTarget forgeclient`, `--gameDir` = pasta importada e `Mods` gravado como `mods`.
O jogo não foi aberto com os mods das fixtures porque são `.jar` fictícios.

**Leitor do `app.db`** (`SqliteReaderTests`, xUnit): resultados idênticos ao SQLite real com páginas de 512, 1.024, 4.096 e 65.536 bytes,
com e sem WAL, 2.500 linhas (textos até 20 KB em páginas de overflow, UTF-8 com emoji, NULLs, BLOBs, inteiros de 1 a 8 bytes, REAL),
linhas apagadas e coluna adicionada por `ALTER TABLE`; banco corrompido gera erro tratado (o perfil aparece com o motivo).

## 6. Forge e NeoForge: lançamento real (`linux/docker/game-launch-test.sh`, pacote linux.3, ubuntu:22.04, Xvfb + Mesa llvmpipe)

`nerd-launcher --prepare <versão> --loader <forge|neoforge> --launch` em modo offline, pasta de dados vazia (baixa tudo do zero):

| | Forge 1.20.1 | NeoForge 1.21.1 |
|---|---|---|
| Versão do loader (a mais nova estável no Maven oficial) | 47.4.29 | 21.1.268 |
| Java | `java-runtime-gamma` (Java 17) oficial Mojang | `java-runtime-delta` (Java 21) oficial Mojang |
| Instalador oficial + processors | `Successfully installed client` (modo texto, sem janela) | `Successfully installed client` |
| Classpath | 82 entradas separadas por `:` | 93 entradas separadas por `:` |
| Log do jogo | `Launching target 'forgeclient'`, `Forge mod loading, version 47.4.29, for MC 1.20.1`, `Setting user: NerdLinux`, LWJGL 3.3.1 | `NeoForge mod loading, version 21.1.268, for MC 1.21.1`, `Setting user: NerdLinux`, LWJGL 3.3.3 |
| Resultado | **menu principal** com "Forge 47.4.29 · Minecraft 1.20.1 · 2 mods loaded" (capturas aos 90, 180 e 270 s) | **menu principal** com "NeoForge 21.1.268 (2 mods)" (capturas aos 90, 180 e 270 s) |

- A 1ª execução do NeoForge (sem `onboardAccessibility:false`) parou na tela "Welcome to Minecraft" de acessibilidade, que fica na frente do
  menu; por isso o teste grava essa opção antes de abrir o jogo (ADR-033).
- Uma tentativa recebeu `HTTP 502` do `maven.neoforged.net` (instabilidade do servidor deles, ao listar versões); repetida em seguida, passou.
- Avisos esperados por estar num container sem áudio: narrador (`libflite`) indisponível e OpenAL sem dispositivo de som.

## O que não foi testado aqui

- Login Microsoft de ponta a ponta (precisa de navegador e de uma conta real) — o fluxo é o mesmo do Windows; a validação do retorno tem autoteste.
- Wayland nativo, placas de vídeo reais e áudio — dependem do Ubuntu do usuário.
- Modpacks Forge/NeoForge **reais** com muitos mods (o lançamento real foi feito só com o loader, sem mods de terceiros).
- Importação de instâncias **reais** do CurseForge/Modrinth do usuário (as fixtures seguem os formatos reais, mas modpacks grandes de vários GB
  só serão medidos no Ubuntu do usuário). O seletor de pastas nativo depende do portal do desktop (GNOME/KDE); no Xvfb a pasta foi passada por `--import-ui`.
