# Nerd Launcher 0.33.0 - revisão local

- Testes de segurança, interface, integração CurseForge e preflight dos dois pacotes oficiais: todos exit 0 no executável final. Teste adicional extraiu os dois recursos autorizados incorporados e verificou assinatura e SHA-512 sem pasta auxiliar.
- Usuário aprovou os testes manuais da build anterior; as mudanças finais são incorporação dos dois arquivos assinados, compatibilidade com atualização de um EXE e revisão 4 de privacidade.
- SHA-256 EXE: 3f4ec76feaa8d1c1dd14c60c54426feaaac1e4e109d5b7a9b2a5ab9fbf3618f5
- API Key do CurseForge permanece no backend. Sem chaves privadas no pacote. O instalador ignora identidades privadas DeviceGuard dos overrides; remover e revogar as chaves na origem ainda é recomendado.
- Sem Authenticode, revisão independente ou avaliação Microsoft do binário exato. Atualização real a partir de 0.32.10 em máquina separada ainda não validada. Versões oficiais fixadas por hash; a API de terceiros pode falhar.