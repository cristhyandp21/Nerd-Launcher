# Navigation and server cards — 0.31.2

The shared header contains back and forward buttons only when a previous/next accessible page exists. Navigation history is session-local (maximum 80 entries), preserves the viewport scroll position when revisiting an entry, ignores same-page refreshes and discards forward history when navigating to a different page after going back. The mouse XBUTTON1/XBUTTON2 release messages and Alt+Left/Right (including BrowserBack/BrowserForward keys) are supported. History navigation does not dismiss an open modal dialog or interrupt a sign-in. Modal confirmation dialogs are not history pages; navigation is blocked until they close.

The server tab now displays dedicated server cards, with the official Rede Nerds thumbnail when available and the Minecraft status favicon as a fallback, decoded only from a bounded 64x64 PNG. The server icon is cached in memory; if neither logo exists, initials are shown. A confirmed online server name is green. Occupancy is green below 70%, orange at 70% through less than 100%, and red at or above 100%. Unknown/zero capacity does not imply a full server. The same thresholds apply to home and network-status panels. A failed status request means no response, not definitive downtime. Cards show actual version/status results only when received; the example screenshots use synthetic player counts to show each color.

The offline nickname field (including first-run setup) is 260 pixels wide at the design scale and uses the native preferred single-line text height, with the existing 16-character limit.

Automated validation: full self-test suite; back/forward controls, simulated side mouse events, keyboard shortcut, same-page refresh, new history branch, occupancy edge cases, icon decoding and malformed input rejection, logo/card presence and nickname field sizing. A separate live status query returned 64x64 PNG favicons from sweet.redenerds.com.br and xomaps.redenerds.com.br. The public catalog cache contains thumbnails for DreFriends, Potato Master 2 and Deceased Nerd. Physical mouse hardware and every screen/DPI combination have not been tested.

No public release is published by this source update.
