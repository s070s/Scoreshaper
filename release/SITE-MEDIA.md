# Site media: what to copy into `site/media/`

The pages in `site/` already point at these names. After a release whose media were made again, copy the files below into `site/media/` under the new names (sizes are of the current files, made on 1.2.4 on 2026-11-24; the five pictures below were made again on 2.10.0 on 2026-12-20 from real tabs, see `STORE-LISTING.md` section 4). Nothing from `input/`. The free host allows files up to 25 MiB; the whole `site/` folder is what gets uploaded, nothing else.

| Copy this release file | to `site/media/` as | Size now | Pixels | Used on |
|---|---|---|---|---|
| `release/images/demo-loop.gif` | `demo.gif` | 0.9 MB | 800x600 | home page |
| `release/images/screenshot-5-pitch.png` | `screenshot-5-pitch.png` | 0.06 MB | 1936x1168 | transpose and retune pages |
| `release/images/screenshot-1-results.png` | `screenshot-1-results.png` | 0.14 MB | 1936x1168 | MIDI to tab page |
| `release/images/screenshot-2-split.png` | `screenshot-2-split.png` | 0.07 MB | 1936x1168 | practice loops page |
| `release/images/screenshot-7-sheet.png` | `screenshot-7-sheet.png` | 0.07 MB | 909x1286 | PDF sheets page |
| `release/images/screenshot-6-library.png` | `screenshot-6-library.png` | 0.07 MB | 1936x1168 | duplicates and catalog page |
| `release/images/screenshot-9-editor-right-click.png` (made on 2.10.0, 2026-12-20) | `screenshot-9-editor-right-click.png` | 0.19 MB | 1936x1168 (taller: the 2.10 menus are longer; set the page `img` width and height to this) | home page (Editor) |
| `release/video/howto-transpose-16x9.mp4` (SS-SALE-07) | `transpose.mp4` | 1.8 MB | 1920x1080, 16:9 | transpose page |
| `release/video/howto-retune-16x9.mp4` (SS-SALE-07) | `retune.mp4` | 1.9 MB | 1920x1080, 16:9 | retune page |
| `release/video/howto-midi-to-tab-16x9.mp4` (SS-SALE-07) | `midi-to-tab.mp4` | 1.8 MB | 1920x1080, 16:9 | MIDI to tab page |
| `release/video/howto-slow-down-16x9.mp4` (SS-SALE-07) | `practice-loops.mp4` | 1.8 MB | 1920x1080, 16:9 | practice loops page |
| `release/video/howto-print-tab-16x9.mp4` (SS-SALE-07) | `pdf-sheets.mp4` | 1.8 MB | 1920x1080, 16:9 | PDF sheets page |
| `release/video/catalog-16x9.mp4` (made with the how-to videos) | `catalog.mp4` | 2.0 MB | 1920x1080, 16:9 | duplicates and catalog page |

Rules:
- Use the 16x9 videos, not the 9x16 ones. The video tags are set to 960x540; change them in the page if a video has another shape.
- If a new picture has other pixel sizes, change `width` and `height` of that `img` in the page to the real size.
- Until the files are copied the pages show the alt text and an empty video box; nothing else breaks.
