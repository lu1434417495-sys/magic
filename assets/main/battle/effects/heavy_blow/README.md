# 蓄力重击音效

这六个 WAV 是项目原创程序合成音效，使用固定随机种子的滤波噪声、短促非谐和共振和衰减低频生成；不是录音素材，不包含第三方采样。

格式统一为 PCM16、44.1 kHz、单声道。每段有淡入淡出和峰值余量；播放一次，不循环。

| 文件 | 用途 | 时长 |
| --- | --- | --- |
| `prepare.wav` | 甲片绷紧与衣料短起手 | 0.160 秒 |
| `swing.wav` | 沉重破风 | 0.145 秒 |
| `impact.wav` | 厚实实体撞击与少量碎屑 | 0.310 秒 |
| `shield.wav` | 护盾接触，短促低沉金属共振 | 0.285 秒 |
| `interrupt.wav` | 卸力散势 | 0.150 秒 |
| `critical.wav` | 暴击低频强调，叠加正常接触声音 | 0.240 秒 |

复现：在项目根目录运行 `python tools/assets/generate_heavy_blow_audio.py`。脚本固定输出到本目录，并检查文件格式、实际长度、峰值和首尾静音；只依赖 Python 标准库。

正式播放借用 process owner 的 `ResolveCodeAssetBorrowed<AudioStream>("res://assets/main/battle/effects/heavy_blow/<name>.wav")`，不为这些 code-owned 资源增加内容 catalog 项。
