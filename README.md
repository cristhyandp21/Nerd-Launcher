# Nerd Launcher

Independent Windows launcher for Minecraft: Java Edition, maintained by RN Team for the Rede Nerds community. Written in C# and Windows Forms; the original launcher source code is licensed under MIT.

[Download the latest public release](https://github.com/cristhyandp21/Nerd-Launcher/releases/latest) · [Build instructions](BUILD.md) · [Privacy policy](PRIVACY.md) · [Security](SECURITY.md) · [Code signing policy](CODE_SIGNING.md)

## Current status

The public stable release is **0.28.0**, which is unsigned. This local review candidate **0.32.6** is under a security distribution hold; see [Security & Trust](SECURITY_0.32.6.md). It builds on development code with privacy, build-integrity improvements, mod loaders, Modrinth modpacks, per-instance mod/resource management and redesigned dark-theme selection controls. See [interface fixes](UI_RENDERING.md) and [navigation and server cards](NAVIGATION_AND_SERVERS.md). The 0.28.0 release predates publication of the source; its historical tag is not a verified build provenance reference. No new release or signature is implied by these source changes.

Implemented:
- Minecraft Vanilla installation, Java runtime selection and isolated game instances.
- Microsoft browser sign-in using OAuth authorization code with PKCE, plus local offline profiles for local play. Microsoft authentication is needed for authenticated online play. Multi Accounts stores multiple Microsoft/offline profiles and uses one manually selected active account. See [account management](MULTI_ACCOUNTS.md).
- Modrinth search, release selection and installation of supported .mrpack client modpacks. See [modpack installation](MODPACKS.md).
- Per-instance mod installation, version selection, required dependency resolution, activation/deactivation, removal with backup, original manifest JAR repair, and ZIP resource/shader management. See [mod manager](MOD_MANAGER.md).
- Rede Nerds server directory, live status and news, with optional automatic network refreshes in the development build.
- Account avatar and skin management, Windows notification-area menu and GitHub Releases update checks and independently signed updates (see [release signing](RELEASE_SIGNING.md)).

Initial loader preparation is implemented for Fabric, Quilt, Forge (Minecraft 1.20.1) and NeoForge (Minecraft 1.21.1). Real loader library and processor tests passed; in-game launch has not been verified end-to-end. See [loader support](LOADERS.md). Automatic server modpack launch, CurseForge API integration and differential modpack updates are not implemented. The launcher does not distribute Minecraft game binaries or modpacks in its own ZIP.

## Download and install

Windows x64, .NET Framework 4.8 or later, and the Microsoft Edge WebView2 Runtime for the portal integration are required. Extract the release ZIP into a folder writable by your user and run the EXE. No administrator privileges are required for normal use. See [installation and removal](INSTALL.md) and [release instructions](RELEASES.md).

## Source and verification

See [BUILD.md](BUILD.md) for the pinned SDK, build commands, automated tests and CI artifacts. Build outputs are unsigned unless an approved signing process explicitly indicates otherwise.

## Code signing policy

The SignPath Foundation free-signing application was declined because of insufficient public recognition. We may reapply after genuine adoption grows. No current release is signed by SignPath. See the [proposed code signing policy](CODE_SIGNING.md) for the release roles, verification and approval requirements.

## Privacy

See [PRIVACY.md](PRIVACY.md). The development build asks before enabling optional automatic connections, including avatar lookup. The existing 0.28.0 release has automatic network features; see the version-specific notes in the policy.

## Licenses and artwork

The original project code is MIT; see [LICENSE](LICENSE). Third-party notices and the asset provenance review are documented in [THIRD_PARTY.md](THIRD_PARTY.md). Do not assume that the MIT grant covers third-party artwork or Minecraft trademarks.

Nerd Launcher is not affiliated with or endorsed by Mojang Studios or Microsoft. Minecraft is a trademark of its respective owner.

## Português (Brasil)

Launcher independente da RN Team para Minecraft Java no Windows. Baixe a versão estável na seção Releases. O código em main está em desenvolvimento. Consulte as páginas de instalação, privacidade, segurança e assinatura antes de distribuir novos binários. O suporte completo a modpacks ainda está em desenvolvimento.
