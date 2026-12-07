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