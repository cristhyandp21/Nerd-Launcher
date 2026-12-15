# Nerd Launcher

Launcher independente da RN Team para Minecraft: Java Edition no Windows, desenvolvido em C# com Windows Forms. O código do launcher é distribuído sob a licença MIT.

**[Baixar o instalador oficial](https://github.com/cristhyandp21/Nerd-Launcher/releases/download/setup-channel/Nerd-Launcher-Setup-1.1.0.zip)** · [Última versão](https://github.com/cristhyandp21/Nerd-Launcher/releases/latest) · [Compilação](BUILD.md)

## Recursos

- Instâncias independentes do Minecraft Vanilla, Fabric, Quilt, Forge e NeoForge, conforme a compatibilidade de cada versão.
- Contas Microsoft e perfis offline para jogo local, com seleção manual de múltiplas contas.
- Catálogos CurseForge e Modrinth, instalação de modpacks e gerenciamento de mods, resource packs e shaders.
- Fontes alternativas autorizadas e importação manual com verificação de integridade.
- Servidores da Rede Nerd, notícias, status de conexão e instalação dos modpacks oficiais.
- Gerenciamento de skins, bandeja do sistema e atualizações assinadas pela RN Team.
- Migração e backups de modpacks Modrinth compatíveis.

## Instalação

Windows x64 com .NET Framework 4.8. A integração com o portal utiliza o Microsoft Edge WebView2 Runtime. Extraia o ZIP do Setup e execute o instalador. O uso normal não exige privilégios de administrador.

A versão estável atual é a **0.33.5**. Quando um recurso visual dispensável não estiver disponível, é possível continuar a instalação após confirmar o aviso. Mods obrigatórios não são ignorados.

Consulte [instalação e remoção](INSTALL.md) e [histórico de alterações](CHANGELOG.md).

**Linux (prévia):** existe uma edição Linux em desenvolvimento na pasta `linux/` (.NET 10 + Avalonia), com Vanilla, Fabric, Quilt e conta Microsoft/offline. Veja [docs/linux/README.md](docs/linux/README.md) e as [decisões técnicas](docs/linux/DECISOES.md).

## Desenvolvimento

As instruções de compilação, dependências e testes estão em [BUILD.md](BUILD.md). Para contribuir, consulte [CONTRIBUTING.md](CONTRIBUTING.md).

A branch principal acompanha o código da versão estável e pode receber ajustes de documentação e manutenção. O código correspondente ao binário de cada release está identificado pela respectiva tag e arquivo-fonte.

## Segurança e privacidade

- [Política de segurança](SECURITY.md)
- [Notas de segurança da versão 0.33.5](SECURITY_0.33.5.md)
- [Privacidade](PRIVACY.md)
- [Assinatura das atualizações](RELEASE_SIGNING.md)
- [Política de assinatura de código](CODE_SIGNING.md)
- [Fontes externas autorizadas](AUTHORIZED_SOURCES.md)

As atualizações são verificadas por assinatura RSA da RN Team e hashes dos arquivos. Isso não equivale à assinatura Authenticode do Windows. A auditoria independente e a assinatura Authenticode permanecem pendentes.

## Licenças

O código original do launcher é licenciado sob [MIT](LICENSE). Os componentes, arquivos e artes de terceiros estão documentados em [THIRD_PARTY.md](THIRD_PARTY.md). A licença do launcher não se estende automaticamente ao conteúdo de terceiros.

Nerd Launcher é um projeto independente, sem afiliação ou endosso da Mojang Studios ou da Microsoft. Minecraft é uma marca de seu respectivo titular.
