# Nerd Launcher 0.33.6

- CurseForge: arquivos do diretório overrides do pacote verificado substituem arquivos com o mesmo caminho na nova instância, em vez de interromper a instalação.
- Os downloads do manifesto continuam obrigatórios e verificados; o cache de arquivos originais, instâncias existentes, limites de extração e validação de caminhos são preservados.
- O comportamento de conflitos do Modrinth permanece inalterado.

Testes locais: ATM10 Sky 2.5.0 (CurseForge 9981054, NeoForge 1.21.1) instalado integralmente: 339 arquivos do manifesto, 8 overrides coincidentes, 331 JARs e 2229 arquivos finais. O erro original foi reproduzido na 0.33.5. Testes de override, segurança, interface, catálogo, CurseForge e pacotes oficiais aprovados. Jogo não iniciado. Sem Authenticode ou auditoria independente.

---

# Nerd Launcher 0.33.5

- Novo proxy independente do CurseForge em https://api.redenerds.com.br/api/curseforge/ para consultas de catálogo, versões e dependências.
- Alternância para Modrinth quando o proxy CurseForge retorna indisponibilidade reconhecida, com identificação da origem dos resultados.
- Correção de sobreposição da notificação de atualização com janelas internas; notificações aguardam a interface disponível.
- Mantidas as verificações de integridade, as fontes autorizadas e a importação manual da versão anterior.

Testes locais: catálogo real, segurança, interface e integração CurseForge aprovados; instalação real de modpack com 10 mods e pré-testes DreFriends (221 arquivos) e Potato Master 2 (190 arquivos). A execução completa dos jogos e a persistência da infraestrutura após recriação dos containers ainda não foram verificadas. Sem Authenticode ou auditoria independente.

---

# Nerd Launcher 0.33.4

- Resolução automática de arquivos CurseForge por fontes alternativas autorizadas, incluindo Modrinth e URLs GitHub Releases cadastradas em manifestos assinados RN Team.
- Importação manual em lote de arquivos indisponíveis, com verificação de tamanho e SHA-1.
- Aviso para recursos visuais client-side indisponíveis, permitindo continuar sem resource packs ou shaders dispensáveis após confirmação.
- Mods Java obrigatórios e dependências obrigatórias declaradas não são ignorados.
- Indicação de recursos visuais omitidos na biblioteca de instâncias.

Pré-teste com o manifesto real DeceasedCraft 8448820: 315 arquivos com fontes resolvidas, 2 recursos visuais dispensáveis e nenhum mod Java omitido. A instalação integral e inicialização do jogo ainda não foram verificadas. O visual pode diferir. Nenhuma nova fonte sem autorização foi cadastrada. Sem Authenticode ou auditoria independente.

---

# Nerd Launcher 0.33.3

- Corrigida a detecção do Java oficial da Mojang quando o arquivo release não contém OS_ARCH, incluindo Java 21.0.13.1.
- Validação da arquitetura Windows x64 diretamente no cabeçalho PE do executável, sem executar o Java para detectá-lo.
- Mensagens de diagnóstico mais claras para versões ou arquiteturas incompatíveis.
- Mantidas as verificações de integridade do runtime oficial e as demais proteções.

Não é necessário reinstalar os modpacks. A inicialização completa no computador do testador ainda precisa ser confirmada. Sem Authenticode ou auditoria independente.

---

# Nerd Launcher 0.33.2

- Logos oficiais de modpacks CurseForge e Modrinth nas instâncias instaladas.
- Identidade visual dos servidores oficiais da Rede Nerd nas respectivas instâncias.
- Recuperação de logos ausentes ao abrir a biblioteca de instâncias, sem reinstalar o modpack.
- Cache local de imagens PNG, limitado e validado; funcionamento offline com imagens já salvas.
- Preservação da logo em migrações e restaurações de perfis.
- Minecraft Vanilla mantém o bloco de grama; imagem padrão quando a logo não está disponível.

A atualização não remove mundos, mods ou contas. As limitações de assinatura Authenticode e auditoria independente permanecem.

---

# Nerd Launcher 0.33.1

- Nova seção Manutenção em Configurações, com botão Desinstalar launcher.
- Confirmação personalizada e abertura do Setup registrado no Windows.
- Encerramento completo do launcher; proteção durante jogos e operações.
- Mundos, mods, contas, configurações e backups preservados.

Requer instalação padrão registrada pelo Nerd Launcher Setup. Cópias portáteis não são removidas pelo botão. Sem Authenticode; revisão independente pendente.

---

# Nerd Launcher 0.33.0

- CurseForge como catálogo padrão, com Modrinth alternativo, filtros e busca superior.
- Jogar e instalar a versão estável mais recente, respeitando compatibilidade, integridade e permissões.
- Instalação dos modpacks oficiais Potato Master 2 e Sweet DreFriends, com fontes alternativas verificadas.
- Progresso sincronizado em Início, Servidores, Explorar, Instâncias e Downloads; cancelamento e estados finais.
- Popups, campos, botões e avisos personalizados.
- Nerd Pack Manager: migração diferencial e backups compactos para modpacks Modrinth compatíveis.
- Privacidade revisão 4: aceite obrigatório, com descrição do proxy CurseForge e CDNs.
- Atualizador compatível com a 0.32.10: pacote de um único EXE, manifesto e assinatura RSA-4096.

Limites: versões oficiais fixadas aos hashes atuais; atualizações diferenciais CurseForge e painel administrativo da API não incluídos. Sem Authenticode; revisão independente ainda pendente. Os dois arquivos autorizados do Potato Master 2 são incorporados à distribuição oficial; não são licenciados sob MIT.