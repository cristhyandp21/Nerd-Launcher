# SECURITY HOLD 0.32.2

Do not distribute new executables pending the Microsoft investigation and independent review. The following historical procedure applies to earlier builds, not to automatic updates in the 0.32.2 candidate. See SECURITY_0.32.2.md.

# Distribuição de atualizações — Nerd Launcher

Canal estável: https://github.com/cristhyandp21/Nerd-Launcher/releases

1. Atualize AssemblyInfo.cs, Vanilla.cs, build.ps1 e README.md para a mesma versão X.Y.Z.
2. Compile com build.ps1 e execute o autoteste.
3. No GitHub, abra Releases > Draft a new release.
4. Use a tag vX.Y.Z e publique como release estável, não prerelease.
5. Anexe Nerd-Launcher-X.Y.Z.zip, contendo exclusivamente Nerd-Launcher-X.Y.Z.exe.
6. Confira que a API releases/latest lista o asset com digest sha256. O ZIP automático do código-fonte não é o pacote de instalação.
7. Verifique uma atualização a partir da versão anterior antes de divulgar aos jogadores.

O atualizador exige HTTPS, URL do repositório oficial, tamanho, digest SHA-256 do GitHub e versão interna compatível. Preserva os dados em LocalAppData e mantém uma cópia do executável anterior. O diretório do executável precisa permitir escrita. Não há assinatura Authenticode ou manifesto assinado independentemente nesta versão; proteja a conta GitHub com MFA e controle de publicação.

O catálogo de servidores continua independente do atualizador. A instalação automática de modpacks Forge/NeoForge e a atualização diferencial ainda não foram implementadas.
