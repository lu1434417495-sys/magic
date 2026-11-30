# 大地图编年史浮层素材

生成日期：2026-11-30。由 Antigravity `image-generator` 子代理调用 Gemini 生成（1024 × 1024 JPG 原图，未使用本地模型或外部 API key），再经 [`tools/assets/process_chronicle_ui_textures.py`](../../../tools/assets/process_chronicle_ui_textures.py) 处理成运行时 PNG。素材只存放在磁盘上，不进入 Git；导入设置开启 mipmaps，供小尺寸缩绘使用。运行时 owner 与显示边界见 `docs/design/project_context_units.md` 的 CU-07。

| 资源 | 尺寸 | 用途 | 处理 |
| --- | --- | --- | --- |
| `assets/ui/world_map/chronicle_parchment.png` | 1024 × 1024 RGB | 缩略图 / 全图总览的羊皮纸底图（总览外框以压暗形式铺底） | Lanczos 缩放 |
| `assets/ui/world_map/chronicle_panel_grain.png` | 1024 × 1024 RGB | 悬停卡、缩略图、总览、图例面板的黑曜皮革纹理（低透明度叠加） | Lanczos 缩放 |
| `assets/ui/world_map/chronicle_compass_rose.png` | 512 × 512 RGBA | 缩略图右上角与总览右下角的罗盘装饰 | 纯黑背景按亮度抠为 alpha，居中裁切 |
| `assets/ui/world_map/chronicle_corner_filigree.png` | 256 × 256 RGBA | 面板四角金丝角饰（左上朝向，运行时镜像为四角） | 纯黑背景按亮度抠为 alpha，角点对齐 (0, 0) |

重新生成后按下列命令处理，然后运行 `godot --headless --path . --import` 并确认 `.import` 中 `mipmaps/generate=true`：

```powershell
python tools/assets/process_chronicle_ui_textures.py --parchment <src> --compass <src> --corner <src> --grain <src>
```

## 公共提示前缀

```text
Art direction: premium dark-fantasy CRPG UI (Baldur's Gate 3 / Pillars of Eternity quality), old-world chronicle aesthetic, desaturated, restrained antiqued gold, tactile materials. Absolutely NO text, letters, numerals, runes, logos, watermarks, signatures, UI mockups or collage.
```

## 羊皮纸底图

```text
Asset: a square 1:1 (1024x1024 or larger) full-bleed texture of DARK aged vellum / old map parchment used as the base of an in-game world minimap. Overall value must be DARK (mid-dark sepia-umber, roughly 25-35% brightness), low contrast, evenly lit, no strong vignette, no central subject. Subtle fiber grain, faint water stains and foxing, very faint hand-ruled latitude/longitude grid lines in slightly darker ink. NO coastlines, NO terrain drawings, NO compass, NO borders or frames, NO burnt edges. Should tile reasonably (edges similar to center).
```

## 罗盘

```text
Asset: a square 1:1 (1024x1024) ornate cartographer's compass rose, engraved antique gold and aged brass, eight-point star with fine filigree rings and tick marks, perfectly centered and radially symmetric, occupying about 85% of the canvas, seen straight-on (orthographic, no perspective, no 3D tilt). Background MUST be pure flat black (#000000) everywhere outside the compass — no texture, no glow halo, no drop shadow, no vignette — so it can be keyed out by luminance. NO cardinal letters (no N, E, S, W), no numbers.
```

## 角饰

```text
Asset: a square 1:1 (1024x1024) decorative CORNER ORNAMENT for a UI panel frame: a single top-left corner piece made of engraved antique gold filigree (fine scrollwork, a small diamond/lozenge accent at the corner point, thin double rail lines). The ornament forms an L-shape: one arm runs along the TOP edge toward the right and one arm runs along the LEFT edge downward, both arms tapering to thin points at about 70% of the canvas length; the corner point sits at the very top-left of the canvas. The ornament occupies only the top-left band; the rest of the canvas (center and lower-right) is completely empty. Flat, orthographic, crisp, high detail, mirror-symmetric about the top-left-to-bottom-right diagonal. Background MUST be pure flat black (#000000) — no texture, no glow, no shadow, no vignette — so it can be keyed out by luminance.
```

## 面板纹理

```text
Asset: a square 1:1 (1024x1024) full-bleed seamless material texture for UI panel backgrounds: very dark obsidian-charcoal surface resembling fine aged leather mixed with brushed slate, extremely subtle grain, faint cool blue-grey micro variation and a hint of warm umber, overall brightness about 6-10% (almost black), very low contrast, evenly lit, no vignette, no subject, no scratches that form patterns, no borders. Should tile seamlessly.
```
