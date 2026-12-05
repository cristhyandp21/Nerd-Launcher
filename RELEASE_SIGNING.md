# RN Team — Procedimento de releases assinadas

A assinatura de atualização usa RSA 4096/SHA-256 PKCS#1 v1.5. Não substitui Authenticode. A chave pública está fixada no launcher. O certificado oficial tem thumbprint 62C04A96B50866CC6C51951769955007BBED6543 e SHA-256 a3680ad554f49632d8a96c1b127be5e185c0a2709ce02f1bb76f8383f8c11716.

## Procedimento por versão
1. Revisar o commit e dependências; compilar em diretório limpo, executar testes e obter aprovação independente do ZIP exato. Verificar o binário com Microsoft Defender e, durante a revisão de segurança atual, solicitar avaliação da Microsoft para o pacote exato. Não publicar até autorização explícita.
2. O pacote deve ter nome Nerd-Launcher-X.Y.Z.zip e conter somente Nerd-Launcher-X.Y.Z.exe. A versão deve ser superior à instalada. Conservar a SHA-256 do ZIP aprovado em um registro independente. Não renomear/reempacotar depois de assinar.
3. Transferir apenas o ZIP aprovado e seu hash ao ambiente de assinatura separado. Usar a cópia revisada de Sign-UpdateManifest.ps1, conforme a política de execução aprovada do Windows. Não desativar proteções nem contornar política de execução.
4. No ambiente de assinatura, executar (substituir caminho e hash pelo arquivo e valor aprovados):

```powershell
.\Sign-UpdateManifest.ps1 -Package "D:\Releases\Nerd-Launcher-X.Y.Z.zip" -ExpectedZipSha256 "<SHA256-DO-ZIP-APROVADO>"
```

O script confere a identidade do certificado, o hash do ZIP, a estrutura e o conteúdo, gera um manifesto UTF-8 canônico e assinatura binária separada. Não exporta chave privada. Nunca assinar automaticamente um artefato não revisado.

5. Verificar os três arquivos em outra máquina, usando apenas o certificado público e a ferramenta revisada:

```powershell
.\Sign-UpdateManifest.ps1 -VerifyOnly -Package "D:\Releases\Nerd-Launcher-X.Y.Z.zip" -PublicCertificate "D:\Public\RN-Team-Public.cer"
```

6. Depois da autorização, criar release estável com tag vX.Y.Z e anexar exatamente:
- Nerd-Launcher-X.Y.Z.zip
- Nerd-Launcher-X.Y.Z.update-manifest.txt
- Nerd-Launcher-X.Y.Z.update-signature.bin

Conferir o SHA-256 do arquivo efetivamente hospedado. Validar uma atualização real em máquina de teste antes de recomendar a distribuição. Os clientes não devem aceitar versões antigas, releases não assinadas ou metadados inconsistentes. 0.32.5 é um candidato local com o fluxo habilitado, não uma release publicada. A migração de versões antigas sem assinatura deve ocorrer por instalação manual de um bootstrap revisado.

## Custódia e recuperação
Manter a chave privada e o PFX fora de repositórios, CI, arquivos de fonte, pacotes públicos e chats. Usar senha aleatória exclusiva, backup criptografado offline e cópia em cofre seguro; armazenar senha separadamente. O proprietário confirmou o teste do backup. Usar estação de assinatura dedicada, de preferência hardware protegido, e limitar acesso. Em suspeita de comprometimento, suspender releases e distribuição, comunicar usuários e distribuir um novo bootstrap verificado por canal independente. Não aceitar substituição da chave pelo GitHub. Planejar rotação antes de expirar o certificado (05/12/2031). A chave antiga não deve ser reutilizada em outros produtos.

## Validação atual
A assinatura oficial de desafio não executável foi validada e cinco casos locais isolados do helper passaram. A ferramenta de assinatura revisada foi validada sintaticamente; não foi utilizada para assinar um pacote de produção. A publicação e o teste completo via GitHub ainda exigem aprovação da release e ambiente de teste. Consultar SECURITY_0.32.5.md.
