# Interface rendering — 0.31.1

The development version replaces the previous native ComboBox plus post-paint overlay with an owner-painted selection control. The closed field, arrow, hover/focus/disabled states, option list and scroll track are painted in the launcher palette. The list is hosted inside the existing launcher window, rather than a separate native drop-down. Mouse selection, keyboard navigation, type-to-select, Escape, outside clicks and long-list scrolling are supported.

Buttons retain their original behavior and small hover animations, but paint their background before their content to avoid stale corner pixels. The initial window opacity animation and movement of the complete modal card during opening remain disabled. In 0.32.1, a short live-control entrance transition is enabled only for actual page changes. Carousel motion remains supported.

Background network refreshes are coalesced and deferred while modal dialogs, active searches, animations, minimized/hidden windows or busy operations are present. On the home page, the news, server cards, shortcuts and status panel are updated only when their associated data changes; the carousel and existing page remain in place. Identical results do not recreate the affected controls. This is intended to reduce repaint flicker without changing network functionality.

Automated validation includes the existing full self-test suite, opening the new mod/resource menus, mouse and keyboard selection, repeated opening and cancellation (12 cycles), a 140-option list, the disabled state, a pixel check of the closed field border and a network refresh test confirming page/banner preservation and no rebuild for identical data. Screenshots were inspected on the development machine. Static captures and automated checks do not guarantee that all monitor, driver, DPI and real-world repaint scenarios are flicker-free. The public release remains unchanged until separately authorized.

## 0.32.1

History buttons are 40 x 40 with a 10 px gap, vertically centered in the header, using geometrically centered mirrored arrows. Navigation animates the live page from an 18 px vertical offset with cubic easing over 240 ms (16 ms nominal timer interval). Same-page refreshes do not animate. Scroll input, tray minimization and rapid navigation safely interrupt motion; history navigation restores scroll without canceling the new entrance. Full self-tests passed (exit 0), including arrow pixel bounds, layout and actual page navigation motion. Real-world display flicker is not exhaustively tested.
