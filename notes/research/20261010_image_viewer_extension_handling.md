# Image viewer extension handling (research, 2026-10-10)

Source: Ollama Cloud `glm-5.3` (effort high) + `kimi-k2.7-code`, run in parallel from the model's own knowledge (no web lookup), so items marked "uncertain" were not verified. Raw output was not kept; this is the agreed summary.

## How other viewers decide "supported extensions"
- Query the decoder library at runtime: Eye of GNOME / gThumb (gdk-pixbuf loaders, SVG via librsvg), nomacs / qimgv (Qt `QImageReader`), ImageGlass (Magick.NET format list).
- Hard-coded list plus plugins: IrfanView (installing a plugin adds extensions; Ghostscript needed for EPS/PS/PDF/AI), XnView MP, FastStone, Honeyview/BandiView (the last two are closed source).
- Settings-file list: JPEGView (INI), qimgv (config).
- Windows file association: the better viewers show a per-extension checklist (IrfanView "Extensions", XnView integration page, ImageGlass association tool) instead of claiming everything.

## Non-raster formats (consensus, partly uncertain)
- SVG: needs a vector renderer (librsvg / Qt SVG / Skia based); WIC has none.
- PSD: viewers show the merged composite, not layers.
- AI: modern files embed a PDF stream (render with a PDF engine); old PostScript-only files need Ghostscript (AGPL: do not bundle).
- TIFF multi-page and GIF animation need explicit page/frame UI.

## Decisions for Mini Capture
- WIC opens gif / bmp / tif / tiff directly; webp opens through the Windows WebP codec (verified on this Windows 11 build with a 1x1 sample, not guaranteed on older Windows 10).
- Default list is now png, jpg, jpeg, gif, bmp, webp, tif, tiff (registered as "open with" candidates only; the app never takes over the default).
- svg / psd / ai need an extra decoder (Magick.NET covers psd + webp + tiff + svg + ai-as-pdf but is large; Svg.Skia is light for svg; PDFium based libs for ai). Decision pending with the user.
- Read-only formats should disable Save (offer export/convert) and say that PSD shows the merged image only.
