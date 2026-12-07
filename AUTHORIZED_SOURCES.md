# Nerd Launcher — fontes externas autorizadas

O resolvedor usa a URL autorizada do CurseForge, a versão idêntica publicada no Modrinth (SHA-1, SHA-512 e tamanho), ou um manifesto RN Team assinado. Sem fonte disponível, solicita importação manual. Não reconstrói URLs de CDN bloqueadas e não substitui versões obrigatórias.

## Cadastro remoto sem atualizar o launcher

Para cada arquivo cuja distribuição pela origem selecionada esteja autorizada, publicar em HTTPS na Rede Nerd:

- /downloads/launcher/authorized/{projectId}/{fileId}.manifest
- /downloads/launcher/authorized/{projectId}/{fileId}.sig

Manifesto v2: UTF-8 estrito sem BOM, linhas LF, última linha vazia; limite de 2048 bytes.

    RNTeam.NerdLauncher.AuthorizedFile.v2
    <projectId CurseForge>
    <fileId CurseForge>
    <SHA-1 minúsculo do arquivo original>
    <tamanho decimal exato em bytes>
    <SHA-512 minúsculo do arquivo original>
    <URL HTTPS canônica da fonte autorizada>

Assinar os bytes exatos com a chave de produção RN Team RSA-4096 (SHA-256, PKCS#1 v1.5); assinatura binária de 512 bytes. Antes de assinar, conferir autorização do autor ou licença aplicável, baixar o original pela fonte publicada, validar tamanho e SHA-1 com os metadados CurseForge, calcular SHA-512 e registrar evidência da autorização. Não publicar chave privada nem conteúdo sem permissão.

Origens permitidas: GitHub Releases (URL versionada /owner/repo/releases/download/tag/asset, não branch/archive), CDN Modrinth (/data/project/versions/version/arquivo), ou o endpoint binário RN já existente para o mesmo projectId/fileId. Redirecionamentos apenas entre GitHub e seus hosts de assets, com HTTPS. Sem query na URL cadastrada, credenciais, portas não padrão ou fragmentos. O manifesto v1 e os recursos autorizados incorporados continuam compatíveis.

O launcher autentica a assinatura antes de aceitar a URL. Downloads são limitados, gravados em arquivo temporário, verificados por tamanho, SHA-1 e SHA-512 e só então movidos para o cache e instalados na instância.

## Estado do DeceasedCraft

Na consulta do manifesto 8448820 (317 arquivos obrigatórios), 11 tinham download automático CurseForge restrito. Nove encontraram versão de mesmo SHA-1 e tamanho no Modrinth. Para os dois abaixo não foi encontrada publicação idêntica autorizada externa:

- DeceasedCraft Screen Tweak — projeto 1379982, arquivo 7194089.
- No Potion Particles — projeto 740007, arquivo 4607236.

Nenhum novo espelho ou manifesto de produção desses dois arquivos foi criado ou publicado. O operador precisa confirmar a origem e autorização, e cadastrar os manifestos; até lá a importação manual segue disponível.

## Recursos visuais indisponíveis
Quando nenhuma fonte é encontrada, a interface permite prosseguir sem resource packs ou shaders ZIP classificados nas categorias 12/6552, desde que nenhuma dependência obrigatória declarada de outro arquivo os referencie. A confirmação informa que o launcher permanece operacional e que o visual do jogo pode mudar; não promete compatibilidade integral. Mods JAR e dependências obrigatórias continuam bloqueando a instalação até serem importados. O perfil registra o número de recursos omitidos. Pré-teste real do DeceasedCraft 8448820: 315 fontes resolvidas e dois recursos visuais dispensáveis; nenhum mod Java omitido. A instalação integral e a inicialização do jogo ainda não foram testadas.
