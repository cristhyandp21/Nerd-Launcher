# Instance mod and resource management (0.31.0 development)

Open Instances and choose **Gerenciar mods** on a Fabric, Quilt, Forge or NeoForge instance. The inventory shows top-level JARs in that instance, including .jar.disabled files. Search queries Modrinth for client-capable projects matching the selected Minecraft version and loader. Select a published compatible version (stable releases first).

The manager resolves required Modrinth dependencies recursively and presents the planned changes before installing. Exact version requirements are respected. It identifies existing mods via SHA-512 hashes sent to Modrinth's version_files endpoint, reuses compatible dependencies and blocks detected duplicate versions, required-dependency breakage and declared incompatibilities. Optional/embedded dependencies are not installed separately. Unknown files, undeclared compatibility constraints and constraints within JAR metadata are not exhaustively analyzed; actual runtime compatibility cannot be guaranteed.

The manager downloads only official Modrinth CDN files, verifies SHA-1 and SHA-512, stages downloads, rechecks the inventory before committing, and records managed files locally. A managed mod can be replaced by another compatible published version. Removed or replaced files are moved into a unique backup directory in the instance. Failed ordinary file operations attempt rollback; power loss and external concurrent modification are not covered by a crash-recovery journal. Mods included in an original modpack or manually added to that modpack are protected from management operations unless they were added through the manager. Do not use this as a guarantee that third-party JARs are safe: they execute code with your user privileges.

## Repair original mods

The **Reparar mods do pacote** action uses the original Modrinth release and its verified .mrpack manifest. It restores missing or corrupt required top-level JARs listed in that manifest, backing up replaced files. It does not overwrite configurations, worlds, additional mods, deliberately disabled files, or ZIP overrides. It is not a differential modpack updater or a full restore of every original file. If the original release has been withdrawn or a file uses an unsupported download host, repair can fail safely.

## Visual resources

Open **Recursos e shaders** on an instance (including Vanilla). Search the resourcepack or shader category, filtered by the Minecraft version, choose a version, and install its verified ZIP. The launcher keeps the archive intact and never overwrites existing files. The menu lists ZIPs and .zip.disabled files; it can rename them to change availability or move them to a backup folder. Select installed resources within Minecraft itself. Shader loaders such as Iris/OptiFine, additional declared dependencies, and actual rendering compatibility must be handled separately. No automatic shader activation or resource-pack ordering is implemented. Folder-based resource packs are not managed.

## Tests

- Automated fixtures: filename/path validation, inventory, disabled state, dependency matching, original-pack repair and config preservation, modal opening and protected original mods.
- Real network test in a temporary instance: Sodium Extra 0.9.5 for Fabric 1.21.1 and required Sodium 0.8.13 installed; disabling Sodium while the dependent was active was rejected; disable/enable and removal with backup succeeded. Replacing Sodium with another compatible release and returning to the initial release succeeded.
- Real resource tests: Faithful 32x (1.21.1) and Complementary Reimagined r5.10.1; ZIP download, verification, disable and removal to backup succeeded.
- Real repair test: one intentionally corrupted BetterGrassify JAR in an isolated Fabulously Optimized 6.5.0 fixture was restored, preserving a simulated personal configuration.
- No personal CurseForge/Minecraft installations were imported. No interactive game launch or rendering test was performed. The public release remains unchanged until separately authorized.

Modrinth API reference: https://docs.modrinth.com/api/operations/versionsfromhashes/
