# Nerd Launcher 0.32.10 — revisão local

- A consulta ao GitHub ocorre ao iniciar ou restaurar a janela, após aceite da revisão 3 da política de privacidade. Nenhum dado de conta é enviado nessa consulta. Consultas simultâneas são agrupadas; falhas de rede não bloqueiam a interface.
- Aviso interno aparece apenas após autenticação do manifesto RSA com a chave pública oficial. Instalação conserva confirmação explícita, verificações de versão e hashes, e as proteções de atividade do atualizador existente. Não há instalação silenciosa.
- Compilação em worktree separada, com avisos tratados como erros. --security-self-test e --self-test retornaram 0. O teste do aviso valida criação, ausência de duplicação, posição, ação Mais tarde e remoção ao minimizar; restauração e ativação entre processos também são testadas. Testes locais usam fixtures, não uma nova release pública.
- Defender ativo e scan personalizado do executável final concluído sem nova detecção correspondente no histórico acessível. Não é certificação de ausência de malware; exclusões não foram auditadas.
- SHA-256 do EXE: eeb2d0cbe3378adfcd0c8e0b17b23299602fff3cb30479771014228dc639edcb.
- Revisão independente do pacote exato, avaliação Microsoft deste binário, Authenticode e atualização real em máquina separada permanecem pendentes. Seguir RELEASE_SIGNING.md antes da distribuição automática.
