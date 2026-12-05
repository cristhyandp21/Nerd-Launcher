# Nerd Launcher 0.32.8 — revisão local

Candidato local; não publicado. Mantém as correções da 0.32.7.

- Página de retorno OAuth Microsoft redesenhada em HTML/CSS local com GIF original RN Team (derivado de 300×300, 44 quadros, 493274 bytes), fundo integrado por CSS e imagem estática para preferência de movimento reduzido. Original de 720×720 preservado.
- Estados distintos: autorização recebida, cancelamento, falha de autorização, retorno inválido. Nenhum estado confirma login definitivo antes da troca de tokens.
- Cabeçalhos CSP com hashes do CSS/script, default-src none, img-src data:, no-store, no-referrer, nosniff, DENY. Sem dependências de rede na página. Script estático tenta limpar query da barra com history.replaceState; não remove eventuais registros anteriores do navegador. Não força fechamento da aba.
- PKCE, state, host e porta de loopback, limites e validação do callback preservados. Nenhum código, token ou mensagem externa interpolado no HTML. Retorno inválido usa página pequena sem GIF.
- Compilação sem avisos, Microsoft Defender ativo e sem nova detecção registrada no histórico acessível. SHA256 EXE 9ACE1A7722243361534C25C854F59B8DDE52E974B944B14C23566C61ACB1C4A1. Autotestes de segurança e interface exit 0. Testes estáticos de todos os estados e cabeçalhos. Renderização real Edge headless de callback sintético via HTTP localhost, 1200×900, verificada visualmente. Nenhuma conta Microsoft real usada; não verificado o fluxo OAuth ponta a ponta, a remoção efetiva da query no navegador ou todos os navegadores.
- GIF otimizado SHA256 3294E7CFE0A88733D4864B1F126DF0EDEBEC2C316ACFAED296075C23CA317AC9, derivado do original 0A1B522B2DD601017B6F36EBF38DF5B49222AB22CAB5F68A4CB084B805FC933C com FFmpeg scale/palettegen/paletteuse. Não é transparência real, é integração visual.
- Chave pública oficial permanece intacta; nenhuma assinatura de distribuição criada nesta etapa. Não publicar até autorização.
