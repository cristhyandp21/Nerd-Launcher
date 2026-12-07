# Nerd Launcher 0.33.3 - revisão local

- Testes automatizados de segurança e interface aprovados. Validação da detecção com arquivos release e java.exe reais e verificados por SHA-1 dos runtimes oficiais Java 8, 17 e 21 e Java 21 externo local. Os testes não executaram os runtimes baixados nem confirmaram a inicialização integral do modpack no Windows do testador.
- Casos sintéticos rejeitam PE truncado, x86, ARM64 e metadados conflitantes. A verificação oficial de hashes permanece intacta.
- EXE SHA-256: d64c9bb9171c829c85104e788b6466e231d7c2f5eb08c547a53c88c230d367a9
- Sem Authenticode ou auditoria independente. A assinatura RSA-4096 protege a atualização, não substitui Authenticode.
