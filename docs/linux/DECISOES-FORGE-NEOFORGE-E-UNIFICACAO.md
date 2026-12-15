# Decisões desta rodada: Forge/NeoForge no Linux e unificação dos PRs

Data: 15/12/2026 · Pedido do Michel: "para o PR 2 vc pode implementar o Forge e o NeoForge" e "pode subir tudo junto dai nesse mesmo PR".
Versão completa de cada decisão (contexto, alternativas e fator decisivo) em [DECISOES.md](DECISOES.md), ADR-025 a ADR-033.

## 1. Unificar #2 + #3 num PR só
- **Escolha:** a branch do #2 (`feature/versao-linux`) avançou por **fast-forward** até a ponta do #3 e recebeu os commits do Forge/NeoForge.
  O #3 foi fechado com um aviso; a branch dele continua lá.
- **Alternativas:** manter 3 PRs empilhados; rebase/squash; force-push.
- **Por quê:** é o pedido do Michel, e fast-forward não reescreve nenhum commit já publicado (sem force-push, a revisão feita continua valendo).

## 2. Quais versões de Forge/NeoForge
- **Escolha:** paridade com o Windows — **Forge 1.20.1 (47.x)** e **NeoForge 1.21.1 (21.1.x)**.
- **Alternativas:** todo Forge 1.17+ e todo NeoForge; só as versões mais novas.
- **Por quê:** o `profiles.json` é o mesmo nas duas edições. Uma instância Forge 1.21.4 criada no Linux não abriria no Windows.
  O código Linux é genérico; ampliar é uma linha (`Versions.LoaderGameSupported`), de preferência junto com o Windows.

## 3. Como os processors rodam
- **Escolha:** o **instalador oficial** em modo texto (`java -Djava.awt.headless=true -jar installer.jar --installClient <pasta>`),
  numa pasta-sandbox por versão, com o Java da Mojang para Linux.
- **Alternativas:** reimplementar os processors em C#; pedir ao usuário para rodar o instalador gráfico.
- **Por quê:** o instalador é a implementação de referência, em Java puro; ele já usa `:` como separador de classpath no Linux
  e é o mesmo caminho do Windows. Reimplementar ~10 processors por versão quebraria a cada mudança de formato.

## 4. Java do instalador e do jogo
- **Escolha:** o mesmo runtime Mojang da versão (Java 17 no 1.20.1, Java 21 no 1.21.1), sem variáveis `JAVA_TOOL_OPTIONS` e afins.
- **Alternativas:** Java do sistema; exigir OpenJDK instalado.
- **Por quê:** já é baixado e verificado pelo launcher, então não precisa de sudo, de Java no sistema nem de display.

## 5. Classpath e argumentos da JVM
- **Escolha:** montar a partir do `version.json` de dentro do instalador verificado:
  - `${library_directory}` vira a pasta de bibliotecas do loader;
  - `${classpath_separator}` vira `:`;
  - `${version_name}` vira a versão do Minecraft;
  - `-p`, `--add-modules` e `--add-opens` vêm do perfil, e o `mainClass` é sempre `BootstrapLauncher`.
  - Uma variável desconhecida gera erro.
- **Alternativas:** usar o JSON que o instalador grava na pasta; escrever os argumentos no código.
- **Por quê:** a fonte tem hash conferido, e falhar fechado impede que texto não validado chegue à JVM.

## 6. Onde ficam as bibliotecas
- **Escolha:** `loaders/<forge|neoforge>/<mc>/<versão>/`, compartilhada entre as instâncias da mesma versão. Mods, configs e mundos
  continuam isolados no `--gameDir` de cada instância.
- **Alternativas:** uma cópia por instância; misturar com `libraries/` do Vanilla.
- **Por quê:** é o mesmo layout do Windows e evita duplicar cerca de 150 MB por instância.

## 7. Verificação de hash
- **Escolha:**
  - o SHA-1 do instalador vem do Maven oficial por HTTPS e fica selado no TrustedCache, conferido no download e de novo antes de executar;
  - cada biblioteca é conferida pelo SHA-1 e pelo tamanho, só de hosts permitidos;
  - as saídas `PATCHED` e `MC_EXTRA` são conferidas (pelo `*_SHA` quando existe), e um recibo SHA-256 evita rodar o instalador de novo.
- **Alternativas:** confiar só no HTTPS; trocar por `.sha256`.
- **Por quê:** é a mesma cadeia do Windows e da Mojang. Somar o `.sha256` nas duas edições ficou como melhoria futura.

## 8. Importação
- **Escolha:** Forge 1.20.1 e NeoForge 1.21.1 importados agora vêm **marcados** e sem aviso. As outras versões continuam recusadas com o motivo.
  `--include-forge` segue aceito, mas não é mais necessário.
- **Por quê:** o aviso existia porque essas instâncias não rodavam no Linux; agora rodam.

## 9. Testes
- **Escolha:**
  - xUnit e autotestes offline (URLs, ids, `@zip`, expansão de argumentos, lista de versões, DTD recusada);
  - teste de rede que instala de verdade o Forge 1.20.1 e o NeoForge 1.21.1 e confere o comando;
  - lançamento real até o menu principal no Xvfb (com `onboardAccessibility:false` para a captura mostrar o menu);
  - a bateria completa nas 6 distros.
- **Por quê:** prova o mesmo `tar.gz` em todas as distros sem tocar no PC do Michel.
