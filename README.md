# Nerd Launcher

Nerd Launcher is an independent Minecraft: Java Edition launcher for Windows, developed by RN Team for the Rede Nerds community.

The project aims to simplify installing Minecraft and modpacks, keeping each instance's settings and saves separate, and switching between profiles without reconfiguring the game.

## Project status

Nerd Launcher is in active development. The first Windows test build is planned to use a local offline profile to validate the installation and launch flow. Microsoft sign-in is planned, and the request for access to Minecraft Java game services has been submitted.

The first executable will be released before the source code is published. The project is intended for an open-source release under the MIT License.

## Roadmap

- **Vanilla Minecraft** — Install and launch supported Minecraft Java versions on Windows.
- **Isolated instances** — Keep saves, mods, settings, and memory limits separate for each profile.
- **Modpack discovery** — Browse public projects, check compatible versions and loaders, and resolve dependencies.
- **Modpack installation** — Support Modrinth and CurseForge, subject to API access and authors' distribution settings.
- **Microsoft sign-in** — Verify Minecraft ownership and retrieve the player's profile once access is approved.

## CurseForge distribution

Nerd Launcher will use the official CurseForge API, subject to approval. The launcher will download files only when their authors permit third-party distribution. Where automatic downloads are unavailable, it will direct players to the official CurseForge project or file page.

The CurseForge API key will be stored on the RN Team backend. It will stay out of the desktop executable and the public repository.

## About RN Team

Learn more about the [Rede Nerds community](https://redenerds.com.br).

Nerd Launcher is an independent project and is not affiliated with or endorsed by Mojang Studios or Microsoft.
