# Third-party components and asset provenance

## Build dependency
Microsoft.Web.WebView2 1.0.2903.40, package obtained from NuGet. The original package includes a BSD-style redistribution license and third-party notices: [WebView2-LICENSE.txt](WebView2-LICENSE.txt), [WebView2-NOTICE.txt](WebView2-NOTICE.txt). The build includes the managed Core DLL and x64 loader and embeds the full license/notice resources. The independently installed Edge WebView2 Runtime is a Microsoft system dependency, not part of the release ZIP. Its terms are separate. Confirm with SignPath that this SDK/runtime arrangement satisfies its no-proprietary-components requirement; redistribution permission alone does not settle program eligibility or upstream source availability.

The SDK archive and exact binaries are pinned by SHA-256 in the restore/build scripts. No SDK binary or runtime installer is committed. Windows/.NET Framework system libraries are provided by the OS.

## Images and branding
The source tree contains the artwork supplied for the launcher, including rabbit/icon/wordmark, animated RN Team splash, backgrounds and the grass-block fallback. The maintainers need to document authorship and redistribution/open-license permission for each asset before requesting signing. The source publication is authorized by the project owner, but it is not a representation that third-party rights are cleared. The MIT license applies to original RN Team code; this document does not grant rights to third-party images, trademarks or game assets. Replace any image whose provenance/license cannot be established.

Runtime server logos/news images and skin textures come from the relevant external services; do not relicense or redistribute them as original project artwork. Minecraft, Mojang, Microsoft and other brands remain with their respective owners.

## Game and modpacks
Minecraft client/runtime/resources are downloaded from official endpoints by the launcher when requested and are not bundled in our own ZIP. Respect Minecraft terms and mod authors' distribution choices. Modrinth and CurseForge metadata and downloads are external. The 0.33.0 binary embeds original authorized Mekanism Diesel Generators 1.4.1 by JambonBeurre78 (project 1721405/file 9100896) and Mystical Extended Tier 2.0.0 by xVelvetCrowe (project 1232977/file 9543622). The RN Team owner confirmed author authorization; the original files retain their own terms and are not covered by the launcher MIT license. Based on Mekanism Diesel Generators by JambonBeurre78. The original 1.4.x release uses Apache-2.0; see the license and credits in the third-party notice asset. Mystical Extended Tier is All Rights Reserved, distributed by permission only. No third-party mod binaries are committed to the source repository.
