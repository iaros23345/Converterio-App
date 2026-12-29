# Converterio Desktop & CLI — Open Source (v0.9.0)

Универсальный десктопный и консольный конвертер файлов в классическом стиле приложений 2000-х годов на **C# / WPF (.NET 10)** для Windows:
- **6 языков интерфейса и CLI:** Русский (`RU`), English (`EN`), Español (`ES`), Français (`FR`), हिन्दी (`HI`), Português (`PT`).
- **Терминальная CLI-версия:** `ConverterioCLI.exe` / `Converterio CLI.bat`.
- **Изображения:** `PNG`, `JPG`, `WebP`, `BMP`, `TIFF`, `ICO` (multi-size 256…16px), `TGA`, `AVIF`.
- **Видео и анимация:** `MP4 (H.264 / H.265)`, `QuickTime MOV (H.264 / ProRes 422)`, `WebM (VP9 Alpha / VP8)`, `WebM TG`, `GIF`, `Animated WebP`, `MKV`, `AVI`, `FLV`, `WMV`.
- **Стикеры Telegram:** `TGS` (векторный Lottie GZIP ≤64 КБ, авто-оптимизация, валидатор, обратный рендер) и `Lottie JSON`.
- **Аудио:** `MP3`, `WAV`, `FLAC`, `OGG`, `AAC`, `M4A`, `Opus`.

---

## Что нового в v0.9.0 (предыдущая: v0.8.1)
- Добавлены языки: **English, Español, Français, हिन्दी, Português** (вместе с **Русским**) с мгновенным переключением без перезапуска и сохранением выбора.
- Добавлена консольная версия **`ConverterioCLI.exe`** (`convert`, `formats`, `presets`, `probe`, `validate-tgs`, `version`, `help`, `--lang`).
- Обновлены документация (`DOCUMENTATION.md`, `DOCUMENTATION.txt`, `DOCUMENTATION.en.txt`) и лицензия (`LICENSE`).

---

## Структура

```text
open-source/
├── ConverterioDesktop/        # ПК-версия (C# / WPF .NET 10)
│   ├── DOCUMENTATION.md       # Документация (RU, Markdown)
│   ├── DOCUMENTATION.txt      # Документация (RU, plain text)
│   └── DOCUMENTATION.en.txt   # Документация (EN, plain text)
├── ConverterioCLI/            # Консольная CLI-версия (.NET 10 Exe)
├── tools/
│   └── README.txt             # Куда положить ffmpeg.exe для сборки
├── ConverterioDesktop.slnx    # Общее решение .NET 10
├── Converterio Desktop.bat    # Лаунчер GUI-версии
├── Converterio CLI.bat        # Лаунчер CLI-версии
├── .gitignore
└── LICENSE                    # MIT License + Third-Party Notices
```

---

## Сборка

1. Скачайте статическую сборку `ffmpeg.exe` (см. `tools/README.txt`) и положите её в `tools/ffmpeg.exe`.
2. Установите **.NET 10 SDK** и соберите оба проекта:
   ```powershell
   dotnet build ConverterioDesktop.slnx -c Release
   ```
3. Запуск GUI: `Converterio Desktop.bat`  
   Запуск CLI: `Converterio CLI.bat` (или `ConverterioCLI.exe help --lang en`).

---

## Лицензия

Исходный код распространяется под лицензией **MIT** (см. `LICENSE`).
Сторонние компоненты (`FFmpeg`, `.NET / WPF`) подчиняются собственным лицензиям — подробности в разделе *Third-Party Notices*.
