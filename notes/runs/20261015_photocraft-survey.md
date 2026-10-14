# PhotoCraft survey (2026-10-15)

Source: `https://github.com/storytold/photocraft` (Rust, MIT OR Apache-2.0, a clean-room Photoshop-style editor), cloned at `8d840ea` into the scratchpad only. Read for method; nothing was copied (different language, our own code). The algorithms it cites are published papers.

## Cut-out / selection (crates/algo/src)

| Topic | File | What it does |
|---|---|---|
| GrabCut | `segment/grabcut.rs`, `gmm.rs`, `maxflow.rs` | Own GrabCut: 5-component GMMs, gamma 50, stops when under 0.05% pixels change. Same method as OpenCV's, so our engine choice is fine. |
| Full-resolution re-cut | `segment/mod.rs` `finish_region_with`/`refine_band` | Work at <= ~110k px, then re-cut only a band around the boundary at full resolution, tile by tile. |
| Clean-up | `segment/mod.rs` `clean_mask` | Keep components >= 20% of the largest, fill holes < 5% of the area. |
| Select Subject (auto) | `segment/subject.rs` | SLIC superpixels + saliency (Zhu 2014 + Achanta 2009) -> Otsu -> GrabCut trimap. Heuristic, no loop needed. |
| Quick Selection brush | `segment/quick.rs` | One min cut with an area cost; constants fitted to Photoshop. |
| Refine Edge | `matting.rs` | Guided filter (He et al.) in a band around the edge, smart radius, smooth, feather, contrast, shift edge, **decontaminate colours**. |
| Magic wand / colour range | `selection.rs` | Contiguous flood, anti-aliased edge, Lab colour range, skin/hue/tone ranges. |
| Magnetic lasso | `magnetic.rs` | Live-wire (Mortensen & Barrett 1995), snaps the border to edges. |
| Marquee | `selection/marquee.rs` | Rect/ellipse built per tile with an anti-aliased edge. |
| Colour to alpha | `color_to_alpha.rs` | Closed-form un-mixing of a known backdrop colour. |

## Filters and tone (same crate)

blur (gaussian, motion, radial, shape), sharpen, pixelate, stylize, oil, noise, denoise, distort, lens, liquify, tone (shadows/highlights), hdr, relight, retouch, inpaint, content-aware, red-eye.

## What we took (D-039 follow-up)

Our "배경 제거" tool matched the first row only (GrabCut via OpenCV). Its weak points were what the survey names: a blurred 5x5 edge from a 1000 px working copy, no clean-up, no colour decontamination. Added (own code): clean-up (`CleanMask`), guided-filter edge at full resolution in strips (`GuidedFilter.FilterColor`, `RefineEdge`), fringe colour decontamination on apply (`GuidedFilter.Decontaminate`).

## Not taken (needs a decision; CLAUDE.md keeps filters out of scope)

Auto Select Subject, Quick Selection brush, magic wand/colour range, magnetic lasso, marquee refinements, and the whole filter list.
