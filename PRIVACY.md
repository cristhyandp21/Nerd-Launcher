# Privacy policy / Política de privacidade

**Project:** Nerd Launcher, maintained by RN Team. **Effective:** 2026-12-04. Applies to the launcher, not to Minecraft, third-party modpacks or the Rede Nerds website itself. Questions: [contact the repository maintainers](https://github.com/cristhyandp21/Nerd-Launcher/issues) without posting personal data or tokens.

## English

The launcher stores preferences, instance identifiers, chosen nickname, game files, settings, worlds, cached news, server information, avatars/skins and game logs on your Windows computer, principally under `%LOCALAPPDATA%\RN Team\Nerd Launcher`. We have not implemented launcher analytics, advertising trackers or automatic crash-log uploads. Do not publicly share raw logs: they may contain personal or server information.

### Network services
- Microsoft, Xbox and Minecraft services: when you choose Microsoft sign-in, the official browser OAuth flow exchanges authorization codes/tokens, obtains a Minecraft profile and refreshes the session when required. The launcher does not request your Microsoft password directly. It stores the account name, UUID, access/refresh tokens and expiry locally using Windows DPAPI (current user). The game receives the appropriate account token when launched; other processes running as your Windows user may have access to local data.
- Mojang/Minecraft endpoints and Microsoft's runtime distribution: game metadata, libraries, resources and Java runtime downloads needed for installation; optional public avatar lookup sends the chosen nickname (offline profile) or account UUID to the relevant profile service. Skin management accesses the Minecraft profile and sends the selected skin image when you explicitly upload one.
- Mod loader providers (development 0.29.0): selected Minecraft/loader versions, requests for official metadata, Maven files and Forge/NeoForge installer downloads are sent to Fabric, Quilt, Forge and NeoForge services. The official Forge/NeoForge installer runs locally and can make its own dependency requests. See LOADERS.md. No personal Minecraft instances are imported.
- Modrinth: search terms, filters, project/version identifiers and downloads (including manifest-listed client mod files in development 0.30.0) are sent to its API and CDN when browsing/downloading, and popular packs may be refreshed automatically.
- Rede Nerds website: news, logos and server catalog are read through WebView2. The browser engine may process web requests (including scripts/styles used by the portal), IP address and standard client metadata. The launcher uses a private WebView2 controller, disables saved passwords and autofill in that controller, and blocks selected resource types. Microsoft or the website may have their own processing.
- Minecraft server status: direct connections to published or user-added server addresses reveal the requesting IP and standard connection metadata to those servers. Connecting in the game is governed by the server's policies.
- GitHub: release metadata and requested update ZIPs. GitHub receives ordinary HTTP connection metadata.
- Third-party links open in your default browser. Each provider handles its own data under its policies. Network providers may retain access logs; we do not control their retention.

### Controls and retention
The 0.28.1 development build displays a privacy notice before enabling optional automatic network refreshes, avatar lookups or automatic update checks; all three choices are initially off. You can change them in Settings. Manual browsing, explicit logins, selected downloads, manual refreshes and skin management still contact the corresponding services. Turning off automatic functions stops future scheduled requests but cannot undo requests already made. Cached information can remain locally. The public 0.28.0 build predates this consent screen and performs automatic portal/status/popularity/avatar checks; automatic launcher-update checking can be disabled in Settings in that version. Offline profile does not mean every launcher feature is network-free.

Local data is kept until removed by the user. To remove the local Microsoft session, switch to an offline profile or delete the session file after exiting. Revoke access from your Microsoft account if desired. Back up your worlds before deleting the application data folder; see [INSTALL.md](INSTALL.md). The launcher does not operate a central database of user profiles.

We cannot promise that external services never log IP addresses or process data. See their privacy information: [Microsoft](https://privacy.microsoft.com/privacystatement), [Minecraft](https://www.minecraft.net/), [Modrinth](https://modrinth.com/legal/privacy), [GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement), [Rede Nerds](https://redenerds.com.br/). A separate public privacy-policy URL for the Rede Nerds portal has not been verified.

## Português

O Nerd Launcher armazena dados de perfil, instâncias, arquivos do jogo, mundos, caches, skins e logs localmente, principalmente em `%LOCALAPPDATA%\RN Team\Nerd Launcher`. Não há telemetria, anúncios ou envio automático de logs implementados no código do launcher.

O login Microsoft utiliza o navegador oficial e guarda a sessão protegida pelo DPAPI do Windows. Consultas de avatar podem enviar nick ou UUID à Mojang; uploads de skins são enviados ao serviço Minecraft quando solicitados. Busca e downloads de modpacks usam o Modrinth; notícias e catálogo usam o portal Rede Nerds; status consulta os servidores; atualizações usam GitHub. Os serviços externos podem registrar IP e metadados de conexão. Consulte as políticas indicadas acima.

Na versão de desenvolvimento 0.28.1, consultas automáticas de catálogo/status, avatar e atualizações são opcionais, desativadas inicialmente e configuráveis. A versão pública 0.28.0 não possui essa tela de consentimento e consulta automaticamente alguns serviços. Operações manuais continuam usando a internet quando solicitadas. Remova dados locais seguindo [INSTALL.md](INSTALL.md); faça backup de mundos antes. Para contato use o repositório sem expor dados pessoais.
