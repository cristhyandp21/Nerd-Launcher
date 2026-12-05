# Nerd Launcher 0.32.6 — Release preflight / revisão local

Data: 05/12/2026. Candidato local. Não é release publicada nem certificado de segurança.

## Alterações desde 0.32.5
- Forge/NeoForge: a verificação de todas as bibliotecas declaradas no install_profile.json (coordenada/caminho, SHA-1, tamanho e origem de download) foi antecipada para antes da execução do instalador. A verificação após a execução foi preservada. O hash do instalador é conferido novamente antes da execução. Os caminhos de installer.jar, installer.sha1, logs, arquivos Vanilla e perfis auxiliares passam pela validação de caminhos e links. Isso reduz o risco de reutilização de bibliotecas locais adulteradas antes da validação. Não constitui sandbox do processo Java; não garante que o código oficial não obtenha outros artefatos ou use dependências não declaradas.
- Atualizador interno: descoberta pela rota pública oficial /releases/latest (HEAD, sem seguir automaticamente o redirect), tag canônica do mesmo repositório, sem depender da quota da REST API. O manifesto autenticado RSA4096/SHA-256 fornece tamanho e hashes, e deve corresponder à versão consultada. Rejeição de release não assinada, downgrade, ZIP/EXE divergente e rollback preservados. Chave oficial permanece a mesma.
- A versão 0.32.5 e os arquivos anteriores foram preservados. Não houve alteração da chave oficial.

## Evidências locais
- EXE SHA-256 59ed2ab75bfbecdffa3d5cf620dba4d28b4e14c2e06068b8e02d532294bc87e7.
- Compilador Microsoft assinado; SDK WebView2 1.0.2903.40, hashes e assinaturas das duas DLLs conferidos. Compilação sem avisos, --security-self-test e --self-test exit 0. Defender ativo, verificação personalizada do EXE sem nova detecção registrada no histórico acessível.
- Metadados oficiais baixados e instaladores verificados contra checksum publicado, sem executar instaladores: Forge 1.20.1-47.4.10 (SHA1 66bfea9963bfa60d88bab6b2750e74a958392715), NeoForge 21.1.265 (SHA1 25ce1d35d619ccfd3080076fa5758c18e11a9778).
- Todas as 36 bibliotecas Forge e 70 NeoForge declaradas foram baixadas e verificadas pela rotina real do candidato. Primeiro teste NeoForge interrompido por comprimento do caminho na pasta de auditoria; repetição em pasta temporária curta passou 70/70. Reuso offline de uma biblioteca de cada e rejeição de cópia adulterada testados; NeoForge 70/70 reaproveitadas offline. Não foi executado Java, instalador ou JAR baixado. A execução real do loader, novas versões e bibliotecas não declaradas não foram testadas. Caminhos muito longos em perfis Windows permanecem uma limitação.
- A consulta real ao GitHub pelo atualizador interno retornou sem versão mais recente; Setup 1.0.2 havia identificado v0.28.0 sem arquivos de assinatura.
- Inventário separado de dependências diretas/embutidas. Não é SBOM transitivo de todos os mods ou runtimes baixados, nem varredura completa de CVEs.

## Publicação
A decisão Microsoft anterior é referente a 0.32.0, não ao candidato 0.32.6. A avaliação independente deste binário e da cadeia de dependências continua pendente, assim como execução real de loaders/Minecraft, custódia independente da chave, licenciamento dos recursos visuais conforme THIRD_PARTY.md, teste de instalação/atualização por release assinada, Authenticode e revisão de exclusões Defender. O ZIP canônico está preparado para avaliação da Microsoft sem reempacotar. Somente após aprovação da revisão, assinar o manifesto do ZIP exato com a chave oficial e validar antes de publicar; seguir RELEASE_SIGNING.md. Não publicar os JARs de auditoria nem as chaves. Não foi usado PFX nem criada nova chave ou assinatura de distribuição. Nenhum push/release público feito.
