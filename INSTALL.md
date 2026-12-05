# Install, update and uninstall

## Install
Use Windows x64 with .NET Framework 4.8 or later. Download only the named executable ZIP from [official releases](https://github.com/cristhyandp21/Nerd-Launcher/releases). Extract the ZIP into a directory you own (e.g. Documents\Nerd Launcher); do not run it directly from a compressed folder. Normal use does not require elevation. Portal integration needs Microsoft's separately installed Edge WebView2 Runtime. It is not installed silently by this launcher.

At first use choose your account. The development build also presents optional network/privacy controls. The public 0.28.0 build is unsigned; inspect the release and verify the package hash rather than ignoring Windows warnings.

## Update
In Settings, check for a new launcher version and confirm installation. The updater replaces the EXE in its writable directory and saves a backup beside it. Do not interrupt the replacement. Game instances remain under the user data directory. Versions before 0.28.0 require manual replacement.

## Uninstall
1. Exit Minecraft and completely close the launcher (including the notification area icon).
2. If using Microsoft login, remove each account in the 0.32.0 development account manager before exiting if you wish to delete its local credentials, and revoke app access through your Microsoft account if desired. In older versions through 0.31.2, switching offline cleared the single stored session.
3. Back up worlds, screenshots, personal configuration and any other wanted files.
4. Delete the extracted launcher folder and any updater backup/staging directories within it. Delete shortcuts you created.
5. Optional: remove `%LOCALAPPDATA%\RN Team\Nerd Launcher`. This permanently deletes local game instances, saves, downloaded assets, sessions and preferences. Do not delete this directory if you want to retain them.
6. Shared Java or Microsoft Edge WebView2 installations may be used by other applications; do not remove shared components merely to uninstall this launcher.
