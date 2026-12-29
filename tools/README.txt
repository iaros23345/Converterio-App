FFmpeg binary placeholder for Converterio Desktop
================================================

Бинарный файл ffmpeg.exe не включён в папку открытого исходного кода из-за
большого размера (~100 МБ) и отдельной лицензии GPL v3.

Чтобы собрать и запустить Converterio Desktop со всеми видео- и аудиоформатами:
1. Скачайте статическую сборку FFmpeg для Windows (например, essentials build
   с https://www.gyan.dev/ffmpeg/builds/ или https://ffmpeg.org/download.html).
2. Поместите файл ffmpeg.exe прямо в эту папку:
   tools\ffmpeg.exe
   (При сборке проекта он автоматически скопируется рядом с .exe.)

Альтернативно можно просто добавить папку с ffmpeg.exe в системную переменную
окружения PATH.
