# Loader support (0.29.0 development)

The launcher now supports selecting and preparing independent Vanilla, Fabric, Quilt, Forge and NeoForge instances. This is a development build, not a stable release or a claim of in-game compatibility.

| Loader | Initial scope | Real preparation tested |
| --- | --- | --- |
| Vanilla | Supported release catalog | Existing Vanilla implementation |
| Fabric | Versions returned by the official game-specific Fabric Meta API | Minecraft 1.21.1 / Fabric Loader 0.16.10 |
| Quilt | Versions returned by the official game-specific Quilt Meta API | Minecraft 1.21.1 / Quilt Loader 0.28.1 |
| Forge | Minecraft 1.20.1 | Forge 47.4.10 |
| NeoForge | Minecraft 1.21.1 | NeoForge 21.1.265 |

Other loader/game combinations require validation. Forge/NeoForge are deliberately limited to the indicated game versions in this build. Actual Minecraft GUI launch, authentication and server join with these new loaders have not yet been verified end-to-end.

## Create an instance

Open Instances, select New instance, choose the Minecraft version and loader, consult its official version catalog, and select a loader release. Install or create the profile and play later. The launcher maintains separate game folders, and creates a mods directory for modded instances. Switching the loader type of an existing instance is blocked to avoid accidentally opening its worlds with the wrong loader. Back up worlds before changing game or loader versions.

## Installation implementation

Fabric/Quilt use official profile JSON, official Maven repositories and published SHA-1 checksums (or those included in the profile). Forge/NeoForge use official checksum-verified installer JARs and execute their client processors in launcher-owned, separate installation folders; these folders are not OS-level security sandboxes. Installer output, generated patched/extra files and published library checksums are verified; local SHA-256 receipts detect changes to generated outputs. Loader-specific library versions take precedence over conflicting Vanilla versions. Forge/NeoForge profiles use the official module path and game arguments.

Optional local import can copy (never move) game folders from CurseForge App or Modrinth App instances into a new isolated Nerd Launcher profile when the Minecraft/loader combination is supported. The existing Java runtime discovery may reuse a compatible local Java installation. Downloads are made using the respective official APIs and Maven services. Checksums fetched from the same provider over HTTPS provide integrity checking, not independent publisher signatures.

## Limitations

Supported .mrpack installation is now implemented in 0.30.0; see MODPACKS.md. CurseForge API integration, server-specific modpack installation and differential modpack updates remain pending. The server Play buttons must not suggest that a modpack can be installed until its official version and dependencies are available. The current implementation does not download individual mods automatically. The public 0.28.0 release is unchanged.
