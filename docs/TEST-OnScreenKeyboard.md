# Manual test matrix — persistent on-screen keyboard

QuickView keyboard opened from the Actions drawer. It must stay up while you use the mouse or physical keyboard, and inject chords into the current foreground app without stealing focus.

Automated: `.\scripts\test.ps1` (KeyInjector + ComboCatalog suites).

## Baseline

| Date | Build | Notes |
|------|-------|-------|
| | feature/onscreen-keyboard | |

## A. Open / persist / close

| ID | Result | Notes |
|----|--------|-------|
| A1 Keyboard tile | | 11th Actions tile; label **Keyboard**; keycap glyph |
| A2 Toggle open | | Click tile → keyboard appears; drawer may still be open |
| A3 Toggle close | | Click tile again → keyboard hides |
| A4 Close X | | Header Close dismisses keyboard |
| A5 Drawer leave | | Move off drawer → drawer hides; keyboard stays |
| A6 Physical typing | | Type on the real keyboard; on-screen keyboard stays |
| A7 Mouse use | | Click other windows; keyboard stays |
| A8 Drag header | | Keyboard moves; Close / tabs still work |
| A9 Keys / Combos | | Segmented control switches views; last view remembered this session |
| A10 Esc on drawer | | Esc closes drawer; keyboard remains |

## B. Focus and injection

| ID | Result | Notes |
|----|--------|-------|
| B1 No focus steal | | Open flyout → Keyboard → click a key; previous app stays foreground |
| B1b Fullscreen PotPlayer | | PotPlayer fullscreen; flyout → Keyboard → `S` / `A` change subtitle / audio |
| B2 Letter | | Keys view `A` types `a` into focused Notepad |
| B3 Sticky Shift | | Latch Shift, click `S` → `S`; latch clears |
| B4 Unlatch | | Latch Ctrl, click Ctrl again → unlatches, no key sent |
| B5 Combo Shift+S | | Combos **Shift+S** reaches the focused app |
| B6 Snip | | **Win+Shift+S** starts the snip overlay |
| B7 Ctrl+C / Ctrl+V | | Copy/paste in Notepad |
| B8 Delete extended | | Keys **Del** and combo **Ctrl+Delete** work |
| B9 Elevated target | | If injection fails, status shows **Could not send keys** (no crash) |

## C. Layout / chrome

| ID | Result | Notes |
|----|--------|-------|
| C1 Placement | | Opens left of the panel / below the drawer; does not cover the docked strip |
| C2 TopMost | | Stays above normal windows |
| C3 DPI / 4K | | Keys stay mouse-sized; chrome matches drawer (rounded, opaque) |
| C3b Keys layout | | No Esc / F-row; number row, Caps, Back, Enter, sticky mods, inverted-T arrows |
| C3c Mouse hit | | Letter keys are large enough to click; Close and Keys/Combos tabs are easy targets |
| C4 Panel park | | Keyboard remains after the panel parks |
| C5 `.\scripts\test.ps1` | | Exit 0 |

## D. Out of scope (expect no UI)

| ID | Result | Notes |
|----|--------|-------|
| D1 Add/remove combo | | No editor; catalog is the starter set only |
| D2 Windows OSK | | Tile does not launch `osk.exe` / TabTip |
