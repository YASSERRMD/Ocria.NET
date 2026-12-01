# Licensed Reference Test Fixtures

All files in this directory are original synthetic documents authored specifically for `Ocria.NET` automated testing and are licensed under the repository root [LICENSE](../../LICENSE) (Apache License 2.0).

No private documents, customer invoices, or third-party copyrighted materials are included.

| File | Format | Purpose | Ground-Truth Content |
| --- | --- | --- | --- |
| `english_sample.png` | PNG (900x420) | Latin OCR detection, recognition, reading order, digits | Heading, pangram with digits `0123456789`, deterministic extraction line, page footer |
| `arabic_sample.png` | PNG (900x360) | RTL Arabic + bilingual English + digits recognition | Arabic greeting with `2026`, Arabic report line with `12345`, bilingual English line `9876` |
| `table_sample.png` | PNG (920x440) | Ruled 4x4 table detection, row/column mapping, Markdown export | `Quarterly Summary Table` with Region/Quarter/Units/Status columns |
| `english_rotated_90.png` | PNG (420x900) | 90-degree clockwise rotated text and coordinate backprojection | `Rotated Document Header 90 Degrees` / `Orientation verification test line 42.` |
| `digital_multipage.pdf` | PDF (2 pages, 612x792 pt) | Native PDF text extraction, multi-page ranges, scanned-page policy | Page 1 (`OCRIA-DIG-001`) and Page 2 native embedded text |
| `english_sample.jpg` | JPEG (900x420) | Lossy JPEG ingestion and OCR verification | Same text as `english_sample.png` |
| `english_sample.webp` | WebP (900x420) | WebP ingestion and OCR verification | Same text as `english_sample.png` |
| `english_sample.bmp` | BMP (480x140) | BMP ingestion and OCR verification | `Ocria.NET BMP Format Test` / `Reference Code 2026-BMP` |
| `english_rotated_180.png` | PNG (900x420) | Upside-down 180-degree router flip recovery | Same text as `english_sample.png` (rotated 180 degrees) |
| `blank_page.png` | PNG (400x300) | Empty/blank page zero-text graceful handling | Blank white page (0 text items) |
| `cyrillic_sample.png` | PNG (900x300) | World script (`rec_world.onnx`) Cyrillic + digits verification | 3 Russian Cyrillic lines with digits `2026`, `12345`, `9876` |
