# Converterio Desktop — Open Source

Универсальный десктопный конвертер файлов в классическом стиле приложений 2000-х годов на **C# / WPF (.NET 10)** для Windows:
- Изображения: `PNG`, `JPG`, `WebP`, `BMP`, `TIFF`, `ICO` (multi-size 256…16px), `TGA`, `AVIF`.
- Видео и анимация: `MP4 (H.264 / H.265)`, `QuickTime MOV (H.264 / ProRes 422)`, `WebM (VP9 Alpha / VP8)`, `WebM TG`, `GIF`, `Animated WebP`, `MKV`, `AVI`, `FLV`, `WMV`.
- Стикеры Telegram: `TGS` (векторный Lottie GZIP ≤64 КБ, валидация, обратный рендер) и `Lottie JSON`.
- Аудио: `MP3`, `WAV`, `FLAC`, `OGG`, `AAC`, `M4A`, `Opus`.

---

## Структура

```text
open-source/
├── ConverterioDesktop/        # Исходный код ПК-версии (C# / WPF .NET 10)
│   ├── DOCUMENTATION.md       # Документация (RU, Markdown)
│   ├── DOCUMENTATION.txt      # Документация (RU, plain text)
│   └── DOCUMENTATION.en.txt   # Документация (EN, plain text)
├── tools/
│   └── README.txt             # Куда положить ffmpeg.exe для сборки
├── ConverterioDesktop.slnx    # Решение .NET 10
├── Converterio Desktop.bat    # Лаунчер для Release-сборки
├── .gitignore
└── LICENSE                    # MIT License + Third-Party Notices
```

> В этой папке нет скомпилированных артефактов (`bin/`, `obj/`, `ffmpeg.exe`).

---

## Сборка Converterio Desktop (Windows)

1. Скачайте статическую сборку `ffmpeg.exe` (см. `tools/README.txt`) и поместите её в `tools/ffmpeg.exe`.
2. Установите **.NET 10 SDK** и соберите проект:
   ```powershell
   dotnet build ConverterioDesktop.slnx -c Release
   ```
3. Запустите `Converterio Desktop.bat` или `ConverterioDesktop/bin/Release/net10.0-windows/ConverterioDesktop.exe`.

---

## Лицензия

Исходный код Converterio Desktop распространяется под лицензией **MIT** (см. `LICENSE`).
Сторонние компоненты (`FFmpeg`, `.NET / WPF`) подчиняются собственным лицензиям — подробности в разделе *Third-Party Notices* файла `LICENSE`.
