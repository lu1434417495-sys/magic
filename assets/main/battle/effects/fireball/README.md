# Fireball presentation assets

The original transparent ImageGen sheet was generated for this project on
2026-09-19 (1122 × 1402 RGBA, four columns by five rows:
frames 0–7 loop the fire core, frames 8–19 form a local explosion and fading
smoke). The raw sheet is an external production input, not a runtime asset.
On 2026-10-10 it was moved out of the repository under the temporary-artifact
policy in `AGENTS.md`; no raw generations or inspection captures belong here.

`fire_atlas.png` is rebuilt from it by
`python tools/assets/process_fireball_atlas.py --input <external-raw-atlas.png>`.
For trial output, also pass `--output <external-work-directory>/fire_atlas.png`.
The pass never
redraws or resamples flames. It only removes generation artefacts:

- near-transparent pure-red noise is cleared, so straight-alpha mipmaps do not
  bleed a red haze around small projectiles;
- the saturated crimson rim is pulled towards deep orange and thinned slightly;
- each frame is shifted by whole pixels so its alpha centroid sits on the centre
  of a uniform 320 × 320 cell (1280 × 1600 output), which removes the up to
  ±25 px frame-to-frame hopping of the raw sheet.

The atlas only supplies local flames. The player owns projection, stage timing,
the arc, allowed ground-cell surfaces, glows, shadows, sparks, result captions and
cleanup. Texture import enables mipmaps and alpha-border fixing; sampling uses
linear filtering with mipmaps. After changing the PNG, reimport it (for example
`godot --headless --import --path .`) before running native checks.

The four mono 44.1 kHz PCM effects are original deterministic synthesis, rebuilt
by `python tools/assets/generate_fireball_audio.py`. Use `--output-dir` for
trial synthesis outside the repository. The player
plays one sound per stage, independently of the number of targets.
