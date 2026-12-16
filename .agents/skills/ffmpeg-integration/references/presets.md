# Frog Player FFmpeg Conversion Presets

| Preset ID | Container | Video Codec | Audio Codec | Notes |
|---|---|---|---|---|
| `mp4-h264-web` | `.mp4` | `libx264` / `h264_nvenc` (`-crf 20`) | `aac` (`192k`) | `+faststart` moov atom |
| `mkv-hevc-archival` | `.mkv` | `libx265` / `hevc_nvenc` (`-crf 22`) | `flac` / `aac` | Preserves chapters & subtitles |
| `webm-vp9-compact` | `.webm` | `libvpx-vp9` (`-b:v 0 -crf 30`) | `libopus` (`128k`) | Royalty-free web clip |
| `audio-flac-lossless` | `.flac` | `-vn` | `flac` (`-compression_level 8`) | Metadata & cover art kept |
| `audio-mp3-320` | `.mp3` | `-vn` | `libmp3lame` (`-b:a 320k`) | ID3v2.3 compatibility |
| `gif-palette` | `.gif` | `fps=15,scale=640:-1:flags=lanczos,split[s0][s1];[s0]palettegen[p];[s1][p]paletteuse` | `-an` | High-quality two-pass palette |
